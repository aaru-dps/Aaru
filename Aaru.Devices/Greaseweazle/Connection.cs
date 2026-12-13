// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Connection.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Greaseweazle protocol.
//
// --[ Description ] ----------------------------------------------------------
//
//     A connection to a device that speaks the Greaseweazle protocol over a serial port.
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
using Aaru.Devices.Serial;
using Aaru.Helpers;

namespace Aaru.Devices.Greaseweazle;

/// <summary>
///     A device that speaks the Greaseweazle protocol over a USB serial port: Ma'at on a KryoFlux board, or a
///     Greaseweazle. Commands are not pipelined: each waits for its answer.
/// </summary>
public sealed class Connection : IDisposable
{
    /// <summary>Baud rate that tells the device to abandon what it is doing and wait for a command</summary>
    const uint BAUD_CLEAR_COMMS = 10000;
    /// <summary>Baud rate of normal operation</summary>
    const uint BAUD_NORMAL = 9600;

    /// <summary>"MAAT" read as a little-endian number</summary>
    const uint MAAT_MAGIC = 0x5441414D;

    /// <summary>Longest wait for an answer, in milliseconds</summary>
    const int TIMEOUT = 2000;

    readonly ISerialPort _port;

    Connection(ISerialPort port) => _port = port;

    /// <inheritdoc />
    public void Dispose() => _port.Dispose();

    /// <summary>Opens a device and brings its protocol to a known state</summary>
    /// <param name="path">Its serial port</param>
    /// <param name="connection">The connection, <c>null</c> on error</param>
    /// <returns>Error number</returns>
    public static ErrorNumber Open(string path, out Connection connection)
    {
        connection = null;

        ErrorNumber errno = SerialPorts.Open(path, out ISerialPort port);

        if(errno != ErrorNumber.NoError) return errno;

        // Whatever a previous host left half done is abandoned, and anything it left unread discarded
        errno = port.SetBaudRate(BAUD_CLEAR_COMMS);

        if(errno == ErrorNumber.NoError) errno = port.SetBaudRate(BAUD_NORMAL);

        if(errno == ErrorNumber.NoError) errno = port.DiscardInput();

        if(errno != ErrorNumber.NoError)
        {
            port.Dispose();

            return errno;
        }

        connection = new Connection(port);

        return ErrorNumber.NoError;
    }

    /// <summary>Sends a command and reads its answer</summary>
    /// <param name="command">Command</param>
    /// <param name="arguments">Its arguments</param>
    /// <param name="length">Bytes of data that follow the answer when the command succeeds</param>
    /// <param name="ack">The answer</param>
    /// <param name="data">The data, empty if the command failed</param>
    /// <returns>Error number of the transfer: what the device answered is in <paramref name="ack" /></returns>
    public ErrorNumber Send(Command command, byte[] arguments, int length, out Ack ack, out byte[] data)
    {
        ack  = Ack.BadCommand;
        data = [];

        byte[] packet = new byte[2 + arguments.Length];
        packet[0] = (byte)command;
        packet[1] = (byte)packet.Length;
        Array.Copy(arguments, 0, packet, 2, arguments.Length);

        ErrorNumber errno = _port.Write(packet, 0, packet.Length, TIMEOUT);

        if(errno != ErrorNumber.NoError) return errno;

        byte[] answer = new byte[2];
        errno = ReadAll(answer);

        if(errno != ErrorNumber.NoError) return errno;

        if(answer[0] != (byte)command) return ErrorNumber.InOutError;

        ack = (Ack)answer[1];

        if(ack != Ack.Okay || length == 0) return ErrorNumber.NoError;

        data = new byte[length];

        return ReadAll(data);
    }

    /// <summary>What the firmware says of itself</summary>
    /// <param name="info">The information</param>
    /// <returns>Error number</returns>
    public ErrorNumber GetFirmwareInfo(out FirmwareInfo info)
    {
        info = default(FirmwareInfo);

        ErrorNumber errno = Send(Command.GetInfo, [(byte)InfoIndex.Firmware], 32, out Ack ack, out byte[] data);

        if(errno != ErrorNumber.NoError) return errno;

        if(ack != Ack.Okay) return ErrorNumber.InOutError;

        info = Marshal.ByteArrayToStructureLittleEndian<FirmwareInfo>(data);

        return ErrorNumber.NoError;
    }

    /// <summary>
    ///     Ma'at's extensions, if the device is Ma'at. Safe on any Greaseweazle-protocol device, which refuses the index
    ///     it does not know.
    /// </summary>
    /// <param name="extensions">The extensions</param>
    /// <returns><c>true</c> if the device is Ma'at</returns>
    public bool GetMaatExtensions(out MaatExtensions extensions)
    {
        extensions = default(MaatExtensions);

        if(Send(Command.GetInfo, [(byte)InfoIndex.MaatExtensions], 32, out Ack ack, out byte[] data) !=
           ErrorNumber.NoError ||
           ack != Ack.Okay)
            return false;

        extensions = Marshal.ByteArrayToStructureLittleEndian<MaatExtensions>(data);

        // Another firmware may use the same index for something else: only Ma'at's magic counts
        return extensions.Magic == MAAT_MAGIC;
    }

    /// <summary>Reads exactly as many bytes as the buffer holds</summary>
    ErrorNumber ReadAll(byte[] buffer)
    {
        int done = 0;

        while(done < buffer.Length)
        {
            ErrorNumber errno = _port.Read(buffer, done, buffer.Length - done, TIMEOUT, out int read);

            if(errno != ErrorNumber.NoError) return errno;

            // Nothing in time: the device is not answering
            if(read == 0) return ErrorNumber.InOutError;

            done += read;
        }

        return ErrorNumber.NoError;
    }
}