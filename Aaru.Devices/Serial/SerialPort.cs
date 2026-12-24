// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : SerialPort.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Serial ports.
//
// --[ Description ] ----------------------------------------------------------
//
//     Serial ports: what the boot ROM of a KryoFlux board and Ma'at talk through.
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
using Aaru.CommonTypes.Enums;

namespace Aaru.Devices.Serial;

/// <summary>
///     A serial port, as USB CDC-ACM devices are: the SAM-BA boot ROM of a KryoFlux board and Ma'at, which uses the baud
///     rate as a control channel (plan §6.7)
/// </summary>
public interface ISerialPort : IDisposable
{
    /// <summary>Path it was opened by</summary>
    string Path { get; }

    /// <summary>Sets the baud rate: on a USB serial port, only a number the device is told</summary>
    /// <param name="baudRate">Baud rate, any value</param>
    /// <returns>Error number</returns>
    ErrorNumber SetBaudRate(uint baudRate);

    /// <summary>Reads what has arrived, waiting for something to arrive up to a time</summary>
    /// <param name="buffer">Buffer to read into</param>
    /// <param name="offset">Where in the buffer</param>
    /// <param name="count">Most bytes to read</param>
    /// <param name="timeout">Longest wait for the first byte, in milliseconds</param>
    /// <param name="read">Bytes read, 0 if none arrived in time</param>
    /// <returns>Error number</returns>
    ErrorNumber Read(byte[] buffer, int offset, int count, int timeout, out int read);

    /// <summary>Writes every byte, waiting for the port up to a time</summary>
    /// <param name="buffer">Bytes to write</param>
    /// <param name="offset">Where in the buffer they start</param>
    /// <param name="count">How many</param>
    /// <param name="timeout">Longest wait for the port to take more, in milliseconds</param>
    /// <returns>Error number: <see cref="ErrorNumber.TryAgain" /> if the port took no more in time</returns>
    ErrorNumber Write(byte[] buffer, int offset, int count, int timeout);

    /// <summary>Discards what has arrived and not been read</summary>
    /// <returns>Error number</returns>
    ErrorNumber DiscardInput();

    /// <summary>Waits until everything written has been sent</summary>
    /// <returns>Error number</returns>
    ErrorNumber Drain();
}

/// <summary>Opens serial ports on the operating system Aaru runs on</summary>
public static class SerialPorts
{
    /// <summary>Opens a serial port, raw, for this process alone</summary>
    /// <param name="path">Its path, as the operating system names it</param>
    /// <param name="port">The port, <c>null</c> on error</param>
    /// <returns>Error number</returns>
    public static ErrorNumber Open(string path, out ISerialPort port)
    {
        port = null;

        if(OperatingSystem.IsLinux()) return Linux.SerialPort.Open(path, out port);

        if(OperatingSystem.IsMacOS()) return MacOS.SerialPort.Open(path, out port);

        if(OperatingSystem.IsWindows()) return Windows.SerialPort.Open(path, out port);

        return ErrorNumber.NotSupported;
    }
}