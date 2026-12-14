// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : DiscViewLiveTests.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Aaru unit testing.
//
// --[ Description ] ----------------------------------------------------------
//
//     Tests of the disc view that fills as tracks arrive.
//
// --[ License ] --------------------------------------------------------------
//
//     This program is free software: you can redistribute it and/or modify
//     it under the terms of the GNU General public License as
//     published by the Free Software Foundation, either version 3 of the
//     License, or (at your option) any later version.
//
//     This program is distributed in the hope that it will be useful,
//     but WITHOUT ANY WARRANTY; without even the implied warranty of
//     MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
//     GNU General public License for more details.
//
//     You should have received a copy of the GNU General public License
//     along with this program.  If not, see <http://www.gnu.org/licenses/>.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/

using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;
using Aaru.Core.Graphics;
using Aaru.Core.Image;
using Aaru.Flux;
using Aaru.Flux.Recovery;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Graphics;

/// <summary>A disc view that fills as tracks arrive</summary>
[TestFixture]
[Category("Unit")]
public class DiscViewLiveTests
{
    /// <summary>A revolution of MFM-like flux: transitions 4, 6 and 8 microseconds apart</summary>
    static Revolution Revolution()
    {
        List<double> times = [];
        double       time  = 0;
        int          i     = 0;

        while(time < 200e6 - 8000)
        {
            time += (4 + i % 3 * 2) * 1000;
            times.Add(time);
            i++;
        }

        return new Revolution
        {
            Transitions = times.ToArray(),
            Duration    = 200e6
        };
    }

    static DecodedTrack Decoded(uint head, ushort track, bool bad = false)
    {
        FloppySectorInfo[] sectors = new FloppySectorInfo[9];

        for(int i = 0; i < 9; i++)
        {
            sectors[i] = new FloppySectorInfo
            {
                IdSector      = (ushort)(i + 1),
                IdSizeCode    = 2,
                Length        = 512,
                BitOffset     = (uint)(1000 + i * 11000),
                DataBitOffset = (uint)(1700 + i * 11000),
                Status        = bad && i == 0 ? SectorStatus.Errored : SectorStatus.Dumped
            };
        }

        FloppyTrackInfo info = new()
        {
            Head         = head,
            Track        = track,
            Encoding     = FloppyEncoding.Mfm,
            SectorCount  = 9,
            DataRateKbps = 250,
            Rpm          = 300
        };

        return new DecodedTrack(head, track, 0, new FloppyTrack(info, sectors, new byte[9 * 512], null, null),
                                100000, null);
    }

    [Test]
    public void AtFirstEveryRingOfEveryHeadIsNotDumped()
    {
        DiscViewLive live = new();

        DiscView view = live.Snapshot();

        view.Should().NotBeNull();
        view.Kind.Should().Be(DiscViewKind.Flux);
        view.Rings.Should().Be(80);
        view.Sides.Should().HaveCount(2);

        foreach(DiscViewSide side in view.Sides)
        {
            side.Tracks.Should().HaveCount(80);
            side.Tracks.Should().OnlyContain(static t => t.Background == DiscViewArea.NotDumped);
            side.DumpedTracks.Should().Be(0);
        }

        live.FluxSnapshot().Should().BeNull();
        live.HasFlux.Should().BeFalse();
    }

    [Test]
    public void OneHeadGivesOneSide()
    {
        new DiscViewLive(1).Snapshot().Sides.Should().HaveCount(1);
    }

    [Test]
    public void FluxFillsItsRingAndNoOther()
    {
        DiscViewLive live = new();

        live.AddFlux(1, 3, [Revolution(), Revolution()]);

        DiscView view = live.Snapshot();

        view.Kind.Should().Be(DiscViewKind.Flux);
        view.Sides[1].DumpedTracks.Should().Be(1);
        view.Sides[0].DumpedTracks.Should().Be(0);
        view.Sides[1].Tracks[3].Background.Should().NotBe(DiscViewArea.NotDumped);
        view.Sides[1].Tracks[3].Density.Should().HaveCount(DiscViewBuilder.FLUX_BINS);

        view.Sides[1].Tracks.Where(static (_, r) => r != 3).Should()
            .OnlyContain(static t => t.Background == DiscViewArea.NotDumped);

        live.HasFlux.Should().BeTrue();
        live.Tracks.Should().Be(1);
    }

    [Test]
    public void SectorsGiveAViewOfSectorsWhileFluxStaysAvailable()
    {
        DiscViewLive live = new();

        live.AddFlux(0, 0, [Revolution()]);
        live.AddFlux(0, 1, [Revolution()]);
        live.AddSectors(Decoded(0, 0));
        live.AddSectors(Decoded(0, 1, true));

        DiscView view = live.Snapshot();

        view.Kind.Should().Be(DiscViewKind.Sectors);
        view.Rings.Should().Be(80);
        view.Sides[0].Tracks[0].Good.Should().Be(9);
        view.Sides[0].Tracks[1].Bad.Should().Be(1);
        view.Sides[0].Tracks[2].Background.Should().Be(DiscViewArea.NotDumped);
        view.Sides[0].DumpedTracks.Should().Be(2);
        view.Sides[0].Read.Should().Be(17);

        live.FluxSnapshot().Kind.Should().Be(DiscViewKind.Flux);
        live.FluxSnapshot().Sides[0].DumpedTracks.Should().Be(2);
    }

    [Test]
    public void ATrackGivenAgainReplacesTheFirstAndEarlierSnapshotsStayAsTheyWere()
    {
        DiscViewLive live = new();

        live.AddSectors(Decoded(0, 0, true));

        DiscView before = live.Snapshot();

        live.AddSectors(Decoded(0, 0));

        live.Snapshot().Sides[0].Tracks[0].Bad.Should().Be(0);
        live.Snapshot().Sides[0].DumpedTracks.Should().Be(1);
        before.Sides[0].Tracks[0].Bad.Should().Be(1);
    }

    [Test]
    public void EveryOtherTrackIsDrawnWithARingForEachTwoOnceTwoAreGiven()
    {
        DiscViewLive live = new();

        live.AddSectors(Decoded(0, 0));

        live.Snapshot().Sides[0].Tracks[0].Good.Should().Be(9);

        live.AddSectors(Decoded(0, 2));
        live.AddSectors(Decoded(0, 4));

        DiscView view = live.Snapshot();

        view.RingStep.Should().Be(2);
        view.Sides[0].Tracks[1].Good.Should().Be(9);
        view.Sides[0].Tracks[2].Good.Should().Be(9);
        view.Sides[0].Tracks[40].Background.Should().Be(DiscViewArea.Unformatted);
    }

    [Test]
    public void TheViewGrowsWhenATrackIsPastTheRings()
    {
        DiscViewLive live = new();

        live.AddSectors(Decoded(0, 83));

        live.Snapshot().Rings.Should().Be(84);
    }

    [Test]
    public void TracksMayBeGivenFromManyThreads()
    {
        DiscViewLive live = new();

        Parallel.For(0, 40, t =>
        {
            live.AddSectors(Decoded((uint)(t % 2), (ushort)(t / 2)));
            live.Snapshot();
        });

        live.Snapshot().Sides.Sum(static s => s.DumpedTracks).Should().Be(40);
    }

    [Test]
    public void OnlyHeadsSeenCanBeAskedFor()
    {
        DiscViewLive live = new();

        live.AddSectors(Decoded(0, 0));

        live.Snapshot().Sides.Should().HaveCount(2);
        live.Snapshot(true).Sides.Should().HaveCount(1);
        live.Snapshot(true).Rings.Should().Be(80);

        // Nothing given yet: the heads the disk was given as having
        new DiscViewLive().Snapshot(true).Sides.Should().HaveCount(2);
    }
}