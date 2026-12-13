// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : SerialPort.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Windows direct device access.
//
// --[ Description ] ----------------------------------------------------------
//
//     Serial ports through KERNEL32's communications functions.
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

using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Aaru.CommonTypes.Enums;
using Aaru.Devices.Serial;
using Microsoft.Win32.SafeHandles;

namespace Aaru.Devices.Windows;

/// <summary>
///     A serial port on Windows, as COMn: the USB serial driver (usbser.sys) Windows binds to the boot ROM of a
///     KryoFlux board and to Ma'at with no driver to install, which takes any baud rate
/// </summary>
[SupportedOSPlatform("windows")]
sealed partial class SerialPort : ISerialPort
{
    const uint GENERIC_READ  = 0x80000000;
    const uint GENERIC_WRITE = 0x40000000;
    const uint OPEN_EXISTING = 3;

    const uint PURGE_RXCLEAR = 0x0008;

    /// <summary>fBinary, DTR and RTS on, no flow control</summary>
    const uint DCB_FLAGS = 0x0001 | 0x0010 | 0x1000;
    const byte NO_PARITY  = 0;
    const byte ONE_STOP   = 0;

    /// <summary>A read returns as soon as a byte arrives, or after the total timeout with nothing</summary>
    const uint MAXDWORD = 0xFFFFFFFF;

    const int ERROR_FILE_NOT_FOUND   = 2;
    const int ERROR_PATH_NOT_FOUND   = 3;
    const int ERROR_ACCESS_DENIED    = 5;
    const int ERROR_GEN_FAILURE      = 31;
    const int ERROR_SHARING_VIOLATION = 32;
    const int ERROR_DEVICE_REMOVED   = 1617;
    const int ERROR_NO_SUCH_DEVICE   = 433;
    const int ERROR_DEVICE_NOT_CONNECTED = 1167;

    /// <summary>
    ///     Queue the serial driver keeps of what arrives: a flux read must not wait for the host, or the board's own
    ///     buffer overflows (plan §6.7)
    /// </summary>
    const uint QUEUE_SIZE = 1024 * 1024;

    readonly SafeFileHandle _handle;

    /// <summary>Timeouts last given to the driver: setting them is a request to it, made only when they change</summary>
    CommTimeouts _timeouts;

    SerialPort(SafeFileHandle handle, string path)
    {
        _handle = handle;
        Path    = path;
    }

    /// <inheritdoc />
    public string Path { get; }

    /// <inheritdoc />
    public ErrorNumber SetBaudRate(uint baudRate)
    {
        Dcb dcb = new()
        {
            DCBlength = (uint)Marshal.SizeOf<Dcb>()
        };

        if(!GetCommState(_handle, ref dcb)) return LastError();

        dcb.BaudRate = baudRate;

        return SetCommState(_handle, ref dcb) ? ErrorNumber.NoError : LastError();
    }

    /// <inheritdoc />
    public ErrorNumber Read(byte[] buffer, int offset, int count, int timeout, out int read)
    {
        read = 0;

        // A read returns what has arrived as soon as anything has. Ending reads at a pause between bytes does not
        // work with usbser.sys, which ends them early with nothing, long before the time given.
        CommTimeouts timeouts = new()
        {
            ReadIntervalTimeout        = MAXDWORD,
            ReadTotalTimeoutMultiplier = MAXDWORD,
            ReadTotalTimeoutConstant   = (uint)(timeout > 0 ? timeout : 1)
        };

        ErrorNumber set = Timeouts(timeouts);

        if(set != ErrorNumber.NoError) return set;

        if(!ReadFile(_handle, ref buffer[offset], (uint)count, out uint done, 0)) return LastError();

        read = (int)done;

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber Write(byte[] buffer, int offset, int count, int timeout)
    {
        CommTimeouts timeouts = new()
        {
            ReadIntervalTimeout         = MAXDWORD,
            ReadTotalTimeoutMultiplier  = MAXDWORD,
            ReadTotalTimeoutConstant    = 1,
            WriteTotalTimeoutMultiplier = 0,
            WriteTotalTimeoutConstant   = (uint)timeout
        };

        ErrorNumber set = Timeouts(timeouts);

        if(set != ErrorNumber.NoError) return set;

        while(count > 0)
        {
            if(!WriteFile(_handle, ref buffer[offset], (uint)count, out uint done, 0)) return LastError();

            // Nothing taken in time
            if(done == 0) return ErrorNumber.TryAgain;

            offset += (int)done;
            count  -= (int)done;
        }

        return ErrorNumber.NoError;
    }

    /// <summary>Gives the driver timeouts, if they are not the ones it has</summary>
    ErrorNumber Timeouts(CommTimeouts timeouts)
    {
        if(timeouts.Equals(_timeouts)) return ErrorNumber.NoError;

        if(!SetCommTimeouts(_handle, ref timeouts)) return LastError();

        _timeouts = timeouts;

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber DiscardInput() => PurgeComm(_handle, PURGE_RXCLEAR) ? ErrorNumber.NoError : LastError();

    /// <inheritdoc />
    public ErrorNumber Drain() => FlushFileBuffers(_handle) ? ErrorNumber.NoError : LastError();

    /// <inheritdoc />
    public void Dispose() => _handle.Dispose();

    /// <summary>Opens a serial port, 8 data bits, no parity, no flow control, for this process alone</summary>
    /// <param name="path">Its name, COMn, or its device path</param>
    /// <param name="port">The port</param>
    /// <returns>Error number</returns>
    internal static ErrorNumber Open(string path, out ISerialPort port)
    {
        port = null;

        // COM10 and above are reached only through the device namespace
        string device = path.StartsWith(@"\\", System.StringComparison.Ordinal) ? path : @"\\.\" + path;

        SafeFileHandle handle = CreateFile(device, GENERIC_READ | GENERIC_WRITE, 0, 0, OPEN_EXISTING, 0, 0);

        if(handle.IsInvalid) return LastError();

        Dcb dcb = new()
        {
            DCBlength = (uint)Marshal.SizeOf<Dcb>()
        };

        if(!GetCommState(handle, ref dcb))
        {
            ErrorNumber error = LastError();
            handle.Dispose();

            return error;
        }

        dcb.Flags    = DCB_FLAGS;
        dcb.ByteSize = 8;
        dcb.Parity   = NO_PARITY;
        dcb.StopBits = ONE_STOP;

        if(dcb.BaudRate == 0) dcb.BaudRate = 9600;

        // A request: the driver may keep a smaller queue
        SetupComm(handle, QUEUE_SIZE, QUEUE_SIZE);

        if(!SetCommState(handle, ref dcb))
        {
            ErrorNumber error = LastError();
            handle.Dispose();

            return error;
        }

        port = new SerialPort(handle, path);

        return ErrorNumber.NoError;
    }

    /// <summary>The last Windows error as an error number</summary>
    static ErrorNumber LastError() => Marshal.GetLastPInvokeError() switch
                                      {
                                          ERROR_FILE_NOT_FOUND or ERROR_PATH_NOT_FOUND => ErrorNumber.NoSuchFile,

                                          // Another program has the port open
                                          ERROR_ACCESS_DENIED or ERROR_SHARING_VIOLATION => ErrorNumber.AccessDenied,
                                          ERROR_GEN_FAILURE or ERROR_DEVICE_REMOVED or ERROR_NO_SUCH_DEVICE
                                              or ERROR_DEVICE_NOT_CONNECTED => ErrorNumber.NoSuchDevice,
                                          _ => ErrorNumber.InOutError
                                      };

#region Native

    /// <summary>DCB: the settings of a communications device</summary>
    [StructLayout(LayoutKind.Sequential)]
    [SuppressMessage("ReSharper", "InconsistentNaming", Justification = "Names match the native structure.")]
    struct Dcb
    {
        public uint   DCBlength;
        public uint   BaudRate;
        public uint   Flags;
        public ushort wReserved;
        public ushort XonLim;
        public ushort XoffLim;
        public byte   ByteSize;
        public byte   Parity;
        public byte   StopBits;
        public byte   XonChar;
        public byte   XoffChar;
        public byte   ErrorChar;
        public byte   EofChar;
        public byte   EvtChar;
        public ushort wReserved1;
    }

    /// <summary>COMMTIMEOUTS, in milliseconds</summary>
    [StructLayout(LayoutKind.Sequential)]
    record struct CommTimeouts
    {
        public uint ReadIntervalTimeout;
        public uint ReadTotalTimeoutMultiplier;
        public uint ReadTotalTimeoutConstant;
        public uint WriteTotalTimeoutMultiplier;
        public uint WriteTotalTimeoutConstant;
    }

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", SetLastError = true,
                   StringMarshalling = StringMarshalling.Utf16)]
    private static partial SafeFileHandle CreateFile(string fileName, uint access, uint share, nint security,
                                                     uint creation, uint flags, nint template);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetCommState(SafeFileHandle file, ref Dcb dcb);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetCommState(SafeFileHandle file, ref Dcb dcb);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetCommTimeouts(SafeFileHandle file, ref CommTimeouts timeouts);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ReadFile(SafeFileHandle file, ref byte buffer, uint count, out uint read,
                                         nint overlapped);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool WriteFile(SafeFileHandle file, ref byte buffer, uint count, out uint written,
                                          nint overlapped);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PurgeComm(SafeFileHandle file, uint flags);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetupComm(SafeFileHandle file, uint inQueue, uint outQueue);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool FlushFileBuffers(SafeFileHandle file);

#endregion
}