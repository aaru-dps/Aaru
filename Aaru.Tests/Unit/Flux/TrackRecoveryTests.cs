// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : TrackRecoveryTests.cs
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
using Aaru.CommonTypes.Structs;
using Aaru.Flux;
using Aaru.Flux.Decoders;
using Aaru.Flux.Recovery;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Flux;

/// <summary>The recovery engine says whether a track is recorded before decoding it</summary>
[TestFixture]
[Category("Unit")]
public class TrackRecoveryTests
{
    static readonly IRecoverableDecoder[] Decoders = [new IbmMfmDecoder(), new IbmFmDecoder()];

    /// <summary>Flux of cells, with jitter</summary>
    static Revolution Flux(Func<int, bool> cell, int count, double cellTime, int seed)
    {
        Random       random      = new(seed);
        List<double> transitions = [];

        for(int i = 0; i < count; i++)
        {
            if(!cell(i)) continue;

            double u1 = 1.0 - random.NextDouble();
            double u2 = random.NextDouble();

            transitions.Add((i + 0.5) * cellTime +
                            Math.Sqrt(-2 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2) * 0.03 * cellTime);
        }

        return new Revolution { Transitions = transitions.ToArray(), Duration = count * cellTime };
    }

    [Test]
    public void Recorded_track_is_decoded()
    {
        (byte[] bits, uint length, _) = IbmDecoderTests.Track(true, 100_000);

        bool Cell(int i) => (bits[i >> 3] & 0x80 >> (i & 7)) != 0;

        TrackRecoveryResult result =
            TrackRecovery.Recover([Flux(Cell, (int)length, 2000, 1), Flux(Cell, (int)length, 2000, 2)], Decoders,
                                  new RecoveryOptions());

        result.Signal.Content.Should().Be(TrackContent.Recorded);
        result.Decoder.Should().BeOfType<IbmMfmDecoder>();
        result.Fields.Should().NotBeEmpty();
    }

    /// <summary>Unformatted: no decoder, no bitstream, and not a failure</summary>
    [Test]
    public void Unformatted_track_holds_no_recorded_data()
    {
        Random random = new(5);
        double t      = 0;

        Revolution Noise()
        {
            List<double> transitions = [];

            for(t = 0; (t += 1000 + random.NextDouble() * 11_000) < 200_000_000;) transitions.Add(t);

            return new Revolution { Transitions = transitions.ToArray(), Duration = 200_000_000 };
        }

        TrackRecoveryResult result = TrackRecovery.Recover([Noise(), Noise()], Decoders, new RecoveryOptions(), 9);

        result.Signal.Content.Should().Be(TrackContent.NoRecordedData);
        result.Decoder.Should().BeNull();
        result.Bitstream.Should().BeNull();
        result.Fields.Should().BeEmpty();
        result.Failed.Should().BeEmpty();
    }

    /// <summary>Recorded in an encoding no decoder reads: recorded, and its bitstream kept</summary>
    [Test]
    public void Unknown_encoding_keeps_its_bitstream()
    {
        // Runs of 1 to 3 cells, as GCR writes, which neither IBM decoder reads
        Random     random = new(3);
        List<bool> cells  = [];

        while(cells.Count < 50_000)
        {
            int run = 1 + random.Next(3);

            for(int i = 1; i < run; i++) cells.Add(false);

            cells.Add(true);
        }

        TrackRecoveryResult result =
            TrackRecovery.Recover([Flux(i => cells[i], cells.Count, 4000, 1), Flux(i => cells[i], cells.Count, 4000, 2)],
                                  Decoders, new RecoveryOptions());

        result.Signal.Content.Should().Be(TrackContent.Recorded);
        result.Decoder.Should().BeNull();
        result.Fields.Should().BeEmpty();
        result.Bitstream.Should().NotBeNull();
        result.CellTime.Should().BeApproximately(4000, 80);

        // The cells are the ones written: runs of 1 to 3 cells, nothing else
        CountRuns(result.Bitstream).Should().OnlyContain(static r => r >= 1 && r <= 3);
    }

    /// <summary>Recorded, the same every revolution, but with no clock: the flux keeps it, no bitstream is made up</summary>
    [Test]
    public void Unclocked_recording_has_no_bitstream()
    {
        Random       random      = new(9);
        List<double> transitions = [];

        for(double t = 0; (t += 1000 + random.NextDouble() * 11_000) < 200_000_000;) transitions.Add(t);

        Revolution first  = new() { Transitions = transitions.ToArray(), Duration = 200_000_000 };
        Revolution second = new() { Transitions = transitions.Select(static t => t + 5).ToArray(), Duration = 200_000_000 };

        TrackRecoveryResult result = TrackRecovery.Recover([first, second], Decoders, new RecoveryOptions(), 9);

        result.Signal.Content.Should().Be(TrackContent.Recorded);
        result.Signal.Clocked.Should().BeFalse();
        result.Decoder.Should().BeNull();
        result.Bitstream.Should().BeNull();
    }

    /// <summary>
    ///     An MFM track as read on three revolutions, the fewest that tell a weak field, where 40 bytes in sector 3's data read differently each time, as weak
    ///     bits do, or, if <paramref name="damagedOnly" />, on one revolution only
    /// </summary>
    static (Revolution[] revolutions, string key) WeakTrack(bool damagedOnly)
    {
        (byte[] bits, uint length, _) = IbmDecoderTests.Track(true, 100_000);

        RecoverableField field = new IbmMfmDecoder().Fields(bits, length).First(static f => f.Key.Contains("/3/"));

        Revolution[] revolutions = new Revolution[3];

        for(int r = 0; r < revolutions.Length; r++)
        {
            byte[] cells = (byte[])bits.Clone();

            if(!damagedOnly || r == 1) WriteMfm(cells, field.DataCell + 100 * 16, RandomBytes(40, 100 + r));

            bool Cell(int i) => (cells[i >> 3] & 0x80 >> (i & 7)) != 0;

            revolutions[r] = Flux(Cell, (int)length, 2000, r);
        }

        return (revolutions, field.Key);
    }

    static byte[] RandomBytes(int count, int seed)
    {
        byte[] bytes = new byte[count];
        new Random(seed).NextBytes(bytes);

        return bytes;
    }

    /// <summary>Writes bytes in MFM from a cell, with the clock of the cell after them fixed</summary>
    static void WriteMfm(byte[] cells, long at, byte[] data)
    {
        bool Get(long i) => (cells[i >> 3] & 0x80 >> (int)(i & 7)) != 0;

        void Set(long i, bool v)
        {
            if(v)
                cells[i >> 3] |= (byte)(0x80 >> (int)(i & 7));
            else
                cells[i >> 3] &= (byte)~(0x80 >> (int)(i & 7));
        }

        bool previous = Get(at - 1);
        long cell     = at;

        foreach(byte b in data)
        {
            for(int bit = 7; bit >= 0; bit--)
            {
                bool d = (b >> bit & 1) != 0;
                Set(cell++, !previous && !d);
                Set(cell++, d);
                previous = d;
            }
        }

        Set(cell, !previous && !Get(cell + 1));
    }

    [Test]
    public void Weak_region_is_kept_not_recovered()
    {
        (Revolution[] revolutions, string key) = WeakTrack(false);

        TrackRecoveryResult result = TrackRecovery.Recover(revolutions, Decoders, new RecoveryOptions());

        result.Weak.Keys.Should().Equal(key);
        result.Fields.Should().NotContainKey(key);
        result.Failed.Should().NotContain(key);

        WeakField weak = result.Weak[key];
        weak.FirstByte.Should().Be(100);
        weak.LastByte.Should().Be(139);
        weak.Reads.Should().HaveCount(3);
        weak.Bytes.Should().Equal(weak.Reads[weak.Revolution]);

        // In the middle of the track, nowhere near where it was written from
        weak.AtWriteSplice.Should().BeFalse();

        // The mask covers the region's cells, nothing else
        result.WeakMask.Should().NotBeNull();
        result.WeakMask.Sum(static b => System.Numerics.BitOperations.PopCount(b)).Should().Be(40 * 16);

        // Sector 6, written with a bad CRC, reads the same every time: failed, not weak, its data kept as read
        string sector6 = result.Failed.Should().ContainSingle(static k => k.Contains("/6/")).Subject;
        UnrecoveredField data = result.Unrecovered[sector6];
        data.Bytes.Take(512).Should().Equal(IbmDecoderTests.Data(6, 512));
        data.OnMedium.Should().Be(514);
        data.Reads.Should().HaveCount(3);
        result.Unrecovered.Should().NotContainKey(key);
    }

    [Test]
    public void One_bad_read_is_not_weak()
    {
        (Revolution[] revolutions, string key) = WeakTrack(true);

        TrackRecoveryResult result = TrackRecovery.Recover(revolutions, Decoders, new RecoveryOptions());

        result.Weak.Should().BeEmpty();
        result.WeakMask.Should().BeNull();
        result.Fields.Should().ContainKey(key);
    }

    /// <summary>IBM MFM fields, as if their check were an 8-bit checksum</summary>
    sealed class EightBitDecoder : IRecoverableDecoder
    {
        readonly IbmMfmDecoder _mfm = new();

        public FloppyEncoding[] Encodings => _mfm.Encodings;

        public CheckStrength Strength => CheckStrength.Bits8;

        public CellCode Code => _mfm.Code;

        public ErrorNumber Decode(BitstreamInfo info, byte[] bits, uint[] indexOffsets, byte[] weakMask,
                                  out FloppyTrackInfo track, out FloppySectorInfo[] sectors, out byte[] data) =>
            _mfm.Decode(info, bits, indexOffsets, weakMask, out track, out sectors, out data);

        public RecoverableField[] Fields(byte[] bits, uint length, long available = 0) =>
            _mfm.Fields(bits, length, available);

        public byte[] ReadField(byte[] bits, uint length, RecoverableField field, long available = 0) =>
            _mfm.ReadField(bits, length, field, available);

        public bool Verify(RecoverableField field, byte[] bytes) => _mfm.Verify(field, bytes);
    }

    /// <summary>
    ///     A field read as it is, its check passing, is right but for the chance the check lets a wrong one pass: none
    ///     when another revolution reads it the same. An 8-bit check lets one in 256 pass: read on a single revolution,
    ///     where nothing contradicts them, its fields are taken with that chance of being wrong, and with none once
    ///     another revolution confirms them.
    /// </summary>
    [Test]
    public void Fields_read_as_they_are_are_confirmed_by_other_revolutions()
    {
        (byte[] bits, uint length, _) = IbmDecoderTests.Track(true, 100_000);

        bool Cell(int i) => (bits[i >> 3] & 0x80 >> (i & 7)) != 0;

        Revolution once  = Flux(Cell, (int)length, 2000, 1);
        Revolution twice = Flux(Cell, (int)length, 2000, 2);

        TrackRecoveryResult crc = TrackRecovery.Recover([once, twice], Decoders, new RecoveryOptions());

        crc.Fields.Should().NotBeEmpty();
        crc.Fields.Values.Should().OnlyContain(static f => f.Method == RecoveryMethod.Direct && f.Risk == 0);

        IRecoverableDecoder[] eightBit = [new EightBitDecoder()];

        TrackRecoveryResult single = TrackRecovery.Recover([once], eightBit, new RecoveryOptions());

        single.Fields.Keys.Should().BeEquivalentTo(crc.Fields.Keys);
        single.Fields.Values.Should().OnlyContain(static f => f.Risk > 0 && f.Risk < 0.01);

        TrackRecoveryResult confirmed = TrackRecovery.Recover([once, twice], eightBit, new RecoveryOptions());

        confirmed.Fields.Keys.Should().BeEquivalentTo(crc.Fields.Keys);
        confirmed.Fields.Values.Should().OnlyContain(static f => f.Risk == 0);
    }

    /// <summary>
    ///     The mass a splice's share is taken in counts every single change and every pair of them, tested or not: three
    ///     alternatives of the same cost are three candidates of one change and three of two
    /// </summary>
    [Test]
    public void Splice_mass_counts_every_alternative_and_pair()
    {
        CrcRepair.AllMass([0, 0, 0], 0).Should().BeApproximately(6, 1e-9);

        // A pair costs what its two changes do
        CrcRepair.AllMass([1, 2], 1).Should().BeApproximately(1 + Math.Exp(-1) + Math.Exp(-3) / Math.Exp(-1), 1e-9);
    }

    /// <summary>
    ///     A sector no read gets right, each read wrong in a different byte: the byte-wise majority of the reads is right,
    ///     but voting, which a wrong field can pass, is kept only when asked for
    /// </summary>
    [Test]
    public void Voting_is_off_unless_asked_for()
    {
        (byte[] bits, uint length, _) = IbmDecoderTests.Track(true, 100_000);

        RecoverableField field = new IbmMfmDecoder().Fields(bits, length).First(static f => f.Key.Contains("/3/"));

        Revolution[] revolutions = new Revolution[3];

        for(int r = 0; r < revolutions.Length; r++)
        {
            byte[] cells = (byte[])bits.Clone();
            int    at    = 50 + r * 100;

            WriteMfm(cells, field.DataCell + at * 16, [(byte)(IbmDecoderTests.Data(3, 512)[at] ^ 0x5A)]);

            bool Cell(int i) => (cells[i >> 3] & 0x80 >> (i & 7)) != 0;

            revolutions[r] = Flux(Cell, (int)length, 2000, r);
        }

        TrackRecoveryResult plain = TrackRecovery.Recover(revolutions, Decoders, new RecoveryOptions());

        plain.Fields.Should().NotContainKey(field.Key);
        plain.Failed.Should().Contain(field.Key);

        TrackRecoveryResult voted =
            TrackRecovery.Recover(revolutions, Decoders, new RecoveryOptions { Voting = true });

        voted.Fields[field.Key].Method.Should().Be(RecoveryMethod.Voted);
        voted.Fields[field.Key].Bytes.Take(512).Should().Equal(IbmDecoderTests.Data(3, 512));
    }

    /// <summary>
    ///     The index of a real track falls anywhere inside a cell, and a phase-locked loop takes some transitions to lock
    ///     on after it: the first cells of a revolution are not reliable. A field written across the index, read joining
    ///     the revolution's end to its own start, takes its bytes after the index from those cells. Read from the flux
    ///     that follows the index, as the capture goes on, through which the loop stays locked, they are right.
    /// </summary>
    [Test]
    public void Field_across_the_index_is_read_from_the_flux_after_it()
    {
        (byte[] bits, uint length, int[] ids) = IbmDecoderTests.Track(true, 100_000);

        const double cellTime = 2000;
        double       splice   = ids[0] - 200;
        double       turn     = (length + 0.4) * cellTime;

        // The transitions of the circle, from an index 0.37 of a cell into the first cell, with jitter
        Random random = new(11);

        List<double> Circle()
        {
            List<double> circle = [];

            for(int i = 0; i < length; i++)
            {
                if((bits[i >> 3] & 0x80 >> (i & 7)) == 0) continue;

                double u1 = 1.0 - random.NextDouble();
                double u2 = random.NextDouble();

                circle.Add((i + 0.87 + (i >= splice ? 0.4 : 0)) * cellTime +
                           Math.Sqrt(-2 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2) * 0.03 * cellTime);
            }

            return circle;
        }

        Revolution Turn(bool overrun)
        {
            List<double> circle = Circle();

            return new Revolution
            {
                Transitions = circle.Where(t => t < turn).ToArray(),
                Duration    = turn,
                Overrun     = overrun ? Circle().Select(t => t + turn).ToArray() : []
            };
        }

        RecoveryOptions options = new() { SequenceDetection = false, NoReconstruction = true };

        TrackRecoveryResult read = TrackRecovery.Recover([Turn(true), Turn(true), Turn(true)], Decoders, options);

        read.Fields.Keys.Should().ContainSingle(static k => k.Contains("/9/"));

        // The bitstream is the revolution, index to index; the cells read past it are only there to be read from
        read.Bitstream.Length.Should().BeInRange(length - 1, length + 1);
        read.Bitstream.Available.Should().BeGreaterThan(read.Bitstream.Length);
    }

    /// <summary>
    ///     A revolution's bitstream starts at the index, where a phase-locked loop started there has not locked yet. Started
    ///     in the flux before the index, as the capture holds it, the loop is locked by then, and the bitstream's first
    ///     cells are the ones written.
    /// </summary>
    [Test]
    public void Bitstream_starts_locked_from_the_flux_before_the_index()
    {
        (byte[] bits, uint length, _) = IbmDecoderTests.Track(true, 100_000);

        const double cellTime = 2000;
        double       turn     = length * cellTime;
        Random       random   = new(13);

        // Three turns of the circle, from an index 0.37 of a cell into the first cell, with jitter
        List<double> flux = [];

        for(int k = 0; k < 3; k++)
        {
            for(int i = 0; i < length; i++)
            {
                if((bits[i >> 3] & 0x80 >> (i & 7)) == 0) continue;

                double u1 = 1.0 - random.NextDouble();
                double u2 = random.NextDouble();

                flux.Add(k * turn + (i + 0.87) * cellTime +
                         Math.Sqrt(-2 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2) * 0.03 * cellTime);
            }
        }

        // The middle turn, with what comes before and after it
        Revolution middle = new()
        {
            Transitions = flux.Where(t => t >= turn && t < 2 * turn).Select(t => t - turn).ToArray(),
            Duration    = turn,
            LeadIn      = flux.Where(t => t >= turn - turn / 16 && t < turn).Select(t => t - turn).ToArray(),
            Overrun     = flux.Where(t => t >= 2 * turn).Select(t => t - turn).ToArray()
        };

        CellStream stream = Pll.Recover(middle, cellTime);

        stream.Length.Should().BeInRange(length - 1, length + 1);

        int wrong = 0;

        for(int i = 0; i < 20_000; i++)
            if(stream[i] != ((bits[i >> 3] & 0x80 >> (i & 7)) != 0))
                wrong++;

        wrong.Should().Be(0);
    }

    /// <summary>
    ///     A track whose sector 3 is there twice, with different data, as a copy protection writes it, or the same data;
    ///     and the cells where the first twin's address field and the second twin's data start
    /// </summary>
    static (byte[] bits, uint length, int firstTwinId, int secondTwinData) TwinTrack(bool sameData = false)
    {
        IbmDecoderTests.TrackWriter writer = new(true);
        int                         first  = 0;
        int                         second = 0;
        int[]                       order  = [1, 2, 3, 4, 5, 3, 6, 7, 8];

        for(int i = 0; i < order.Length; i++)
        {
            int s = order[i];

            writer.Byte(0x4E, 40);
            writer.Byte(0x00, 12);

            if(i == 2) first = writer.Position;

            byte[] id = [2, 1, (byte)s, 2];
            writer.Mark(0xFE);
            writer.Bytes(id);
            ushort idCrc = writer.Crc(0xFE, id);
            writer.Bytes([(byte)(idCrc >> 8), (byte)idCrc]);

            writer.Byte(0x4E, 22);
            writer.Byte(0x00, 12);

            // The second sector 3 holds other data
            byte[] data = IbmDecoderTests.Data(i == 5 && !sameData ? 13 : s, 512);
            writer.Mark(0xFB);

            if(i == 5) second = writer.Position;
            writer.Bytes(data);
            ushort crc = writer.Crc(0xFB, data);
            writer.Bytes([(byte)(crc >> 8), (byte)crc]);
        }

        (byte[] bits, uint length) = writer.Finish(100_000);

        return (bits, length, first, second);
    }

    /// <summary>
    ///     Twins are keyed by their place on the track: on a revolution where the first twin's address is not read, the
    ///     second is still the second, and their reads are never mixed. Here the second twin reads right only on that
    ///     revolution: numbered by the order of the addresses read, it would be taken for the first.
    /// </summary>
    [Test]
    public void Twins_are_kept_apart_by_their_place()
    {
        (byte[] bits, uint length, int firstTwinId, int secondTwinData) = TwinTrack();

        Revolution[] revolutions = new Revolution[3];

        for(int r = 0; r < revolutions.Length; r++)
        {
            byte[] cells = (byte[])bits.Clone();

            // On the second revolution the first twin's address field reads wrong; on the others, the second twin's data,
            // written over with other bytes no decoder can tell from right ones
            if(r == 1)
                WriteMfm(cells, firstTwinId + 4 * 16, [2, 1, 3, 3]);
            else
                WriteMfm(cells, secondTwinData + 100 * 16, RandomBytes(16, 7));

            bool Cell(int i) => (cells[i >> 3] & 0x80 >> (i & 7)) != 0;

            revolutions[r] = Flux(Cell, (int)length, 2000, r);
        }

        TrackRecoveryResult result =
            TrackRecovery.Recover(revolutions, Decoders, new RecoveryOptions { NoReconstruction = true });

        result.Twins.Should().Equal("2/1/3/2");
        result.Weak.Should().BeEmpty();
        result.Fields["2/1/3/2#0"].Bytes.Take(512).Should().Equal(IbmDecoderTests.Data(3, 512));
        result.Fields["2/1/3/2#1"].Bytes.Take(512).Should().Equal(IbmDecoderTests.Data(13, 512));
        result.Fields.Should().HaveCount(9);
    }

    /// <summary>
    ///     An address there twice with the same data is one sector, wherever the copies are (user, 2026-12-13): the
    ///     first from the index is kept
    /// </summary>
    [Test]
    public void Copies_with_the_same_data_are_not_twins()
    {
        (byte[] bits, uint length, int firstTwinId, _) = TwinTrack(true);

        bool Cell(int i) => (bits[i >> 3] & 0x80 >> (i & 7)) != 0;

        Revolution[] revolutions = [Flux(Cell, (int)length, 2000, 0), Flux(Cell, (int)length, 2000, 1)];

        TrackRecoveryResult result = TrackRecovery.Recover(revolutions, Decoders, new RecoveryOptions());

        result.Twins.Should().BeEmpty();
        result.Fields.Should().HaveCount(8);
        result.Fields.Keys.Should().Contain("2/1/3/2#0").And.NotContain("2/1/3/2#1");
        result.Fields["2/1/3/2#0"].Field.Key.Should().Be("2/1/3/2#0");
        result.Fields["2/1/3/2#0"].Field.IdCell.Should().BeCloseTo(firstTwinId, 64);
        result.Fields["2/1/3/2#0"].Bytes.Take(512).Should().Equal(IbmDecoderTests.Data(3, 512));
    }

    /// <summary>
    ///     A stray address field at the end of a track, whose data would run past the index over the first sector, written
    ///     after it: the end of that data is not on the medium, and the field is written over, not failed
    /// </summary>
    [Test]
    public void Field_whose_data_runs_over_the_first_sector_is_overwritten()
    {
        IbmDecoderTests.TrackWriter writer = new(true);

        for(int s = 1; s <= 10; s++)
        {
            writer.Byte(0x4E, 40);
            writer.Byte(0x00, 12);

            // The tenth is the stray one, sector 247
            byte   number = s == 10 ? (byte)247 : (byte)s;
            byte[] id     = [2, 1, number, 2];
            writer.Mark(0xFE);
            writer.Bytes(id);
            ushort idCrc = writer.Crc(0xFE, id);
            writer.Bytes([(byte)(idCrc >> 8), (byte)idCrc]);

            writer.Byte(0x4E, 22);
            writer.Byte(0x00, 12);

            byte[] data = IbmDecoderTests.Data(number, 512);
            writer.Mark(0xFB);

            // The track ends 200 bytes into the stray sector's data: the rest would be over the first sector
            if(s == 10)
            {
                writer.Bytes(data[..200]);

                break;
            }

            writer.Bytes(data);
            ushort crc = writer.Crc(0xFB, data);
            writer.Bytes([(byte)(crc >> 8), (byte)crc]);
        }

        (byte[] bits, uint length) = writer.Finish(writer.Position);

        bool Cell(int i) => (bits[i >> 3] & 0x80 >> (i & 7)) != 0;

        TrackRecoveryResult result =
            TrackRecovery.Recover([Flux(Cell, (int)length, 2000, 1), Flux(Cell, (int)length, 2000, 2),
                                   Flux(Cell, (int)length, 2000, 3)],
                                  Decoders,
                                  new RecoveryOptions());

        result.Overwritten.Should().Equal("2/1/247/2#0");
        result.Failed.Should().BeEmpty();
        result.Weak.Should().BeEmpty();
        result.Fields.Should().HaveCount(9);
    }

    /// <summary>
    ///     A track formatted from index to index: where the write stopped, just before the index, its cells are on a
    ///     clock 0.45 of a cell off those it started with, on every turn
    /// </summary>
    [Test]
    public void Write_splice_is_found_at_the_index()
    {
        (byte[] bits, uint length, _) = IbmDecoderTests.Track(true, 100_000);

        const double cellTime = 2000;
        const int    splice   = 99_700;
        double       turn     = (length + 0.45) * cellTime;
        Random       random   = new(17);

        List<double> flux = [];

        for(int k = 0; k < 3; k++)
        {
            for(int i = 0; i < length; i++)
            {
                if((bits[i >> 3] & 0x80 >> (i & 7)) == 0) continue;

                double u1 = 1.0 - random.NextDouble();
                double u2 = random.NextDouble();

                flux.Add(k * turn + (i + 0.5 + (i >= splice ? 0.45 : 0)) * cellTime +
                         Math.Sqrt(-2 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2) * 0.03 * cellTime);
            }
        }

        Revolution Turn(int k) => new()
        {
            Transitions = flux.Where(t => t >= k * turn && t < (k + 1) * turn).Select(t => t - k * turn).ToArray(),
            Duration    = turn,
            LeadIn      = flux.Where(t => t >= k * turn - turn / 16 && t < k * turn).Select(t => t - k * turn).ToArray(),
            Overrun     = flux.Where(t => t >= (k + 1) * turn && t < (k + 2) * turn).Select(t => t - k * turn).ToArray()
        };

        TrackRecoveryResult result = TrackRecovery.Recover([Turn(0), Turn(1), Turn(2)], Decoders, new RecoveryOptions());

        result.WriteSplice.Should().NotBeNull();
        result.WriteSplice!.Value.Cell.Should().BeInRange(splice - 32, splice + 32);
        result.WriteSplice.Value.Step.Should().BeApproximately(0.45, 0.1);
    }

    /// <summary>A track with no splice at its index has none</summary>
    [Test]
    public void No_write_splice_where_the_clock_does_not_jump()
    {
        (byte[] bits, uint length, _) = IbmDecoderTests.Track(true, 100_000);

        bool Cell(int i) => (bits[i >> 3] & 0x80 >> (i & 7)) != 0;

        TrackRecoveryResult result =
            TrackRecovery.Recover([Flux(Cell, (int)length, 2000, 1), Flux(Cell, (int)length, 2000, 2),
                                   Flux(Cell, (int)length, 2000, 3)],
                                  Decoders,
                                  new RecoveryOptions());

        result.WriteSplice.Should().BeNull();
    }

    /// <summary>
    ///     A track holding one 8 KiB sector, longer than the track: its data runs past the index over its own start, its
    ///     check can never pass, and it is written over, not failed
    /// </summary>
    [Test]
    public void Sector_longer_than_the_track_is_overwritten()
    {
        IbmDecoderTests.TrackWriter writer = new(true);

        writer.Byte(0x4E, 40);
        writer.Byte(0x00, 12);

        byte[] id = [2, 1, 0xF7, 6];
        writer.Mark(0xFE);
        writer.Bytes(id);
        ushort idCrc = writer.Crc(0xFE, id);
        writer.Bytes([(byte)(idCrc >> 8), (byte)idCrc]);

        writer.Byte(0x4E, 22);
        writer.Byte(0x00, 12);
        writer.Mark(0xFB);

        // The track ends 6000 bytes into the 8192 of the data
        writer.Bytes(IbmDecoderTests.Data(0xF7, 6000));

        (byte[] bits, uint length) = writer.Finish(writer.Position);

        bool Cell(int i) => (bits[i >> 3] & 0x80 >> (i & 7)) != 0;

        TrackRecoveryResult result =
            TrackRecovery.Recover([Flux(Cell, (int)length, 2000, 1), Flux(Cell, (int)length, 2000, 2),
                                   Flux(Cell, (int)length, 2000, 3)],
                                  Decoders,
                                  new RecoveryOptions());

        result.Overwritten.Should().Equal("2/1/247/6#0");
        result.Failed.Should().BeEmpty();

        // Its data as read, with the part on the medium: the 6000 bytes up to the index
        UnrecoveredField data = result.Unrecovered["2/1/247/6#0"];
        data.Bytes.Should().HaveCount(8194);
        data.OnMedium.Should().BeInRange(5999, 6000);
        data.Bytes.Take(5999).Should().Equal(IbmDecoderTests.Data(0xF7, 6000).Take(5999));
        data.Revolution.Should().Be(result.Revolution);
        data.Tier.Should().Be(result.Tier);
    }

    /// <summary>Cells from each transition to the next in a bitstream</summary>
    static List<int> CountRuns(CellStream stream)
    {
        List<int> runs = [];
        int       last = -1;

        for(int i = 0; i < stream.Length; i++)
        {
            if(!stream[i]) continue;

            if(last >= 0) runs.Add(i - last);

            last = i;
        }

        return runs;
    }
}