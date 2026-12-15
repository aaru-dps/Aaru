// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : GotekDirectAccessTests.cs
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
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Aaru.CommonTypes.Enums;
using Aaru.Devices.Serial;
using Aaru.Devices.SuperCardPro;
using FluentAssertions;
using NUnit.Framework;
using Command = Aaru.Devices.SuperCardPro.Command;
using Connection = Aaru.Devices.SuperCardPro.Connection;

namespace Aaru.Tests.Unit.Devices;

/// <summary>Builds FlashFloppy's direct access track as MFM cells, as FlashFloppy serves it on cylinder 255</summary>
static class DirectAccessTrackBuilder
{
    /// <summary>Ticks of a 2 µs cell at 40 MHz</summary>
    public const int CELL = 80;

    /// <summary>Cells of a 300 rpm revolution at 2 µs</summary>
    public const int REVOLUTION_CELLS = 100000;

    /// <summary>The track: gap, sector 0 (512 bytes, the status), then data sectors 1 to 8</summary>
    public static byte[] Cells(byte[] status)
    {
        List<byte> cells = [];

        Mfm(cells, Enumerable.Repeat((byte)0x4E, 80).ToArray());

        for(byte sector = 0; sector < 9; sector++)
        {
            byte[] data = sector == 0 ? status : Enumerable.Repeat((byte)(0xE5 ^ sector), 512).ToArray();

            Mfm(cells, new byte[12]);
            Sync(cells);
            byte[] id = [0xFE, 255, 0, sector, 2];
            Mfm(cells, id);
            Mfm(cells, Crc(id));
            Mfm(cells, Enumerable.Repeat((byte)0x4E, 22).ToArray());
            Mfm(cells, new byte[12]);
            Sync(cells);
            byte[] field = [0xFB, ..data];
            Mfm(cells, field);
            Mfm(cells, Crc(field));
            Mfm(cells, Enumerable.Repeat((byte)0x4E, 54).ToArray());
        }

        while(cells.Count < REVOLUTION_CELLS) Mfm(cells, [0x4E]);

        return cells.Take(REVOLUTION_CELLS).ToArray();
    }

    /// <summary>A status sector</summary>
    public static byte[] Status(ushort current, byte last = 0, string signature = "HxCFEDA\0")
    {
        byte[] status = new byte[512];
        Encoding.ASCII.GetBytes(signature).CopyTo(status, 0);
        "v3.42"u8.CopyTo(status.AsSpan(8));
        BinaryPrimitives.WriteUInt32LittleEndian(status.AsSpan(20), 1234);
        status[24] = 1;
        status[27] = last;
        status[33] = 8;
        BinaryPrimitives.WriteUInt16LittleEndian(status.AsSpan(34), current);

        return status;
    }

    /// <summary>Flux of cells, the first interval from the index</summary>
    public static List<uint> Flux(byte[] cells)
    {
        List<uint> flux = [];
        int        run  = 0;

        foreach(byte cell in cells)
        {
            run++;

            if(cell == 0) continue;

            flux.Add((uint)(run * CELL));
            run = 0;
        }

        return flux;
    }

    static byte[] Crc(byte[] field)
    {
        ushort crc = 0xFFFF;

        foreach(byte b in (byte[])[0xA1, 0xA1, 0xA1, ..field])
        {
            crc ^= (ushort)(b << 8);

            for(int i = 0; i < 8; i++) crc = (crc & 0x8000) != 0 ? (ushort)(crc << 1 ^ 0x1021) : (ushort)(crc << 1);
        }

        return [(byte)(crc >> 8), (byte)crc];
    }

    static void Sync(List<byte> cells)
    {
        for(int i = 0; i < 3; i++)
            for(int bit = 15; bit >= 0; bit--)
                cells.Add((byte)(0x4489 >> bit & 1));
    }

    static void Mfm(List<byte> cells, byte[] data)
    {
        byte previous = cells.Count > 0 ? cells[^1] : (byte)0;

        foreach(byte b in data)
        {
            for(int k = 7; k >= 0; k--)
            {
                byte bit = (byte)(b >> k & 1);
                cells.Add(previous == 0 && bit == 0 ? (byte)1 : (byte)0);
                cells.Add(bit);
                previous = bit;
            }
        }
    }
}

/// <summary>
///     A SuperCard Pro with a FlashFloppy Gotek on drive 0: cylinder 255 holds the direct access track when
///     <see cref="DirectAccess" /> is set, a blank track otherwise. A write takes the command written and selects the
///     slot it asks for, as FlashFloppy does.
/// </summary>
sealed class FakeGotekSuperCardPro : ISerialPort
{
    readonly Queue<byte> _answer = new();

    int    _cylinder;
    int    _loading;
    byte[] _ram = [];
    byte[] _read = [];
    int    _readCells;

    /// <summary>Whether the Gotek is in direct access mode</summary>
    public bool DirectAccess { get; init; } = true;

    /// <summary>Whether the board refuses to step to 255 at once</summary>
    public bool RefusesStepTo255 { get; init; }

    /// <summary>Slot FlashFloppy has selected</summary>
    public ushort Slot { get; private set; } = 3;

    /// <summary>Bytes loaded into the board's memory for the last write</summary>
    public byte[] Loaded { get; private set; } = [];

    /// <summary>Cylinder the last write was to, -1 if none</summary>
    public int WrittenCylinder { get; private set; } = -1;

    /// <summary>Flags of the last write</summary>
    public byte WriteFlags { get; private set; }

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

        // The bytes after a memory load packet
        if(_loading > 0)
        {
            Loaded   = packet;
            _loading = 0;
            Answer(Command.LoadRamUsb, Response.Ok);

            return ErrorNumber.NoError;
        }

        Received.Add(packet);

        Command command = (Command)packet[0];
        byte[]  payload = packet.AsSpan(2, packet[1]).ToArray();

        switch(command)
        {
            case Command.Seek0:
                _cylinder = 0;
                Answer(command, Response.Ok);

                break;
            case Command.StepTo when RefusesStepTo255 && payload[0] == 255:
                Answer(command, Response.CommandError);

                break;
            case Command.StepTo:
                _cylinder = payload[0];
                Answer(command, Response.Ok);

                break;
            case Command.StepIn:
                _cylinder++;
                Answer(command, Response.Ok);

                break;
            case Command.ReadFlux:
                Track();
                Answer(command, Response.Ok);

                break;
            case Command.GetFluxInfo:
                Answer(command, Response.Ok);

                for(int i = 0; i < 5; i++)
                {
                    uint time = i < 2
                                    ? (uint)(DirectAccessTrackBuilder.REVOLUTION_CELLS * DirectAccessTrackBuilder.CELL)
                                    : 0;

                    uint cells = i < 2 ? (uint)_readCells : 0;
                    BigEndian(time);
                    BigEndian(cells);
                }

                break;
            case Command.SendRamUsb:
                foreach(byte b in _read) _answer.Enqueue(b);

                Answer(command, Response.Ok);

                break;
            case Command.LoadRamUsb:
                _loading = BinaryPrimitives.ReadInt32BigEndian(payload.AsSpan(4));

                break;
            case Command.WriteFlux:
                WrittenCylinder = _cylinder;
                WriteFlags      = payload[4];
                TakeCommand(BinaryPrimitives.ReadUInt32BigEndian(payload));
                Answer(command, Response.Ok);

                break;
            default:
                Answer(command, Response.Ok);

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

    /// <summary>Two revolutions of the track under the head</summary>
    void Track()
    {
        byte[] cells = _cylinder == 255 && DirectAccess
                           ? DirectAccessTrackBuilder.Cells(DirectAccessTrackBuilder.Status(Slot))
                           : DirectAccessTrackBuilder.Cells(new byte[512]);

        // A blank track of a real drive would have no sectors at all; one with only filler is as good
        if(_cylinder != 255 || !DirectAccess) Array.Clear(cells, 0, cells.Length / 2);

        List<uint> flux = DirectAccessTrackBuilder.Flux(cells);
        List<byte> ram  = [];

        foreach(uint interval in flux)
        {
            ram.Add((byte)(interval >> 8));
            ram.Add((byte)interval);
        }

        _readCells = flux.Count;
        _read      = [..ram, ..ram];
    }

    /// <summary>FlashFloppy decodes the written sector 0 and does what it says</summary>
    void TakeCommand(uint entries)
    {
        List<uint> flux = [];

        for(int i = 0; i < entries; i++) flux.Add(BinaryPrimitives.ReadUInt16BigEndian(Loaded.AsSpan(i * 2)));

        ulong              length = flux.Aggregate(0ul, static (a, f) => a + f);
        DirectAccessTrack  track  = new(flux, length, DirectAccessTrackBuilder.CELL);

        if(!track.FindSectors().TryGetValue(0, out (int Cell, int Size) sector)) return;

        byte[] data = track.BytesAt(sector.Cell, sector.Size + 2);

        if(DirectAccessTrack.Crc(data) != 0 || data[8] != DirectAccessTrack.CMD_SELECT_IMAGE) return;

        Slot = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(9));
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

/// <summary>
///     FlashFloppy's direct access track, rebuilt with a command, and the only write a SuperCard Pro is sent
/// </summary>
[TestFixture]
public class GotekDirectAccessTests
{
    static DirectAccessTrack Track(byte[] cells) =>
        new(DirectAccessTrackBuilder.Flux(cells), (ulong)cells.Length * DirectAccessTrackBuilder.CELL,
            DirectAccessTrackBuilder.CELL);

    [Test]
    public void Cells_come_back_from_their_flux()
    {
        byte[] cells = DirectAccessTrackBuilder.Cells(DirectAccessTrackBuilder.Status(7));

        Track(cells).Cells.Should().Equal(cells);
    }

    [Test]
    public void Sectors_are_found_with_their_sizes()
    {
        Dictionary<byte, (int Cell, int Size)> sectors =
            Track(DirectAccessTrackBuilder.Cells(DirectAccessTrackBuilder.Status(7))).FindSectors();

        sectors.Keys.Should().BeEquivalentTo(Enumerable.Range(0, 9).Select(static s => (byte)s));
        sectors.Values.Should().OnlyContain(static s => s.Size == 512);
    }

    [Test]
    public void Status_sector_is_read()
    {
        DirectAccessTrack track = Track(DirectAccessTrackBuilder.Cells(DirectAccessTrackBuilder.Status(7)));

        track.ReadStatus(out _, out int size, out DirectAccessStatus status).Should().BeTrue();

        size.Should().Be(512);
        status.Firmware.Should().Be("v3.42");
        status.Lba.Should().Be(1234u);
        status.Commands.Should().Be(1);
        status.Sectors.Should().Be(8);
        status.CurrentIndex.Should().Be(7);
    }

    [Test]
    public void A_sector_0_that_is_not_hxc_is_no_status()
    {
        Track(DirectAccessTrackBuilder.Cells(DirectAccessTrackBuilder.Status(7, 0, "MSDOS5.0")))
           .ReadStatus(out _, out _, out _)
           .Should()
           .BeFalse();
    }

    [Test]
    public void A_status_sector_with_a_bad_crc_is_no_status()
    {
        byte[]            cells = DirectAccessTrackBuilder.Cells(DirectAccessTrackBuilder.Status(7));
        DirectAccessTrack track = Track(cells);
        track.ReadStatus(out int cell, out _, out _).Should().BeTrue();

        // A byte of the signature changed on the medium, its CRC not
        track.PutBytes(cell, "X"u8);

        track.ReadStatus(out _, out _, out _).Should().BeFalse();
    }

    [Test]
    public void A_track_without_sectors_is_no_status()
    {
        Track(new byte[DirectAccessTrackBuilder.REVOLUTION_CELLS]).ReadStatus(out _, out _, out _).Should().BeFalse();
    }

    [Test]
    public void Command_replaces_sector_0_and_keeps_the_rest()
    {
        byte[]            cells = DirectAccessTrackBuilder.Cells(DirectAccessTrackBuilder.Status(7));
        DirectAccessTrack track = Track(cells);
        track.ReadStatus(out int cell, out int size, out _).Should().BeTrue();

        int end = track.PutCommand(cell, size, DirectAccessTrack.CMD_SELECT_IMAGE, [0x2A, 0x01]);

        // Up to 4 gap bytes past the CRC, from the index
        end.Should().Be(cell + 16 * (size + 2 + 4));

        // The cells before the sector, and after what is written, are as read
        track.Cells.AsSpan(0, cell - 1).ToArray().Should().Equal(cells.AsSpan(0, cell - 1).ToArray());
        track.Cells.AsSpan(end).ToArray().Should().Equal(cells.AsSpan(end).ToArray());

        // The written flux, read back, holds the command with its CRC right
        List<uint>        flux    = track.Flux(end);
        DirectAccessTrack written = new(flux, (ulong)flux.Sum(static f => (long)f), DirectAccessTrackBuilder.CELL);

        (int Cell, int Size) sector = written.FindSectors()[0];
        byte[]               data   = written.BytesAt(sector.Cell, sector.Size + 2);

        DirectAccessTrack.Crc(data).Should().Be(0);
        data.AsSpan(0, 8).ToArray().Should().Equal(DirectAccessTrack.Signature);
        data[8].Should().Be(DirectAccessTrack.CMD_SELECT_IMAGE);
        BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(9)).Should().Be(298);
        data.AsSpan(11, size - 11).ToArray().Should().OnlyContain(static b => b == 0);
    }

    [Test]
    public void Flux_written_starts_at_the_index_and_ends_at_the_last_cell()
    {
        DirectAccessTrack track = Track([0, 0, 1, 0, 1, 0, 0, 0]);

        track.Flux(8).Should().Equal(240u, 160u, 240u);
        track.Flux(5).Should().Equal(240u, 160u);
    }

    [Test]
    public void Memory_entries_are_big_endian_with_overflows()
    {
        Connection.GotekDirectAccess.Encode([0x50, 0x10010, 0x10000], out uint count).Should()
                  .Equal(0x00, 0x50, 0x00, 0x00, 0x00, 0x10, 0xFF, 0xFF);

        count.Should().Be(4u);
    }

    [Test]
    public void Nothing_is_written_without_a_direct_access_track()
    {
        FakeGotekSuperCardPro fake = new()
        {
            DirectAccess = false
        };

        using Connection connection = new(fake);

        Connection.GotekDirectAccess gotek = new(connection, 0);
        gotek.Start().Should().Be(ErrorNumber.NoError);

        gotek.SelectSlot(42, out _, out _).Should().Be(ErrorNumber.InvalidArgument);

        fake.Received.Should()
            .NotContain(static p => p[0] == (byte)Command.WriteFlux || p[0] == (byte)Command.LoadRamUsb);

        fake.Slot.Should().Be(3);
    }

    [Test]
    public void Slot_is_selected_by_writing_cylinder_255_from_the_index()
    {
        FakeGotekSuperCardPro fake = new();

        using Connection connection = new(fake);

        Connection.GotekDirectAccess gotek = new(connection, 0);
        gotek.Start().Should().Be(ErrorNumber.NoError);

        gotek.SelectSlot(42, out DirectAccessStatus before, out DirectAccessStatus after).Should()
             .Be(ErrorNumber.NoError);

        before.CurrentIndex.Should().Be(3);
        after.CurrentIndex.Should().Be(42);
        fake.Slot.Should().Be(42);
        fake.WrittenCylinder.Should().Be(255);

        // From the index, without wiping the track first
        fake.WriteFlags.Should().Be((byte)FluxFlags.Index);
        fake.Received.Count(static p => p[0] == (byte)Command.WriteFlux).Should().Be(1);
    }

    [Test]
    public void Cylinder_255_is_reached_step_by_step_when_step_to_is_refused()
    {
        FakeGotekSuperCardPro fake = new()
        {
            RefusesStepTo255 = true
        };

        using Connection connection = new(fake);

        Connection.GotekDirectAccess gotek = new(connection, 0);
        gotek.Start();

        gotek.Status(out DirectAccessStatus status).Should().Be(ErrorNumber.NoError);
        status.CurrentIndex.Should().Be(3);
        fake.Received.Count(static p => p[0] == (byte)Command.StepIn).Should().Be(255);
    }
}