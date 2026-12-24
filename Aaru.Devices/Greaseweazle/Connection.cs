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
using System.Collections.Generic;
using Aaru.CommonTypes.Enums;
using Aaru.Devices.Serial;
using Aaru.Helpers;

namespace Aaru.Devices.Greaseweazle;

/// <summary>
///     A device that speaks the Greaseweazle protocol over a USB serial port: Ma'at on a KryoFlux board, or a
///     Greaseweazle. Commands are not pipelined: each waits for its answer.
/// </summary>
public sealed class Connection : IFloppyBoard
{
    /// <summary>Baud rate that tells the device to abandon what it is doing and wait for a command</summary>
    const uint BAUD_CLEAR_COMMS = 10000;
    /// <summary>Baud rate of normal operation</summary>
    const uint BAUD_NORMAL = 9600;

    /// <summary>"MAAT" read as a little-endian number</summary>
    const uint MAAT_MAGIC = 0x5441414D;

    /// <summary>Longest wait for an answer, in milliseconds</summary>
    const int TIMEOUT = 2000;

    /// <summary>
    ///     Longest wait for a seek to answer, in milliseconds: recalibrating steps up to 260 tracks, 8 ms each by
    ///     default, and a seek across a 255-track disk takes as long; an answer waited for less comes late, and is read
    ///     as the answer to the next command
    /// </summary>
    const int SEEK_TIMEOUT = 10000;

    readonly ISerialPort _port;

    /// <summary>A connection through a port already open, for tests</summary>
    internal Connection(ISerialPort port) => _port = port;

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
    public ErrorNumber Send(Command command, byte[] arguments, int length, out Ack ack, out byte[] data) =>
        Send(command, arguments, length, TIMEOUT, out ack, out data);

    /// <summary>Sends a command and reads its answer, waiting for it up to a time</summary>
    /// <param name="command">Command</param>
    /// <param name="arguments">Its arguments</param>
    /// <param name="length">Bytes of data that follow the answer when the command succeeds</param>
    /// <param name="timeout">Longest wait for the answer, in milliseconds</param>
    /// <param name="ack">The answer</param>
    /// <param name="data">The data, empty if the command failed</param>
    /// <returns>Error number of the transfer: what the device answered is in <paramref name="ack" /></returns>
    public ErrorNumber Send(Command command, byte[] arguments, int length, int timeout, out Ack ack, out byte[] data)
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
        errno = ReadAll(answer, timeout);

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

        info = Models.Parse(data);

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber GetSampleFrequency(out uint frequency)
    {
        ErrorNumber errno = GetFirmwareInfo(out FirmwareInfo info);
        frequency = info.SampleFrequency;

        return errno;
    }

    /// <inheritdoc />
    public bool HasPackedEncoding() =>
        GetMaatExtensions(out MaatExtensions extensions) && (extensions.Features & 1) != 0;

    /// <summary>
    ///     How many capture overruns ended the last flux read: transitions closer than the board can tell apart, as
    ///     noise gives. A read that ended in <see cref="Ack.FluxOverflow" /> with none overflowed because the host did
    ///     not take the flux as fast as it came. Only Ma'at counts them.
    /// </summary>
    /// <param name="overruns">Overruns, 0 if the device does not count them</param>
    /// <returns>Error number</returns>
    public ErrorNumber GetOverruns(out uint overruns)
    {
        overruns = 0;

        ErrorNumber errno = Send(Command.GetInfo, [(byte)InfoIndex.Bandwidth], 32, out Ack ack, out byte[] data);

        if(errno != ErrorNumber.NoError || ack != Ack.Okay) return errno;

        // Bytes Greaseweazle leaves unused (Ma'at spec 05-flux-capture.md, 5.4)
        overruns = BitConverter.ToUInt32(data, 16);

        return ErrorNumber.NoError;
    }

    /// <summary>
    ///     Ma'at's extensions, if the device is Ma'at. Safe on any Greaseweazle-protocol device, which refuses the
    ///     index it does not know.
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

    /// <summary>Sends a command that takes arguments and answers nothing else</summary>
    /// <param name="command">Command</param>
    /// <param name="arguments">Its arguments</param>
    /// <param name="ack">The answer</param>
    /// <returns>Error number of the transfer</returns>
    public ErrorNumber Do(Command command, byte[] arguments, out Ack ack) =>
        Send(command, arguments, 0, out ack, out _);

    /// <summary>Sets the floppy bus type</summary>
    /// <param name="bus">Bus type</param>
    /// <param name="ack">The answer</param>
    /// <returns>Error number of the transfer</returns>
    public ErrorNumber SetBusType(BusType bus, out Ack ack) => Do(Command.SetBusType, [(byte)bus], out ack);

    /// <summary>Selects a drive</summary>
    /// <param name="unit">Drive, as the bus type numbers them</param>
    /// <param name="ack">The answer: <see cref="Ack.BadUnit" /> if the bus has no such drive</param>
    /// <returns>Error number of the transfer</returns>
    public ErrorNumber Select(byte unit, out Ack ack) => Do(Command.Select, [unit], out ack);

    /// <summary>Deselects every drive</summary>
    /// <returns>Error number of the transfer</returns>
    public ErrorNumber Deselect() => Do(Command.Deselect, [], out _);

    /// <summary>Turns a drive's motor on or off, waiting for it to spin up when turned on</summary>
    /// <param name="unit">Drive</param>
    /// <param name="on">On or off</param>
    /// <param name="ack">The answer</param>
    /// <returns>Error number of the transfer</returns>
    public ErrorNumber Motor(byte unit, bool on, out Ack ack) =>
        Do(Command.Motor, [unit, on ? (byte)1 : (byte)0], out ack);

    /// <summary>Moves the head of the selected drive to a cylinder</summary>
    /// <param name="cylinder">Cylinder, 0 to 255</param>
    /// <param name="ack">The answer: <see cref="Ack.NoTrack0" /> if no drive finds track 0</param>
    /// <returns>Error number of the transfer</returns>
    /// <remarks>
    ///     The cylinder is signed: past 127 it is sent in the command's 16-bit form, or it would read as a negative
    ///     one
    /// </remarks>
    public ErrorNumber Seek(byte cylinder, out Ack ack) =>
        Send(Command.Seek, cylinder <= sbyte.MaxValue ? [cylinder] : [cylinder, 0], 0, SEEK_TIMEOUT, out ack, out _);

    /// <summary>Selects the head of the selected drive that is read</summary>
    /// <param name="head">Head, 0 or 1</param>
    /// <param name="ack">The answer</param>
    /// <returns>Error number of the transfer</returns>
    public ErrorNumber Head(byte head, out Ack ack) => Do(Command.Head, [head], out ack);

    /// <summary>Drives a pin of the floppy cable: only the outputs the firmware allows, never a write line</summary>
    /// <param name="pin">Pin, as the cable numbers it</param>
    /// <param name="high">Whether to drive it high</param>
    /// <param name="ack">The answer: <see cref="Ack.BadPin" /> if the pin can not be driven</param>
    /// <returns>Error number of the transfer</returns>
    public ErrorNumber SetPin(byte pin, bool high, out Ack ack) =>
        Do(Command.SetPin, [pin, high ? (byte)1 : (byte)0], out ack);

    /// <summary>Reads a pin of the floppy cable</summary>
    /// <param name="pin">Pin, as the cable numbers it</param>
    /// <param name="high">Whether it is high: active-low signals are asserted when low</param>
    /// <param name="ack">The answer</param>
    /// <returns>Error number of the transfer</returns>
    public ErrorNumber GetPin(byte pin, out bool high, out Ack ack)
    {
        ErrorNumber errno = Send(Command.GetPin, [pin], 1, out ack, out byte[] level);

        high = level.Length > 0 && level[0] != 0;

        return errno;
    }

    /// <summary>
    ///     Brings the device back to waiting for a command after a transfer failed half way, as a flux read cut short
    ///     leaves it: whatever it was doing is abandoned and what was left unread discarded (Greaseweazle's control
    ///     channel, 10000 then 9600 baud). The drive stays as it was; the encoding flux is sent in is set again.
    /// </summary>
    /// <returns>Error number</returns>
    public ErrorNumber Resynchronise()
    {
        ErrorNumber errno = _port.SetBaudRate(BAUD_CLEAR_COMMS);

        if(errno == ErrorNumber.NoError) errno = _port.SetBaudRate(BAUD_NORMAL);

        if(errno == ErrorNumber.NoError) errno = _port.DiscardInput();

        if(errno != ErrorNumber.NoError || Packing is not { } packing) return errno;

        errno = SetFluxEncoding(packing, out Ack ack);

        return errno == ErrorNumber.NoError && ack != Ack.Okay ? ErrorNumber.InOutError : errno;
    }

    /// <summary>
    ///     How flux is sent: <c>null</c> for Greaseweazle's encoding, or the width and base of Ma'at's packed one, as
    ///     <see cref="SetFluxEncoding" /> last set it
    /// </summary>
    public (byte Width, ushort Base)? Packing { get; private set; }

    /// <summary>
    ///     Chooses how flux is sent: Ma'at's packed encoding takes fewer bytes a transition, for flux that comes faster
    ///     than Greaseweazle's encoding can be sent. Only Ma'at has it.
    /// </summary>
    /// <param name="packing">Width and base of the packed encoding, <c>null</c> for Greaseweazle's</param>
    /// <param name="ack">The answer: <see cref="Ack.BadCommand" /> if the device refuses it</param>
    /// <returns>Error number of the transfer</returns>
    public ErrorNumber SetFluxEncoding((byte Width, ushort Base)? packing, out Ack ack)
    {
        byte   encoding = packing is null ? (byte)0 : (byte)1;
        byte   width    = packing?.Width ?? 0;
        ushort @base    = packing?.Base  ?? 0;

        ErrorNumber errno = Do(Command.MaatSetFluxEncoding, [encoding, width, (byte)@base, (byte)(@base >> 8)],
                               out ack);

        if(errno == ErrorNumber.NoError && ack == Ack.Okay) Packing = packing;

        return errno;
    }

    /// <summary>
    ///     Reads flux from the selected drive until a number of index pulses, or a number of ticks, have passed, in
    ///     the encoding last chosen. Whatever the read ends with, the flux sent up to then is returned.
    /// </summary>
    /// <param name="ticks">Ticks to read, 0 for no limit</param>
    /// <param name="indexes">Index pulses to read up to, 0 for no limit</param>
    /// <param name="flux">Ticks between consecutive flux transitions, the first from the start of the read</param>
    /// <param name="pulses">Ticks from the start of the read to each index pulse</param>
    /// <param name="status">
    ///     How the read ended: <see cref="Ack.NoIndex" /> if no index pulse came, <see cref="Ack.FluxOverflow" /> if
    ///     flux came faster than it could be sent, and the read must be repeated
    /// </param>
    /// <param name="pulseCame">Called with the index pulses come so far, as each comes; <c>null</c> for none</param>
    /// <returns>Error number of the transfer</returns>
    public ErrorNumber ReadFlux(uint ticks, ushort indexes, out List<uint> flux, out List<ulong> pulses,
                               out Ack status, Action<int> pulseCame = null)
    {
        FluxDecoder decoder = Packing is { } packing ? new FluxDecoder(packing.Width, packing.Base) : new FluxDecoder();
        flux   = decoder.Intervals;
        pulses = decoder.Indexes;

        ErrorNumber errno = Send(Command.ReadFlux,
                                 [
                                     (byte)ticks, (byte)(ticks >> 8), (byte)(ticks >> 16), (byte)(ticks >> 24),
                                     (byte)indexes, (byte)(indexes >> 8)
                                 ],
                                 0,
                                 out status,
                                 out _);

        if(errno != ErrorNumber.NoError || status != Ack.Okay) return errno;

        // Decoded as it comes: a packed stream's end can only be told so
        byte[] buffer = new byte[65536];

        while(!decoder.Ended)
        {
            errno = _port.Read(buffer, 0, buffer.Length, TIMEOUT, out int read);

            if(errno != ErrorNumber.NoError) return errno;

            if(read == 0) return ErrorNumber.InOutError;

            int before = decoder.Indexes.Count;

            decoder.Feed(buffer.AsSpan(0, read));

            if(decoder.Indexes.Count != before) pulseCame?.Invoke(decoder.Indexes.Count);
        }

        if(decoder.Invalid) return ErrorNumber.InOutError;

        return Do(Command.GetFluxStatus, [], out status);
    }

    /// <summary>Reads exactly as many bytes as the buffer holds</summary>
    ErrorNumber ReadAll(byte[] buffer, int timeout = TIMEOUT)
    {
        int done = 0;

        while(done < buffer.Length)
        {
            ErrorNumber errno = _port.Read(buffer, done, buffer.Length - done, timeout, out int read);

            if(errno != ErrorNumber.NoError) return errno;

            // Nothing in time: the device is not answering
            if(read == 0) return ErrorNumber.InOutError;

            done += read;
        }

        return ErrorNumber.NoError;
    }
}