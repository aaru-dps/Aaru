// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FluxBasicsTests.cs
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
using Aaru.Flux;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Flux;

/// <summary>Flux codec, revolutions, analysis and the baseline PLL, on synthetic flux</summary>
[TestFixture]
[Category("Unit")]
public class FluxBasicsTests
{
    /// <summary>Synthetic flux of the given cells: one transition per 1 cell, with jitter and a speed wobble</summary>
    /// <returns>Revolution, and the cells it was made from</returns>
    static Revolution Synthesize(bool[] cells, double cellTime, double jitter, double wobble, int seed)
    {
        Random       random      = new(seed);
        List<double> transitions = [];
        double       time        = 0;

        for(int i = 0; i < cells.Length; i++)
        {
            double speed = 1 + wobble * Math.Sin(2 * Math.PI * i / cells.Length);
            time += cellTime * speed;

            if(!cells[i]) continue;

            // Gaussian jitter of the transition, Box-Muller
            double u1    = 1.0 - random.NextDouble();
            double u2    = random.NextDouble();
            double noise = Math.Sqrt(-2 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2);

            // The transition sits in the middle of its cell
            transitions.Add(time - cellTime * speed / 2 + noise * jitter * cellTime);
        }

        return new Revolution
        {
            Transitions = transitions.ToArray(),
            Duration    = time
        };
    }

    /// <summary>MFM cells of random data: a clock cell is 1 only between two data cells that are 0</summary>
    static bool[] Mfm(int bits, int seed)
    {
        Random random = new(seed);
        bool[] cells  = new bool[bits * 2];
        bool   prev   = false;

        for(int i = 0; i < bits; i++)
        {
            bool d = random.Next(2) == 1;
            cells[2 * i]     = !prev && !d;
            cells[2 * i + 1] = d;
            prev             = d;
        }

        return cells;
    }

    static bool[] Fm(int bits, int seed)
    {
        Random random = new(seed);
        bool[] cells  = new bool[bits * 2];

        for(int i = 0; i < bits; i++)
        {
            cells[2 * i]     = true;
            cells[2 * i + 1] = random.Next(2) == 1;
        }

        return cells;
    }

    /// <summary>Apple 6-and-2 style GCR: bytes with the high bit set and no two zeros in a row</summary>
    static bool[] Gcr(int bytes, int seed)
    {
        byte[] valid = Enumerable.Range(0x96, 0x6A)
                                 .Select(static b => (byte)b)
                                 .Where(static b => !Convert.ToString(b, 2).Contains("000") &&
                                                    Convert.ToString(b, 2).Count(static c => c == '0') <= 3)
                                 .ToArray();

        Random     random = new(seed);
        List<bool> cells  = [];

        for(int i = 0; i < bytes; i++)
        {
            byte b = valid[random.Next(valid.Length)];

            for(int bit = 7; bit >= 0; bit--) cells.Add((b >> bit & 1) == 1);
        }

        return cells.ToArray();
    }

    [Test]
    public void Codec_round_trips_and_takes_multiples_of_255()
    {
        uint[] ticks = [0, 1, 254, 255, 256, 510, 511, 100_000];

        FluxCodec.Encode(ticks).Should().Equal(
        [
            0, 1, 254, 255, 0, 255, 1, 255, 255, 0, 255, 255, 1,
            ..Enumerable.Repeat((byte)255, 392), (byte)40
        ]);

        FluxCodec.Decode(FluxCodec.Encode(ticks)).Should().Equal(ticks);
    }

    [Test]
    public void Revolutions_are_split_at_index_pulses()
    {
        // 25 ns ticks: transitions every 4 µs (160 ticks), index every 200 µs (8000 ticks), from 100 µs in
        uint[] data  = Enumerable.Repeat(160u, 200).ToArray();
        uint[] index = [4000, 8000, 8000, 8000];

        List<Revolution> revolutions = FluxTrack.Revolutions(25_000, data, 25_000, index);

        // The capture covers 800 µs: index pulses at 100, 300, 500 and 700 µs give three whole revolutions
        revolutions.Should().HaveCount(3);
        revolutions.Should().OnlyContain(static r => Math.Abs(r.Duration - 200_000) < 1e-6);
        revolutions.Should().OnlyContain(static r => r.Transitions.Length == 50);
        revolutions[0].Transitions[0].Should().BeApproximately(4_000, 1e-6);
    }

    [Test]
    public void Missed_index_pulses_are_put_back()
    {
        // As above, but the pulse at 500 µs was missed: the 400 µs gap is two revolutions
        uint[] data  = Enumerable.Repeat(160u, 250).ToArray();
        uint[] index = [4000, 8000, 16000, 8000];

        List<Revolution> revolutions = FluxTrack.Revolutions(25_000, data, 25_000, index);

        revolutions.Should().HaveCount(4);
        revolutions.Should().OnlyContain(static r => Math.Abs(r.Duration - 200_000) < 1e-6);
        revolutions.Select(static r => r.IndexEstimated).Should().Equal(false, true, true, false);
    }

    [TestCase(0)]
    [TestCase(1)]
    public void A_capture_without_two_index_pulses_is_one_revolution(int pulses)
    {
        // 25 ns ticks: transitions every 4 µs for 1.2 revolutions of 200 µs, read without waiting for the index
        uint[] data  = Enumerable.Repeat(160u, 60).ToArray();
        uint[] index = pulses == 0 ? [] : [3000];

        List<Revolution> revolutions = FluxTrack.Revolutions(25_000, data, 25_000, index);

        revolutions.Should().ContainSingle();
        revolutions[0].IndexEstimated.Should().BeTrue();
        revolutions[0].Transitions.Should().HaveCount(60);
        revolutions[0].Duration.Should().BeApproximately(240_000, 1e-6);
    }

    [Test]
    public void A_glitch_pulse_does_not_split_revolutions()
    {
        // A spurious pulse 1 µs after the one at 300 µs: no gap is taken as a multiple of that one
        uint[] data  = Enumerable.Repeat(160u, 250).ToArray();
        uint[] index = [4000, 8000, 40, 7960, 8000];

        List<Revolution> revolutions = FluxTrack.Revolutions(25_000, data, 25_000, index);

        revolutions.Should().HaveCount(4);
        revolutions.Should().OnlyContain(static r => !r.IndexEstimated);
    }

    /// <summary>
    ///     Index pulses of a hard-sectored disk: sector holes every sector, the index hole half way between
    ///     two
    /// </summary>
    /// <param name="sectors">Sector holes of a revolution</param>
    /// <param name="turns">Revolutions</param>
    /// <param name="sector">Ticks between two sector holes</param>
    static uint[] HardSectorIndex(int sectors, int turns, uint sector)
    {
        List<uint> index = [sector / 4];

        for(int t = 0; t < turns; t++)
        {
            // Index hole to the first sector hole, half a sector; the sector holes; the last one to the index hole
            index.Add(sector / 2);

            for(int s = 1; s < sectors; s++) index.Add(sector);

            index.Add(sector / 2);
        }

        return index.ToArray();
    }

    [TestCase(10, 800_000u)]
    [TestCase(16, 500_000u)]
    [TestCase(32, 250_000u)]
    public void Hard_sectored_revolutions_are_told_from_the_holes(int sectors, uint sector)
    {
        uint[] index = HardSectorIndex(sectors, 3, sector);
        uint[] data  = Enumerable.Repeat(160u, (int)(sector / 160 * (sectors + 1) * 4)).ToArray();

        List<Revolution> revolutions = FluxTrack.Revolutions(25_000, data, 25_000, index);

        // The first index hole is the one between two short gaps; every revolution has its sector holes
        revolutions.Should().HaveCountGreaterThan(1);
        revolutions.Should().OnlyContain(r => r.SectorHoles.Length == sectors);
        revolutions.Should().OnlyContain(r => Math.Abs(r.Duration - sector * 25.0 * sectors) < 1e-3);
        revolutions[0].SectorHoles[0].Should().BeApproximately(sector * 25.0 / 2, 1e-3);
        revolutions[0].SectorHoles[1].Should().BeApproximately(sector * 25.0 * 1.5, 1e-3);
    }

    [TestCase(10, 800_000u)]
    [TestCase(32, 250_000u)]
    public void A_capture_of_one_index_hole_is_two_partial_revolutions(int sectors, uint sector)
    {
        // The end of one revolution, its index hole, and the start of the next: the capture has no whole revolution
        List<uint> index = [sector / 4, ..Enumerable.Repeat(sector, sectors - 4), sector / 2, sector / 2,
                            ..Enumerable.Repeat(sector, sectors / 2)];

        uint[] data = Enumerable.Repeat(160u, (int)(sector / 160 * (sectors * 2 + 3))).ToArray();

        List<Revolution> revolutions = FluxTrack.Revolutions(25_000, data, 25_000, index.ToArray());

        revolutions.Should().HaveCount(2);
        revolutions.Should().OnlyContain(r => r.IndexEstimated && r.SectorHoles.Length == sectors);
        revolutions.Should().OnlyContain(r => Math.Abs(r.Duration - sector * 25.0 * sectors) < sector * 25.0 * 0.01);
        revolutions[1].SectorHoles[0].Should().BeApproximately(sector * 25.0 / 2, sector * 25.0 * 0.05);
    }

    [Test]
    public void Soft_sectored_revolutions_have_no_sector_holes()
    {
        uint[] data  = Enumerable.Repeat(160u, 2000).ToArray();
        uint[] index = [4000, 8000, 8000, 8000, 8000, 8000, 8000];

        FluxTrack.Revolutions(25_000, data, 25_000, index).Should().OnlyContain(static r => r.SectorHoles.Length == 0);
    }

    [TestCase(2000, EncodingFamily.Mfm)]
    [TestCase(1000, EncodingFamily.Mfm)]
    [TestCase(500, EncodingFamily.Mfm)]
    [TestCase(4000, EncodingFamily.Fm)]
    [TestCase(4000, EncodingFamily.Gcr)]
    public void Analysis_finds_family_and_cell_time(double cellTime, EncodingFamily family)
    {
        bool[] cells = family switch
                       {
                           EncodingFamily.Fm  => Fm(25_000, 1),
                           EncodingFamily.Gcr => Gcr(6_000, 1),
                           _                  => Mfm(50_000, 1)
                       };

        Revolution revolution = Synthesize(cells, cellTime, 0.04, 0.005, 2);

        FluxStatistics statistics = FluxAnalysis.Analyze([revolution]);

        statistics.Family.Should().Be(family);
        statistics.CellTime.Should().BeApproximately(cellTime, cellTime * 0.03);
        statistics.BandFit.Should().BeGreaterThan(0.99);
    }

    [Test]
    public void Unformatted_track_has_no_family()
    {
        Random       random      = new(3);
        List<double> transitions = [];
        double       time        = 0;

        while(time < 200_000)
        {
            time += 500 + random.NextDouble() * 15_000;
            transitions.Add(time);
        }

        FluxAnalysis.Analyze([new Revolution { Transitions = transitions.ToArray(), Duration = 200_000 }])
                    .Family.Should()
                    .BeOneOf(EncodingFamily.None, EncodingFamily.Unknown);
    }

    [TestCase(0.03, 0.01)]
    [TestCase(0.08, 0.02)]
    public void Pll_recovers_every_cell(double jitter, double wobble)
    {
        bool[]     cells      = Mfm(50_000, 4);
        Revolution revolution = Synthesize(cells, 2000, jitter, wobble, 5);

        CellStream stream = Pll.Recover(revolution, 2000);

        stream.Length.Should().Be((uint)cells.Length);

        for(int i = 0; i < cells.Length; i++)
            if(stream[i] != cells[i])
                Assert.Fail($"cell {i} differs");
    }

    /// <summary>
    ///     The cells of a circle of 50,003 random cells, read for a turn and a half: measured one cell short, as the
    ///     index falling inside a cell makes it, the seamless length is the circle's
    /// </summary>
    [TestCase(-1)]
    [TestCase(0)]
    [TestCase(2)]
    public void Seamless_length_joins_the_end_to_the_start(int error)
    {
        const int circle = 50_003;
        Random    random = new(5);
        bool[]    track  = Enumerable.Range(0, circle).Select(_ => random.Next(2) == 1).ToArray();
        int       read   = circle * 3 / 2;
        byte[]    bits   = new byte[(read + 7) / 8];

        for(int i = 0; i < read; i++)
            if(track[i % circle]) bits[i / 8] |= (byte)(0x80 >> i % 8);

        CellStream stream = new()
        {
            Bits      = bits,
            Length    = (uint)(circle + error),
            Available = read
        };

        stream.SeamlessLength().Should().Be(circle);
    }

    [Test]
    public void Seamless_length_needs_cells_past_the_index()
    {
        CellStream stream = new()
        {
            Bits      = new byte[1000],
            Length    = 7000,
            Available = 7000
        };

        stream.SeamlessLength().Should().Be(7000);
    }
}