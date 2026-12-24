// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Connection.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : SuperCard Pro.
//
// --[ Description ] ----------------------------------------------------------
//
//     A connection to a SuperCard Pro, the floppy dumper's board interface over its own protocol.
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
using System.Buffers.Binary;
using System.Collections.Generic;
using Aaru.CommonTypes.Enums;
using Aaru.Devices.Greaseweazle;
using Aaru.Devices.Serial;

namespace Aaru.Devices.SuperCardPro;

/// <summary>
///     A connection to a SuperCard Pro through the serial port its FTDI USB FIFO is seen as. Each command is a packet
///     with a checksum, answered by the command and a response code once done. A flux read goes into the board's
///     memory, and is then sent to the host, so nothing overflows during the read. The floppy dumper drives it through
///     <see cref="IFloppyBoard" />, its answers told in the Greaseweazle protocol's terms. No command that writes to a
///     disk is ever sent.
/// </summary>
public sealed class Connection : IFloppyBoard
{
    /// <summary>Longest wait for an answer, in milliseconds</summary>
    const int TIMEOUT = 2000;

    /// <summary>
    ///     Longest wait for a seek, or a motor to spin up, to answer, in milliseconds: the board steps 5 ms a track by
    ///     default, and waits 750 ms for a motor
    /// </summary>
    const int SEEK_TIMEOUT = 10000;

    /// <summary>
    ///     Longest wait for a flux read to answer, in milliseconds: an index pulse and five revolutions, slow as a disk
    ///     can turn, and the board's own wait for an index pulse that never comes
    /// </summary>
    const int READ_TIMEOUT = 20000;

    /// <summary>Longest quiet on the port that tells an interrupted answer has ended, in milliseconds</summary>
    const int QUIET = 250;

    /// <summary>Recalibrations tried again when track 0 is not found: enough for a head at cylinder 255</summary>
    const int RECALIBRATIONS = 4;

    /// <summary>Transitions a read with no index pulse must hold to tell a turning disk from noise</summary>
    const uint MIN_FLUX_WITHOUT_INDEX = 1000;

    /// <summary>Most bytes read after an interrupted answer before giving up on it ending</summary>
    const int MAX_DISCARDED = Protocol.RAM_SIZE * 2;

    readonly ISerialPort _port;

    /// <summary>Most revolutions a read is asked for: fewer once a read did not fit the board's memory</summary>
    int _perRead = Protocol.MAX_REVOLUTIONS;

    /// <summary>
    ///     Cells of the revolution that made reads go to 8-bit cells, 0 while they are 16-bit: once one revolution
    ///     crosses <see cref="Protocol.FAULTY_OFFSET" /> in 16-bit cells, the next tracks are as dense
    /// </summary>
    uint _cells8;

    /// <summary>
    ///     The drive selected, its motors, side and density, as last set: the board turns every motor off and
    ///     deselects every drive by itself after 20 seconds without commands, and they are set again when it did
    /// </summary>
    int _selected = -1;

    readonly bool[] _motors = new bool[2];

    byte _side;

    bool _density;

    /// <summary>A connection through a port already open, for tests</summary>
    internal Connection(ISerialPort port) => _port = port;

    /// <inheritdoc />
    public void Dispose() => _port.Dispose();

    /// <summary>Opens a SuperCard Pro</summary>
    /// <param name="path">Its serial port</param>
    /// <param name="connection">The connection, <c>null</c> on error</param>
    /// <returns>Error number</returns>
    public static ErrorNumber Open(string path, out Connection connection)
    {
        connection = null;

        ErrorNumber errno = SerialPorts.Open(path, out ISerialPort port);

        if(errno != ErrorNumber.NoError) return errno;

        connection = new Connection(port);

        // Whatever a previous host left unread is discarded
        errno = connection.Resynchronise();

        if(errno == ErrorNumber.NoError) return errno;

        connection.Dispose();
        connection = null;

        return errno;
    }

    /// <summary>Sends a command and reads its answer</summary>
    /// <param name="command">Command</param>
    /// <param name="payload">Its payload</param>
    /// <param name="timeout">Longest wait for the answer, in milliseconds</param>
    /// <param name="response">The response code</param>
    /// <returns>Error number of the transfer: what the board answered is in <paramref name="response" /></returns>
    ErrorNumber Send(Command command, ReadOnlySpan<byte> payload, int timeout, out Response response)
    {
        response = Response.Unused;

        // The whole packet at once: the board gives up on one that does not all come within 1 ms
        byte[] packet = Protocol.Packet(command, payload);

        ErrorNumber errno = _port.Write(packet, 0, packet.Length, TIMEOUT);

        if(errno != ErrorNumber.NoError) return errno;

        return ReadResponse(command, timeout, out response);
    }

    /// <summary>Reads the answer to a command: the command and a response code</summary>
    ErrorNumber ReadResponse(Command command, int timeout, out Response response)
    {
        response = Response.Unused;

        byte[] answer = new byte[2];

        ErrorNumber errno = ReadAll(answer, timeout);

        if(errno != ErrorNumber.NoError) return errno;

        // Some commands answer late: an answer to another command means the two are out of step
        if(answer[0] != (byte)command) return ErrorNumber.InOutError;

        response = (Response)answer[1];

        return ErrorNumber.NoError;
    }

    /// <summary>Sends a command that answers data after a good response, and reads the data</summary>
    ErrorNumber Get(Command command, int length, out Response response, out byte[] data)
    {
        data = [];

        ErrorNumber errno = Send(command, [], TIMEOUT, out response);

        if(errno != ErrorNumber.NoError || response != Response.Ok) return errno;

        data = new byte[length];

        return ReadAll(data, TIMEOUT);
    }

    /// <summary>The board's hardware and firmware versions: version in the high nibble, revision in the low</summary>
    /// <param name="hardware">Hardware version</param>
    /// <param name="firmware">Firmware version</param>
    /// <returns>Error number; <see cref="ErrorNumber.InOutError" /> if the board refused</returns>
    public ErrorNumber GetInfo(out byte hardware, out byte firmware)
    {
        hardware = 0;
        firmware = 0;

        ErrorNumber errno = Get(Command.Info, 2, out Response response, out byte[] data);

        if(errno != ErrorNumber.NoError) return errno;

        if(response != Response.Ok) return ErrorNumber.InOutError;

        hardware = data[0];
        firmware = data[1];

        return ErrorNumber.NoError;
    }

    /// <summary>The state of the drive lines (<see cref="StatusBits" />)</summary>
    /// <param name="status">The status word</param>
    /// <returns>Error number; <see cref="ErrorNumber.InOutError" /> if the board refused</returns>
    public ErrorNumber GetStatus(out ushort status)
    {
        status = 0;

        ErrorNumber errno = Get(Command.Status, 2, out Response response, out byte[] data);

        if(errno != ErrorNumber.NoError) return errno;

        if(response != Response.Ok) return ErrorNumber.InOutError;

        status = BinaryPrimitives.ReadUInt16BigEndian(data);

        return ErrorNumber.NoError;
    }

    /// <summary>
    ///     Reads flux of the selected drive into the board's memory, from an index pulse, and tells the revolutions
    ///     read
    /// </summary>
    /// <param name="revolutions">Revolutions, 1 to 5</param>
    /// <param name="read">The revolutions read, empty if the read failed</param>
    /// <param name="response">How the read ended</param>
    /// <param name="flags">How to read: from an index pulse unless told otherwise</param>
    /// <returns>Error number of the transfer</returns>
    public ErrorNumber ReadFluxToRam(byte revolutions, out RevolutionInfo[] read, out Response response,
                                     FluxFlags flags = FluxFlags.Index)
    {
        read = [];

        ErrorNumber errno = Send(Command.ReadFlux, [revolutions, (byte)flags], READ_TIMEOUT, out response);

        if(errno != ErrorNumber.NoError || response != Response.Ok) return errno;

        errno = Get(Command.GetFluxInfo, FluxCapture.INFO_SIZE, out response, out byte[] info);

        if(errno != ErrorNumber.NoError || response != Response.Ok) return errno;

        read = FluxCapture.ParseInfo(info);

        return ErrorNumber.NoError;
    }

    /// <summary>
    ///     Whether flux comes from the selected drive when a read does not wait for an index pulse: a read from an index
    ///     pulse that answers there was none, while flux comes, is of a revolution longer than the board waits for (about
    ///     400 ms, firmware 1.2), as a 150 rpm drive's, not of an empty drive
    /// </summary>
    /// <returns><c>true</c> if flux comes</returns>
    public bool FluxWithoutIndex()
    {
        ErrorNumber errno = ReadFluxToRam(1, out RevolutionInfo[] read, out Response response, FluxFlags.None);

        return errno == ErrorNumber.NoError && response == Response.Ok && read.Length > 0 &&
               read[0].Cells > MIN_FLUX_WITHOUT_INDEX;
    }

    /// <summary>Takes part of the board's memory</summary>
    /// <param name="offset">Where in it</param>
    /// <param name="length">How many bytes</param>
    /// <param name="data">The bytes</param>
    /// <param name="response">The response, sent after the bytes</param>
    /// <returns>Error number of the transfer</returns>
    public ErrorNumber ReadRam(uint offset, uint length, out byte[] data, out Response response)
    {
        response = Response.Unused;
        data     = new byte[length];

        byte[] payload = new byte[8];
        BinaryPrimitives.WriteUInt32BigEndian(payload,             offset);
        BinaryPrimitives.WriteUInt32BigEndian(payload.AsSpan(4), length);

        byte[] packet = Protocol.Packet(Command.SendRamUsb, payload);

        ErrorNumber errno = _port.Write(packet, 0, packet.Length, TIMEOUT);

        if(errno != ErrorNumber.NoError) return errno;

        // Unlike every other command, the answer comes after the data
        errno = ReadAll(data, TIMEOUT);

        if(errno != ErrorNumber.NoError) return errno;

        return ReadResponse(Command.SendRamUsb, TIMEOUT, out response);
    }

    /// <summary>Reads exactly as many bytes as the buffer holds</summary>
    ErrorNumber ReadAll(byte[] buffer, int timeout)
    {
        int done = 0;

        while(done < buffer.Length)
        {
            ErrorNumber errno = _port.Read(buffer, done, buffer.Length - done, timeout, out int read);

            if(errno != ErrorNumber.NoError) return errno;

            // Nothing in time: the board is not answering
            if(read == 0) return ErrorNumber.InOutError;

            done += read;
        }

        return ErrorNumber.NoError;
    }

    /// <summary>A response code in the Greaseweazle protocol's terms, which the floppy dumper understands</summary>
    /// <param name="response">Response code</param>
    /// <returns>The answer it means</returns>
    public static Ack ToAck(Response response) => response switch
                                                  {
                                                      Response.Ok              => Ack.Okay,
                                                      Response.NoTrack0        => Ack.NoTrack0,
                                                      Response.NoDriveSelected => Ack.NoUnit,
                                                      Response.NoIndex or Response.NoDisk or Response.NotReady
                                                       or Response.NoMotor => Ack.NoIndex,
                                                      Response.ReadTooLong    => Ack.FluxOverflow,
                                                      Response.WriteProtected => Ack.WriteProtected,
                                                      Response.BadRam         => Ack.OutOfSram,
                                                      _                       => Ack.BadCommand
                                                  };

#region IFloppyBoard

    /// <inheritdoc />
    /// <remarks>The SuperCard Pro sends flux in its own 16-bit encoding only</remarks>
    public (byte Width, ushort Base)? Packing => null;

    /// <inheritdoc />
    public ErrorNumber GetSampleFrequency(out uint frequency)
    {
        frequency = Protocol.SAMPLE_FREQUENCY;

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public bool HasPackedEncoding() => false;

    /// <inheritdoc />
    public ErrorNumber SetFluxEncoding((byte Width, ushort Base)? packing, out Ack ack)
    {
        ack = packing is null ? Ack.Okay : Ack.BadCommand;

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    /// <remarks>The SuperCard Pro does not count them</remarks>
    public ErrorNumber GetOverruns(out uint overruns)
    {
        overruns = 0;

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    /// <remarks>
    ///     The SuperCard Pro drives a PC cable: drives A and B, each with its own select and motor line. None leaves
    ///     every drive deselected and stopped.
    /// </remarks>
    public ErrorNumber SetBusType(BusType bus, out Ack ack)
    {
        ack = Ack.Okay;

        switch(bus)
        {
            case BusType.IbmPc:
                return ErrorNumber.NoError;
            case BusType.None:
                Motor(0, false, out _);
                Motor(1, false, out _);

                return Deselect();
            default:
                ack = Ack.BadCommand;

                return ErrorNumber.NoError;
        }
    }

    /// <inheritdoc />
    /// <remarks>
    ///     The other drive is deselected first: seeks and the density and side work on one drive at a time
    /// </remarks>
    public ErrorNumber Select(byte unit, out Ack ack)
    {
        ack = Ack.BadUnit;

        if(unit > 1) return ErrorNumber.NoError;

        ErrorNumber errno = Send(unit == 0 ? Command.DeselectB : Command.DeselectA, [], TIMEOUT, out _);

        if(errno != ErrorNumber.NoError) return errno;

        errno = Send(unit == 0 ? Command.SelectA : Command.SelectB, [], TIMEOUT, out Response response);
        ack   = ToAck(response);

        if(errno == ErrorNumber.NoError && response == Response.Ok) _selected = unit;

        return errno;
    }

    /// <inheritdoc />
    public ErrorNumber Deselect()
    {
        _selected = -1;

        ErrorNumber errno = Send(Command.DeselectA, [], TIMEOUT, out _);

        return errno != ErrorNumber.NoError ? errno : Send(Command.DeselectB, [], TIMEOUT, out _);
    }

    /// <inheritdoc />
    public ErrorNumber Motor(byte unit, bool on, out Ack ack)
    {
        ack = Ack.BadUnit;

        if(unit > 1) return ErrorNumber.NoError;

        Command command = (unit, on) switch
                          {
                              (0, true)  => Command.MotorAOn,
                              (0, false) => Command.MotorAOff,
                              (_, true)  => Command.MotorBOn,
                              _          => Command.MotorBOff
                          };

        ErrorNumber errno = Send(command, [], SEEK_TIMEOUT, out Response response);
        ack = ToAck(response);

        if(errno == ErrorNumber.NoError && response == Response.Ok) _motors[unit] = on;

        return errno;
    }

    /// <inheritdoc />
    public ErrorNumber Seek(byte cylinder, out Ack ack)
    {
        ErrorNumber errno = SendSeek(cylinder, out Response response);

        // The board deselected the drive by itself after a while without commands
        if(errno == ErrorNumber.NoError && response == Response.NoDriveSelected && Restore())
            errno = SendSeek(cylinder, out response);

        ack = ToAck(response);

        return errno;
    }

    /// <summary>
    ///     Recalibrates for cylinder 0, steps to any other. The board gives up recalibrating after fewer steps than a
    ///     head can be away, as one left at cylinder 255 by other software, and answers that track 0 was not
    ///     found: it is asked again, each time stepping the head further out.
    /// </summary>
    ErrorNumber SendSeek(byte cylinder, out Response response)
    {
        if(cylinder != 0) return Send(Command.StepTo, [cylinder], SEEK_TIMEOUT, out response);

        ErrorNumber errno = Send(Command.Seek0, [], SEEK_TIMEOUT, out response);

        for(int again = 0; again < RECALIBRATIONS && errno == ErrorNumber.NoError && response == Response.NoTrack0;
            again++)
            errno = Send(Command.Seek0, [], SEEK_TIMEOUT, out response);

        return errno;
    }

    /// <inheritdoc />
    public ErrorNumber Head(byte head, out Ack ack)
    {
        ErrorNumber errno = Send(Command.Side, [head], TIMEOUT, out Response response);
        ack = ToAck(response);

        if(errno == ErrorNumber.NoError && response == Response.Ok) _side = head;

        return errno;
    }

    /// <summary>
    ///     Selects the drive again, turns its motor on and sets its side and density as they were, after the board
    ///     turned them off by itself
    /// </summary>
    /// <returns><c>true</c> if a drive was selected to restore</returns>
    bool Restore()
    {
        if(_selected < 0) return false;

        byte unit = (byte)_selected;

        if(Select(unit, out Ack ack) != ErrorNumber.NoError || ack != Ack.Okay) return false;

        if(_motors[unit] && (Motor(unit, true, out ack) != ErrorNumber.NoError || ack != Ack.Okay)) return false;

        return Head(_side, out ack) == ErrorNumber.NoError && ack == Ack.Okay &&
               SetPin(Pins.DENSITY, _density, out ack) == ErrorNumber.NoError && ack == Ack.Okay;
    }

    /// <inheritdoc />
    /// <remarks>Only the density line can be driven: high for high density, as on a PC</remarks>
    public ErrorNumber SetPin(byte pin, bool high, out Ack ack)
    {
        ack = Ack.BadPin;

        if(pin != Pins.DENSITY) return ErrorNumber.NoError;

        ErrorNumber errno = Send(Command.SelectDensity, [high ? (byte)1 : (byte)0], TIMEOUT, out Response response);
        ack = ToAck(response);

        if(errno == ErrorNumber.NoError && response == Response.Ok) _density = high;

        return errno;
    }

    /// <inheritdoc />
    /// <remarks>
    ///     The pins the drive status word tells: density, track 0, write protect and ready; not the index, which the
    ///     board times itself
    /// </remarks>
    public ErrorNumber GetPin(byte pin, out bool high, out Ack ack)
    {
        high = true;
        ack  = Ack.BadPin;

        ushort bit = pin switch
                     {
                         Pins.DENSITY       => StatusBits.DENSITY,
                         Pins.TRACK0        => StatusBits.TRACK0,
                         Pins.WRITE_PROTECT => StatusBits.WRITE_PROTECT,
                         Pins.READY         => StatusBits.READY,
                         _                  => 0
                     };

        if(bit == 0) return ErrorNumber.NoError;

        ErrorNumber errno = GetStatus(out ushort status);

        if(errno != ErrorNumber.NoError) return errno;

        high = (status & bit) != 0;
        ack  = Ack.Okay;

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    /// <remarks>
    ///     The SuperCard Pro has no channel to abandon a command: what is left of an interrupted answer is read until
    ///     the port is quiet, and discarded
    /// </remarks>
    public ErrorNumber Resynchronise()
    {
        byte[] buffer    = new byte[65536];
        int    discarded = 0;

        while(discarded < MAX_DISCARDED)
        {
            ErrorNumber errno = _port.Read(buffer, 0, buffer.Length, QUIET, out int read);

            if(errno != ErrorNumber.NoError) return errno;

            if(read == 0) return _port.DiscardInput();

            discarded += read;
        }

        return ErrorNumber.InOutError;
    }

    /// <inheritdoc />
    /// <remarks>
    ///     The SuperCard Pro reads from an index pulse, up to five revolutions at a time, into its memory: more
    ///     revolutions are read in several reads, each going on from the index pulse the one before ended at, and a
    ///     read too big for its memory is read again in fewer. A revolution that crosses the cell the board stores wrong,
    ///     at 256 KiB, is read again in 8-bit cells, as are the tracks after it. A read by ticks alone is not possible.
    ///     A read that does not fit with one revolution ends in <see cref="Ack.FluxOverflow" />.
    /// </remarks>
    public ErrorNumber ReadFlux(uint ticks, ushort indexes, out List<uint> flux, out List<ulong> pulses,
                                out Ack status, Action<int> pulseCame = null)
    {
        FluxCapture capture = new();
        flux   = capture.Intervals;
        pulses = capture.Indexes;
        status = Ack.BadCommand;

        if(indexes == 0) return ErrorNumber.NoError;

        // One index pulse more than revolutions: the first starts the first revolution
        int  wanted   = Math.Max(1, indexes - 1);
        bool restored = false;

        while(capture.Revolutions < wanted)
        {
            byte      asked = (byte)Math.Min(_perRead, wanted - capture.Revolutions);
            FluxFlags flags = FluxFlags.Index;
            int       width = 2;

            // In 8-bit cells, as many revolutions as end before the faulty cell
            if(_cells8 > 0)
            {
                flags |= FluxFlags.BitCellSize8;
                width =  1;
                asked =  (byte)Math.Clamp(Protocol.FAULTY_OFFSET / _cells8, 1, asked);
            }

            ErrorNumber errno = ReadFluxToRam(asked, out RevolutionInfo[] read, out Response response, flags);

            if(errno != ErrorNumber.NoError) return errno;

            // The board deselected the drive, or stopped its motor, by itself after a while without commands
            if(response is Response.NoDriveSelected or Response.NoMotor && !restored)
            {
                restored = true;

                if(Restore()) continue;
            }

            if(response == Response.ReadTooLong && asked > 1)
            {
                // Remembered: the next tracks are as dense
                _perRead = asked - 1;

                continue;
            }

            if(response != Response.Ok)
            {
                status = ToAck(response);

                return ErrorNumber.NoError;
            }

            if(read.Length == 0)
            {
                status = Ack.NoIndex;

                return ErrorNumber.NoError;
            }

            // One revolution of 16-bit cells crossing the faulty cell: read again, and from now on, in 8-bit cells
            if(_cells8 == 0 && read.Length == 1 && FluxCapture.Bytes(read) > Protocol.FAULTY_OFFSET)
            {
                _cells8 = Math.Max(1, read[0].Cells);

                continue;
            }

            errno = ReadRam(0, (uint)FluxCapture.Bytes(read, width), out byte[] ram, out response);

            if(errno != ErrorNumber.NoError) return errno;

            if(response != Response.Ok || !capture.Append(ram, read, width)) return ErrorNumber.InOutError;

            pulseCame?.Invoke(capture.Indexes.Count);
        }

        status = Ack.Okay;

        return ErrorNumber.NoError;
    }

#endregion
}