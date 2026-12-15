// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : SuperCardProTests.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Aaru unit testing.
//
// --[ License ] --------------------------------------------------------------
//
//     This program is free software: you can redistribute it and/or modify
//     it under the terms of the GNU General Public License as
//     published by the Free Software Foundation, either version 3 of the
//     License, or (at your option) any later version.
//
//     This program is distributed in the hope that it will be useful,
//     but WITHOUT ANY WARRANTY; without even the implied warranty of
//     MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
//     GNU General Public License for more details.
//
//     You should have received a copy of the GNU General Public License
//     along with this program.  If not, see <http://www.gnu.org/licenses/>.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/

using System;
using System.Collections.Generic;
using System.Linq;
using Aaru.CommonTypes.Enums;
using Aaru.Devices.Greaseweazle;
using Aaru.Devices.Serial;
using Aaru.Devices.SuperCardPro;
using FluentAssertions;
using NUnit.Framework;
using Command = Aaru.Devices.SuperCardPro.Command;
using Connection = Aaru.Devices.SuperCardPro.Connection;

namespace Aaru.Tests.Unit.Devices;

/// <summary>
///     A SuperCard Pro answers as its SDK says: packets checked by their checksum, a response after each, data after
///     the response for the commands that return some, and after the data for the memory transfer
/// </summary>
sealed class FakeSuperCardPro : ISerialPort
{
    /// <summary>Ticks of a revolution at 300 rpm, sampled at 40 MHz</summary>
    public const uint REVOLUTION = 8000000;

    /// <summary>Ticks between transitions of the fake track: 4 µs</summary>
    public const ushort CELL = 160;

    readonly Queue<byte> _answer = new();

    /// <summary>Flux of the last read, as the board's memory holds it</summary>
    byte[] _ram = [];

    /// <summary>Revolutions of the last read</summary>
    RevolutionInfo[] _read = [];

    int _selected = -1;

    /// <summary>Whether every drive was turned off, until one is selected again</summary>
    bool _off;

    /// <summary>Most revolutions a read fits in the board's memory</summary>
    public int Fits { get; init; } = Protocol.MAX_REVOLUTIONS;

    /// <summary>Ticks between transitions of the track</summary>
    public ushort Cell { get; init; } = CELL;

    /// <summary>Whether the cell stored at 256 KiB comes out wrong, as on the real board with fast flux</summary>
    public bool Faulty { get; init; }

    /// <summary>Whether a drive answers on unit 0</summary>
    public bool Drive { get; init; } = true;

    /// <summary>Whether the board turned everything off by itself before the first read, as after 20 s idle</summary>
    public bool AutoOff { get; set; }

    /// <summary>Whether a disk turns in the drive</summary>
    public bool Disk { get; init; } = true;

    /// <summary>
    ///     Whether its revolution is longer than the board waits for an index pulse, as a 150 rpm drive's: reads from an
    ///     index pulse find none, reads that do not wait for one get flux
    /// </summary>
    public bool SlowRevolution { get; init; }

    /// <summary>Drive status word: not write protected, ready, at track 0, high density</summary>
    public ushort Status { get; set; } = 0x01C0;

    /// <summary>Packets received, in order</summary>
    public List<byte[]> Received { get; } = [];

    /// <inheritdoc />
    public string Path => "/dev/fake";

    /// <inheritdoc />
    public void Dispose() { }

    /// <inheritdoc />
    public ErrorNumber SetBaudRate(uint baudRate) => ErrorNumber.NoError;

    /// <inheritdoc />
    public ErrorNumber Read(byte[] buffer, int offset, int count, int timeout, out int read)
    {
        read = 0;

        while(read < count && _answer.Count > 0) buffer[offset + read++] = _answer.Dequeue();

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber Write(byte[] buffer, int offset, int count, int timeout)
    {
        byte[] packet = buffer.AsSpan(offset, count).ToArray();
        Received.Add(packet);

        Command command = (Command)packet[0];

        if(packet.Length != packet[1] + 3 || Protocol.Checksum(packet.AsSpan(0, packet.Length - 1)) != packet[^1])
        {
            Answer(command, Response.Checksum);

            return ErrorNumber.NoError;
        }

        byte[] payload = packet.AsSpan(2, packet[1]).ToArray();

        switch(command)
        {
            case Command.SelectA:
                _selected = 0;
                _off      = false;
                Answer(command, Response.Ok);

                break;
            case Command.SelectB:
                _selected = 1;
                _off      = false;
                Answer(command, Response.Ok);

                break;
            case Command.Seek0:
            case Command.StepTo:
                Answer(command,
                       _selected < 0
                           ? Response.NoDriveSelected
                           : _selected == 0 && Drive
                               ? Response.Ok
                               : Response.NoTrack0);

                break;
            case Command.Status:
                Answer(command, Response.Ok);
                _answer.Enqueue((byte)(Status >> 8));
                _answer.Enqueue((byte)Status);

                break;
            case Command.Info:
                Answer(command, Response.Ok);
                _answer.Enqueue(0x10);
                _answer.Enqueue(0x13);

                break;
            case Command.ReadFlux:
                ReadFlux(payload[0], (FluxFlags)payload[1]);

                break;
            case Command.GetFluxInfo:
                Answer(command, Response.Ok);

                for(int i = 0; i < Protocol.MAX_REVOLUTIONS; i++)
                {
                    RevolutionInfo revolution = i < _read.Length ? _read[i] : default(RevolutionInfo);
                    BigEndian(revolution.IndexTime);
                    BigEndian(revolution.Cells);
                }

                break;
            case Command.SendRamUsb:
                uint start  = (uint)(payload[0] << 24 | payload[1] << 16 | payload[2] << 8 | payload[3]);
                uint length = (uint)(payload[4] << 24 | payload[5] << 16 | payload[6] << 8 | payload[7]);

                foreach(byte b in _ram.AsSpan((int)start, (int)length)) _answer.Enqueue(b);

                Answer(command, Response.Ok);

                break;
            case Command.Side:
            case Command.SelectDensity:
            case Command.DeselectA:
            case Command.DeselectB:
            case Command.MotorAOn:
            case Command.MotorBOn:
            case Command.MotorAOff:
            case Command.MotorBOff:
                Answer(command, Response.Ok);

                break;
            default:
                Answer(command, Response.BadCommand);

                break;
        }

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber DiscardInput()
    {
        _answer.Clear();

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber Drain() => ErrorNumber.NoError;

    /// <summary>Commands received, in order</summary>
    public IEnumerable<Command> Commands => Received.Select(static p => (Command)p[0]);

    /// <summary>Reads revolutions of a track whose transitions are all <see cref="Cell" /> ticks apart</summary>
    void ReadFlux(byte revolutions, FluxFlags flags)
    {
        if(AutoOff)
        {
            AutoOff   = false;
            _off      = true;
            _selected = -1;
        }

        if(_off)
        {
            Answer(Command.ReadFlux, Response.NoDriveSelected);

            return;
        }

        if(!Disk || SlowRevolution && (flags & FluxFlags.Index) != 0)
        {
            Answer(Command.ReadFlux, Response.NoIndex);

            return;
        }

        if(revolutions > Fits)
        {
            Answer(Command.ReadFlux, Response.ReadTooLong);

            return;
        }

        uint       cells = REVOLUTION / Cell;
        bool       bits8 = (flags & FluxFlags.BitCellSize8) != 0;
        List<byte> ram   = [];
        _read = new RevolutionInfo[revolutions];

        for(int r = 0; r < revolutions; r++)
        {
            for(int c = 0; c < cells; c++)
            {
                if(bits8)
                {
                    ram.Add((byte)Cell);

                    continue;
                }

                ram.Add((byte)(Cell >> 8));
                ram.Add((byte)Cell);
            }

            _read[r] = new RevolutionInfo(REVOLUTION, cells);
        }

        if(Faulty && ram.Count > Protocol.FAULTY_OFFSET + 1)
        {
            ram[Protocol.FAULTY_OFFSET]     = (byte)(Cell * 2 >> 8);
            ram[Protocol.FAULTY_OFFSET + 1] = (byte)(Cell * 2);
        }

        _ram = ram.ToArray();
        Answer(Command.ReadFlux, Response.Ok);
    }

    void BigEndian(uint value)
    {
        _answer.Enqueue((byte)(value >> 24));
        _answer.Enqueue((byte)(value >> 16));
        _answer.Enqueue((byte)(value >> 8));
        _answer.Enqueue((byte)value);
    }

    void Answer(Command command, Response response)
    {
        _answer.Enqueue((byte)command);
        _answer.Enqueue((byte)response);
    }
}

/// <summary>The SuperCard Pro's protocol, and the floppy board interface over it</summary>
[TestFixture]
public class SuperCardProTests
{
    [Test]
    public void Checksums_are_those_of_the_sdk()
    {
        // Examples of the SDK v1.7
        Protocol.Packet(Command.SelectA, []).Should().Equal(0x80, 0x00, 0xCA);
        Protocol.Packet(Command.MotorAOn, []).Should().Equal(0x84, 0x00, 0xCE);
        Protocol.Packet(Command.Seek0, []).Should().Equal(0x88, 0x00, 0xD2);
        Protocol.Packet(Command.StepTo, [0x23]).Should().Equal(0x89, 0x01, 0x23, 0xF7);
        Protocol.Packet(Command.SelectDensity, [0]).Should().Equal(0x8C, 0x01, 0x00, 0xD7);
        Protocol.Packet(Command.SelectDensity, [1]).Should().Equal(0x8C, 0x01, 0x01, 0xD8);
        Protocol.Packet(Command.Side, [1]).Should().Equal(0x8D, 0x01, 0x01, 0xD9);
        Protocol.Packet(Command.Status, []).Should().Equal(0x8E, 0x00, 0xD8);
        Protocol.Packet(Command.GetFluxInfo, []).Should().Equal(0xA1, 0x00, 0xEB);
        Protocol.Packet(Command.Info, []).Should().Equal(0xD0, 0x00, 0x1A);
    }

    [Test]
    public void Versions_are_nibbles()
    {
        Protocol.Version(0x13).Should().Be("1.3");
        Protocol.Version(0x24).Should().Be("2.4");
    }

    [Test]
    public void Flux_info_stops_at_the_first_revolution_not_read()
    {
        byte[] info = new byte[FluxCapture.INFO_SIZE];
        info[3]  = 0x10;
        info[7]  = 0x02;
        info[11] = 0x20;
        info[15] = 0x03;

        FluxCapture.ParseInfo(info).Should().Equal(new RevolutionInfo(0x10, 2), new RevolutionInfo(0x20, 3));
    }

    [Test]
    public void Flux_entries_are_big_endian_and_zero_adds_65536()
    {
        FluxCapture capture = new();

        // 0x0100, then an overflow and 0x0010: 65552 ticks; then 0x0080
        byte[] ram = [0x01, 0x00, 0x00, 0x00, 0x00, 0x10, 0x00, 0x80];

        capture.Append(ram, [new RevolutionInfo(70000, 4)]).Should().BeTrue();

        capture.Intervals.Should().Equal(0x100u, 0x10010u, 0x80u);
        capture.Indexes.Should().Equal(0ul, 70000ul);
        capture.Revolutions.Should().Be(1);
    }

    [Test]
    public void Revolutions_of_a_read_are_one_stream()
    {
        FluxCapture capture = new();

        byte[] ram = [0x00, 0x64, 0x00, 0x64, 0x00, 0x64];

        capture.Append(ram, [new RevolutionInfo(150, 1), new RevolutionInfo(160, 2)]).Should().BeTrue();

        capture.Intervals.Should().Equal(100u, 100u, 100u);
        capture.Indexes.Should().Equal(0ul, 150ul, 310ul);
    }

    [Test]
    public void A_second_read_goes_on_from_the_index_the_first_ended_at()
    {
        FluxCapture capture = new();

        // The first ends 30 ticks after its last transition; the second's first transition comes 40 after its index
        capture.Append([0x00, 0x64], [new RevolutionInfo(130, 1)]).Should().BeTrue();
        capture.Append([0x00, 0x28, 0x00, 0x64], [new RevolutionInfo(140, 2)]).Should().BeTrue();

        capture.Intervals.Should().Equal(100u, 70u, 100u);
        capture.Indexes.Should().Equal(0ul, 130ul, 270ul);
    }

    [Test]
    public void Eight_bit_cells_are_bytes_and_zero_adds_256()
    {
        FluxCapture capture = new();

        // 40, then an overflow and 16: 272 ticks; then 80
        capture.Append([0x28, 0x00, 0x10, 0x50], [new RevolutionInfo(500, 4)], 1).Should().BeTrue();

        capture.Intervals.Should().Equal(40u, 272u, 80u);
        capture.Indexes.Should().Equal(0ul, 500ul);
    }

    [Test]
    public void A_revolution_crossing_the_faulty_cell_is_read_in_8_bit_cells()
    {
        // 1 µs apart: a revolution of 200000 cells, 400000 bytes in 16-bit cells
        FakeSuperCardPro fake = new()
        {
            Cell   = 40,
            Fits   = 1,
            Faulty = true
        };

        using Connection connection = new(fake);

        connection.ReadFlux(0, 3, out List<uint> flux, out List<ulong> pulses, out Ack status).Should()
                  .Be(ErrorNumber.NoError);

        status.Should().Be(Ack.Okay);
        pulses.Should().HaveCount(3);
        flux.Should().HaveCount((int)(2 * FakeSuperCardPro.REVOLUTION / 40));
        flux.Should().OnlyContain(static f => f == 40);

        // 2 too long, 1 in 16-bit cells crossing the faulty cell, then two in 8-bit cells
        fake.Received.Where(static p => p[0] == (byte)Command.ReadFlux)
            .Select(static p => ((int)p[2], (int)p[3]))
            .Should()
            .Equal((2, 1), (1, 1), (1, 3), (1, 3));
    }

    [Test]
    public void Memory_shorter_than_the_revolutions_is_refused()
    {
        new FluxCapture().Append([0x00, 0x64], [new RevolutionInfo(130, 2)]).Should().BeFalse();
    }

    [Test]
    public void Responses_become_greaseweazle_answers()
    {
        Connection.ToAck(Response.Ok).Should().Be(Ack.Okay);
        Connection.ToAck(Response.NoTrack0).Should().Be(Ack.NoTrack0);
        Connection.ToAck(Response.NoIndex).Should().Be(Ack.NoIndex);
        Connection.ToAck(Response.NoDisk).Should().Be(Ack.NoIndex);
        Connection.ToAck(Response.ReadTooLong).Should().Be(Ack.FluxOverflow);
        Connection.ToAck(Response.NoDriveSelected).Should().Be(Ack.NoUnit);
        Connection.ToAck(Response.Checksum).Should().Be(Ack.BadCommand);
    }

    [Test]
    public void Info_tells_hardware_and_firmware()
    {
        using Connection connection = new(new FakeSuperCardPro());

        connection.GetInfo(out byte hardware, out byte firmware).Should().Be(ErrorNumber.NoError);

        hardware.Should().Be(0x10);
        firmware.Should().Be(0x13);
    }

    [Test]
    public void Sample_clock_is_40_mhz()
    {
        using Connection connection = new(new FakeSuperCardPro());

        connection.GetSampleFrequency(out uint frequency).Should().Be(ErrorNumber.NoError);
        frequency.Should().Be(40000000u);
        connection.HasPackedEncoding().Should().BeFalse();
        connection.SetFluxEncoding((6, 40), out Ack ack).Should().Be(ErrorNumber.NoError);
        ack.Should().Be(Ack.BadCommand);
    }

    [Test]
    public void Pins_come_from_the_status_word()
    {
        FakeSuperCardPro fake = new()
        {
            Status = 0x0040
        };

        using Connection connection = new(fake);

        connection.GetPin(Pins.WRITE_PROTECT, out bool writable, out Ack ack);
        ack.Should().Be(Ack.Okay);
        writable.Should().BeFalse();

        connection.GetPin(Pins.TRACK0, out bool track0, out _);
        track0.Should().BeFalse();

        connection.GetPin(Pins.READY, out bool ready, out _);
        ready.Should().BeTrue();

        connection.GetPin(Pins.INDEX, out _, out ack);
        ack.Should().Be(Ack.BadPin);
    }

    [Test]
    public void Only_the_density_line_is_driven()
    {
        FakeSuperCardPro fake = new();

        using Connection connection = new(fake);

        connection.SetPin(Pins.DENSITY, true, out Ack ack);
        ack.Should().Be(Ack.Okay);
        fake.Received[^1].Should().Equal(0x8C, 0x01, 0x01, 0xD8);

        connection.SetPin(Pins.READY, true, out ack);
        ack.Should().Be(Ack.BadPin);
        fake.Received.Should().HaveCount(1);
    }

    [Test]
    public void Selecting_a_drive_deselects_the_other()
    {
        FakeSuperCardPro fake = new();

        using Connection connection = new(fake);

        connection.Select(1, out Ack ack);
        ack.Should().Be(Ack.Okay);
        fake.Commands.Should().Equal(Command.DeselectA, Command.SelectB);

        connection.Select(2, out ack);
        ack.Should().Be(Ack.BadUnit);
    }

    [Test]
    public void Seek_to_zero_recalibrates_and_others_step_to()
    {
        FakeSuperCardPro fake = new();

        using Connection connection = new(fake);

        connection.Select(0, out _);
        connection.Seek(0, out Ack ack);
        ack.Should().Be(Ack.Okay);
        connection.Seek(200, out ack);
        ack.Should().Be(Ack.Okay);

        fake.Received[^2].Should().Equal(0x88, 0x00, 0xD2);
        fake.Received[^1].Should().Equal(0x89, 0x01, 200, unchecked((byte)(0x4A + 0x89 + 0x01 + 200)));
    }

    [Test]
    public void No_drive_is_no_track_0()
    {
        using Connection connection = new(new FakeSuperCardPro());

        connection.Select(1, out _);
        connection.Seek(0, out Ack ack);
        ack.Should().Be(Ack.NoTrack0);
    }

    [Test]
    public void A_read_gives_one_index_more_than_revolutions()
    {
        FakeSuperCardPro fake = new();

        using Connection connection = new(fake);

        List<int> came = [];

        connection.ReadFlux(0, 4, out List<uint> flux, out List<ulong> pulses, out Ack status, came.Add)
                  .Should()
                  .Be(ErrorNumber.NoError);

        status.Should().Be(Ack.Okay);
        pulses.Should().Equal(0ul, 8000000ul, 16000000ul, 24000000ul);
        flux.Should().HaveCount((int)(3 * FakeSuperCardPro.REVOLUTION / FakeSuperCardPro.CELL));
        flux.Should().OnlyContain(static f => f == FakeSuperCardPro.CELL);
        came.Should().Equal(4);

        // The read waits for an index pulse, 3 revolutions, 16-bit cells
        fake.Received[0].Should().Equal(0xA0, 0x02, 0x03, 0x01, unchecked((byte)(0x4A + 0xA0 + 0x02 + 0x03 + 0x01)));
    }

    [Test]
    public void More_revolutions_than_a_read_holds_take_several_reads()
    {
        FakeSuperCardPro fake = new()
        {
            Fits = 2
        };

        using Connection connection = new(fake);

        connection.ReadFlux(0, 6, out List<uint> flux, out List<ulong> pulses, out Ack status).Should()
                  .Be(ErrorNumber.NoError);

        status.Should().Be(Ack.Okay);
        pulses.Should().HaveCount(6);
        pulses[^1].Should().Be(5ul * FakeSuperCardPro.REVOLUTION);
        flux.Should().HaveCount((int)(5 * FakeSuperCardPro.REVOLUTION / FakeSuperCardPro.CELL));

        // 5 too long, 4 too long, 3 too long, then 2, 2 and 1
        fake.Received.Where(static p => p[0] == (byte)Command.ReadFlux)
            .Select(static p => (int)p[2])
            .Should()
            .Equal(5, 4, 3, 2, 2, 1);
    }

    [Test]
    public void A_drive_the_board_turned_off_is_turned_on_again()
    {
        FakeSuperCardPro fake = new()
        {
            AutoOff = true
        };

        using Connection connection = new(fake);

        connection.Select(0, out _);
        connection.Motor(0, true, out _);
        connection.Head(1, out _);
        connection.SetPin(Pins.DENSITY, true, out _);

        connection.ReadFlux(0, 2, out _, out List<ulong> pulses, out Ack status).Should().Be(ErrorNumber.NoError);

        status.Should().Be(Ack.Okay);
        pulses.Should().HaveCount(2);

        // Selected, motor on, side 1 and high density again before the read is repeated
        fake.Received.SkipWhile(static p => p[0] != (byte)Command.ReadFlux)
            .Skip(1)
            .TakeWhile(static p => p[0] != (byte)Command.ReadFlux)
            .Select(static p => p.AsSpan(0, p.Length - 1).ToArray())
            .Should()
            .BeEquivalentTo(new[]
                            {
                                new byte[] { 0x83, 0x00 }, new byte[] { 0x80, 0x00 }, new byte[] { 0x84, 0x00 },
                                new byte[] { 0x8D, 0x01, 0x01 }, new byte[] { 0x8C, 0x01, 0x01 }
                            },
                            static o => o.WithStrictOrdering());
    }

    [Test]
    public void No_disk_is_no_index()
    {
        using Connection connection = new(new FakeSuperCardPro
        {
            Disk = false
        });

        connection.ReadFlux(0, 3, out List<uint> flux, out _, out Ack status).Should().Be(ErrorNumber.NoError);

        status.Should().Be(Ack.NoIndex);
        flux.Should().BeEmpty();
    }

    [Test]
    public void A_read_that_never_fits_overflows()
    {
        using Connection connection = new(new FakeSuperCardPro
        {
            Fits = 0
        });

        connection.ReadFlux(0, 2, out _, out _, out Ack status).Should().Be(ErrorNumber.NoError);

        status.Should().Be(Ack.FluxOverflow);
    }

    [Test]
    public void Probing_drives_never_writes()
    {
        FakeSuperCardPro fake = new();

        using Connection connection = new(fake);

        Aaru.Core.Devices.KryoFlux.DriveProbe[] drives =
            Aaru.Core.Devices.KryoFlux.Drives.Probe(connection, Protocol.SAMPLE_FREQUENCY);

        drives.Should().HaveCount(2);
        drives[0].Answers.Should().BeTrue();
        drives[0].WriteProtected.Should().BeFalse();
        drives[0].Rpm.Should().BeApproximately(300, 0.01);
        drives[1].Answers.Should().BeFalse();

        // Neither write flux (0xA2) nor load memory (0xAA)
        fake.Received.Should().NotContain(static p => p[0] == 0xA2 || p[0] == 0xAA);
    }

    [Test]
    public void A_revolution_longer_than_the_index_wait_is_told_from_no_disk()
    {
        using Connection slow = new(new FakeSuperCardPro
        {
            SlowRevolution = true
        });

        Aaru.Core.Devices.KryoFlux.DriveProbe[] drives =
            Aaru.Core.Devices.KryoFlux.Drives.Probe(slow, Protocol.SAMPLE_FREQUENCY);

        drives[0].Rpm.Should().BeNull();
        drives[0].RevolutionTooLong.Should().BeTrue();

        using Connection empty = new(new FakeSuperCardPro
        {
            Disk = false
        });

        drives = Aaru.Core.Devices.KryoFlux.Drives.Probe(empty, Protocol.SAMPLE_FREQUENCY);

        drives[0].Rpm.Should().BeNull();
        drives[0].RevolutionTooLong.Should().BeFalse();
    }
}