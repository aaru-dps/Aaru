// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : SerialPort.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Linux direct device access.
//
// --[ Description ] ----------------------------------------------------------
//
//     Serial ports through termios2, which takes any baud rate.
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

namespace Aaru.Devices.Linux;

/// <summary>
///     A serial port on Linux. The baud rate is set through termios2 and BOTHER, as Ma'at's control channel uses rates
///     no Bnnnn constant names (10000).
/// </summary>
[SupportedOSPlatform("linux")]
sealed partial class SerialPort : ISerialPort
{
    /// <summary>_IOR('T', 0x2A, struct termios2)</summary>
    const uint TCGETS2 = 0x802C542A;
    /// <summary>_IOW('T', 0x2B, struct termios2)</summary>
    const uint TCSETS2 = 0x402C542B;
    /// <summary>No other process may open the port</summary>
    const uint TIOCEXCL = 0x540C;
    /// <summary>Discards queued data</summary>
    const uint TCFLSH = 0x540B;
    /// <summary>With a non-zero argument, waits until everything written has been sent: tcdrain</summary>
    const uint TCSBRK = 0x5409;
    /// <summary>Discards received data not read</summary>
    const int TCIFLUSH = 0;

    const uint CS8    = 0x30;
    const uint CREAD  = 0x80;
    const uint CLOCAL = 0x800;
    /// <summary>The baud rate is in c_ispeed and c_ospeed as a number</summary>
    const uint BOTHER = 0x1000;

    const int VTIME = 5;
    const int VMIN  = 6;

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
        Termios2 termios = default;

        if(ioctl(_fd, TCGETS2, ref termios) < 0) return LastError();

        termios.c_cflag  = CS8 | CREAD | CLOCAL | BOTHER;
        termios.c_ispeed = baudRate;
        termios.c_ospeed = baudRate;

        return ioctl(_fd, TCSETS2, ref termios) < 0 ? LastError() : ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber Read(byte[] buffer, int offset, int count, int timeout, out int read)
    {
        read = 0;

        ErrorNumber ready = Wait(POLLIN, timeout, out bool arrived);

        if(ready != ErrorNumber.NoError || !arrived) return ready;

        long n = read_(_fd, ref buffer[offset], count);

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

            long n = write(_fd, ref buffer[offset], count);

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
    public ErrorNumber DiscardInput() => ioctlInt(_fd, TCFLSH, TCIFLUSH) < 0 ? LastError() : ErrorNumber.NoError;

    /// <inheritdoc />
    public ErrorNumber Drain() => ioctlInt(_fd, TCSBRK, 1) < 0 ? LastError() : ErrorNumber.NoError;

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

        int fd = open(path, (uint)(FileFlags.ReadWrite | FileFlags.NoControlTty | FileFlags.CloseOnExec));

        if(fd < 0) return LastError();

        Termios2 termios = default;

        if(ioctlInt(fd, TIOCEXCL, 0) < 0 || ioctl(fd, TCGETS2, ref termios) < 0)
        {
            ErrorNumber error = LastError();
            close(fd);

            return error;
        }

        // Raw: no translation of any byte, no echo, no signals; reads return what has arrived
        termios.c_iflag     = 0;
        termios.c_oflag     = 0;
        termios.c_lflag     = 0;
        termios.c_cflag     = CS8 | CREAD | CLOCAL | BOTHER;
        termios.c_cc[VMIN]  = 0;
        termios.c_cc[VTIME] = 0;

        if(termios.c_ispeed == 0) termios.c_ispeed = termios.c_ospeed = 9600;

        if(ioctl(fd, TCSETS2, ref termios) < 0)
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

#region Native

    [InlineArray(19)]
    struct ControlCharacters
    {
        byte _first;
    }

    /// <summary>struct termios2 of the kernel, as TCGETS2 and TCSETS2 take it</summary>
    [SuppressMessage("ReSharper", "InconsistentNaming", Justification = "Names match the native structure.")]
    struct Termios2
    {
        public uint              c_iflag;
        public uint              c_oflag;
        public uint              c_cflag;
        public uint              c_lflag;
        public byte              c_line;
        public ControlCharacters c_cc;
        public uint              c_ispeed;
        public uint              c_ospeed;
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
    private static partial int open(string pathname, uint flags);

    [LibraryImport("libc")]
    private static partial int close(int fd);

    [LibraryImport("libc", SetLastError = true)]
    private static partial int ioctl(int fd, nuint request, ref Termios2 value);

    [LibraryImport("libc", EntryPoint = "ioctl", SetLastError = true)]
    private static partial int ioctlInt(int fd, nuint request, nint value);

    [LibraryImport("libc", EntryPoint = "read", SetLastError = true)]
    private static partial nint read_(int fd, ref byte buffer, nint count);

    [LibraryImport("libc", SetLastError = true)]
    private static partial nint write(int fd, ref byte buffer, nint count);

    [LibraryImport("libc", EntryPoint = "poll", SetLastError = true)]
    private static partial int poll_(ref PollFd fds, nuint count, int timeout);

#endregion
}