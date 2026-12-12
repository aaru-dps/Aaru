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