// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : SerialPort.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : macOS direct device access.
//
// --[ Description ] ----------------------------------------------------------
//
//     Serial ports through Darwin's termios, with any baud rate through IOSSIOSPEED.
//
// --[ License ] --------------------------------------------------------------
//
//     This library is free software; you can redistribute it and/or modify
//     it under the terms of the GNU Lesser General Public License as
//     published by the Free Software Foundation; either version 2.1 of the
//     License, or (at your option) any later version.
//
//     This library is distributed in the hope that it will be useful, but
//     WITHOUT ANY WARRANTY; without even the implied warranty of
//     MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU
//     Lesser General Public License for more details.
//
//     You should have received a copy of the GNU Lesser General Public
//     License along with this library; if not, see <http://www.gnu.org/licenses/>.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/

using System;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Runtime.Versioning;
using Aaru.CommonTypes.Enums;
using Aaru.Devices.Serial;

namespace Aaru.Devices.MacOS;

/// <summary>
///     A serial port on macOS: a /dev/cu.* callout port, which opens without waiting for carrier. Darwin's termios takes
///     only the standard baud rates; any other, as Ma'at's control channel uses (10000), is set with IOSSIOSPEED.
/// </summary>
[SupportedOSPlatform("macos")]
sealed partial class SerialPort : ISerialPort
{
    const int O_RDWR    = 0x0002;
    const int O_NOCTTY  = 0x20000;
    const int O_CLOEXEC = 0x1000000;

    /// <summary>_IO('t', 13): no other process may open the port</summary>
    const nuint TIOCEXCL = 0x2000740D;
    /// <summary>_IOW('T', 2, speed_t): sets any baud rate</summary>
    const nuint IOSSIOSPEED = 0x80085402;

    const int TCSANOW  = 0;
    const int TCIFLUSH = 1;

    const nuint CS8    = 0x300;
    const nuint CREAD  = 0x800;
    const nuint CLOCAL = 0x8000;

    const int VMIN  = 16;
    const int VTIME = 17;

    const short POLLIN  = 1;
    const short POLLOUT = 4;

    const int EINTR = 4;

    int _fd;

    SerialPort(int fd, string path)
    {
        _fd  = fd;
        Path = path;
    }

    /// <inheritdoc />
    public string Path { get; }

    /// <inheritdoc />
    public ErrorNumber SetBaudRate(uint baudRate)
    {
        nuint speed = baudRate;

        return IoctlSpeed(_fd, IOSSIOSPEED, ref speed) < 0 ? LastError() : ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber Read(byte[] buffer, int offset, int count, int timeout, out int read)
    {
        read = 0;

        ErrorNumber ready = Wait(POLLIN, timeout, out bool arrived);

        if(ready != ErrorNumber.NoError || !arrived) return ready;

        nint n = read_(_fd, ref buffer[offset], count);

        if(n < 0) return LastError();

        read = (int)n;

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber Write(byte[] buffer, int offset, int count, int timeout)
    {
        while(count > 0)
        {
            ErrorNumber ready = Wait(POLLOUT, timeout, out bool writable);

            if(ready != ErrorNumber.NoError) return ready;

            if(!writable) return ErrorNumber.TryAgain;

            nint n = write(_fd, ref buffer[offset], count);

            if(n < 0)
            {
                if(Marshal.GetLastPInvokeError() == EINTR) continue;

                return LastError();
            }

            offset += (int)n;
            count  -= (int)n;
        }

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber DiscardInput() => tcflush(_fd, TCIFLUSH) < 0 ? LastError() : ErrorNumber.NoError;

    /// <inheritdoc />
    public ErrorNumber Drain() => tcdrain(_fd) < 0 ? LastError() : ErrorNumber.NoError;

    /// <inheritdoc />
    public void Dispose()
    {
        if(_fd < 0) return;

        close(_fd);
        _fd = -1;
    }

    /// <summary>Opens a serial port, raw, 8 data bits, no flow control, for this process alone</summary>
    /// <param name="path">Its path</param>
    /// <param name="port">The port</param>
    /// <returns>Error number</returns>
    internal static ErrorNumber Open(string path, out ISerialPort port)
    {
        port = null;

        int fd = open(path, O_RDWR | O_NOCTTY | O_CLOEXEC);

        if(fd < 0) return LastError();

        Termios termios = default;

        if(IoctlNone(fd, TIOCEXCL) < 0 || tcgetattr(fd, ref termios) < 0)
        {
            ErrorNumber error = LastError();
            close(fd);

            return error;
        }

        // Raw: no translation of any byte, no echo, no signals; reads return what has arrived
        cfmakeraw(ref termios);
        termios.c_cflag     |= CS8 | CREAD | CLOCAL;
        termios.c_cc[VMIN]  =  0;
        termios.c_cc[VTIME] =  0;
        cfsetspeed(ref termios, 9600);

        if(tcsetattr(fd, TCSANOW, ref termios) < 0)
        {
            ErrorNumber error = LastError();
            close(fd);

            return error;
        }

        port = new SerialPort(fd, path);

        return ErrorNumber.NoError;
    }

    /// <summary>Waits until the port can be read or written, or the time runs out</summary>
    ErrorNumber Wait(short events, int timeout, out bool ready)
    {
        ready = false;

        PollFd poll = new()
        {
            fd     = _fd,
            events = events
        };

        while(true)
        {
            int n = poll_(ref poll, 1, timeout);

            if(n < 0)
            {
                if(Marshal.GetLastPInvokeError() == EINTR) continue;

                return LastError();
            }

            ready = n > 0 && (poll.revents & events) != 0;

            // A port gone, as when the board leaves the bus to come back as another firmware
            if(n > 0 && !ready) return ErrorNumber.NoSuchDevice;

            return ErrorNumber.NoError;
        }
    }

    static ErrorNumber LastError() => (ErrorNumber)(-Marshal.GetLastPInvokeError());

    /// <summary>
    ///     ioctl's argument is variadic. Apple's arm64 calling convention passes variadic arguments on the stack, not in
    ///     registers: there, the first eight registers are filled so the argument goes on the stack.
    /// </summary>
    static bool VariadicOnStack => RuntimeInformation.ProcessArchitecture == Architecture.Arm64;

    static int IoctlSpeed(int fd, nuint request, ref nuint speed) => VariadicOnStack
                                                                         ? ioctlSpeedStack(fd, request, 0, 0, 0, 0,
                                                                             0, 0, ref speed)
                                                                         : ioctlSpeed(fd, request, ref speed);

    static int IoctlNone(int fd, nuint request) =>
        VariadicOnStack ? ioctlNoneStack(fd, request, 0, 0, 0, 0, 0, 0, 0) : ioctlNone(fd, request, 0);

#region Native

    [InlineArray(20)]
    struct ControlCharacters
    {
        byte _first;
    }

    /// <summary>Darwin's struct termios: flags and speeds are unsigned longs</summary>
    [SuppressMessage("ReSharper", "InconsistentNaming", Justification = "Names match the native structure.")]
    struct Termios
    {
        public nuint             c_iflag;
        public nuint             c_oflag;
        public nuint             c_cflag;
        public nuint             c_lflag;
        public ControlCharacters c_cc;
        public nuint             c_ispeed;
        public nuint             c_ospeed;
    }

    [SuppressMessage("ReSharper", "InconsistentNaming", Justification = "Names match the native structure.")]
    struct PollFd
    {
        public int   fd;
        public short events;
        public short revents;
    }

    [LibraryImport("libc",
                   SetLastError = true,
                   StringMarshalling = StringMarshalling.Custom,
                   StringMarshallingCustomType = typeof(AnsiStringMarshaller))]
    private static partial int open(string pathname, int flags);

    [LibraryImport("libc")]
    private static partial int close(int fd);

    [LibraryImport("libc", SetLastError = true)]
    private static partial int tcgetattr(int fd, ref Termios termios);

    [LibraryImport("libc", SetLastError = true)]
    private static partial int tcsetattr(int fd, int action, ref Termios termios);

    [LibraryImport("libc")]
    private static partial void cfmakeraw(ref Termios termios);

    [LibraryImport("libc")]
    private static partial int cfsetspeed(ref Termios termios, nuint speed);

    [LibraryImport("libc", SetLastError = true)]
    private static partial int tcflush(int fd, int queue);

    [LibraryImport("libc", SetLastError = true)]
    private static partial int tcdrain(int fd);

    [LibraryImport("libc", EntryPoint = "ioctl", SetLastError = true)]
    private static partial int ioctlSpeed(int fd, nuint request, ref nuint speed);

    [LibraryImport("libc", EntryPoint = "ioctl", SetLastError = true)]
    private static partial int ioctlNone(int fd, nuint request, nint argument);

    [LibraryImport("libc", EntryPoint = "ioctl", SetLastError = true)]
    private static partial int ioctlSpeedStack(int  fd, nuint request, nint x2, nint x3, nint x4, nint x5, nint x6,
                                               nint x7, ref nuint speed);

    [LibraryImport("libc", EntryPoint = "ioctl", SetLastError = true)]
    private static partial int ioctlNoneStack(int  fd, nuint request, nint x2, nint x3, nint x4, nint x5, nint x6,
                                              nint x7, nint argument);

    [LibraryImport("libc", EntryPoint = "read", SetLastError = true)]
    private static partial nint read_(int fd, ref byte buffer, nint count);

    [LibraryImport("libc", SetLastError = true)]
    private static partial nint write(int fd, ref byte buffer, nint count);

    [LibraryImport("libc", EntryPoint = "poll", SetLastError = true)]
    private static partial int poll_(ref PollFd fds, uint count, int timeout);

#endregion
}