// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : DiscViewFluxTests.cs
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
using Aaru.Core.Graphics;
using Aaru.Flux;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Graphics;

/// <summary>Disc views of flux built from synthetic revolutions</summary>
[TestFixture]
[Category("Unit")]
public class DiscViewFluxTests
{
    /// <summary>A revolution at 300 rpm, in nanoseconds</summary>
    const double DURATION = 200_000_000;

    /// <summary>Cell time of double density MFM, in nanoseconds</summary>
    const double CELL = 2000;

    /// <summary>
    ///     A revolution of MFM-like flux: runs of 2, 3 and 4 cells at random, but runs of 2 cells only (the densest)
    ///     between two fractions of the revolution
    /// </summary>
    static Revolution Mfm(int seed, double denseFrom = 0, double denseTo = 0)
    {
        Random       random      = new(seed);
        List<double> transitions = [];
        int          cell        = 0;
        int          cells       = (int)(DURATION / CELL);

        while(true)
        {
            double angle = (double)cell / cells;
            int    run   = angle >= denseFrom && angle < denseTo ? 2 : 2 + random.Next(3);

            cell += run;

            if(cell >= cells) break;

            transitions.Add(cell * CELL + (random.NextDouble() - 0.5) * CELL * 0.1);
        }

        return new Revolution
        {
            Transitions = transitions.ToArray(),
            Duration    = DURATION
        };
    }

    /// <summary>Unclocked flux, different on every revolution: intervals spread from 1 to 12 µs</summary>
    static Revolution Noise(int seed)
    {
        Random       random      = new(seed);
        List<double> transitions = [];
        double       time        = 0;

        while(true)
        {
            time += 1000 + random.NextDouble() * 11000;

            if(time >= DURATION) break;

            transitions.Add(time);
        }

        return new Revolution
        {
            Transitions = transitions.ToArray(),
            Duration    = DURATION
        };
    }

    static DiscViewFluxSource Track(uint head, ushort track, params Revolution[] revolutions)
    {
        return new DiscViewFluxSource
        {
            Head        = head,
            Track       = track,
            Revolutions = revolutions
        };
    }

    static DiscViewFluxSource Recorded(uint head, ushort track)
    {
        return Track(head, track, Mfm(track * 2 + (int)head), Mfm(track * 2 + (int)head));
    }

    [Test]
    public void NoTracksGivesNoView()
    {
        DiscViewBuilder.BuildFlux([]).Should().BeNull();
    }

    [Test]
    public void IsAViewOfFluxWithARingUpToTheLastTrack()
    {
        DiscView view = DiscViewBuilder.BuildFlux([Recorded(0, 0), Recorded(0, 2), Recorded(1, 1)]);

        view.Kind.Should().Be(DiscViewKind.Flux);
        view.Rings.Should().Be(3);
        view.Sides.Select(static s => s.Head).Should().Equal(0u, 1u);

        view.Sides[0]
            .Tracks.Select(static t => t.Background)
            .Should()
            .Equal(DiscViewArea.Gap, DiscViewArea.NotDumped, DiscViewArea.Gap);

        view.Sides[1]
            .Tracks.Select(static t => t.Background)
            .Should()
            .Equal(DiscViewArea.NotDumped, DiscViewArea.Gap, DiscViewArea.NotDumped);
    }

    [Test]
    public void RecordedTracksHaveTheirDensityInBins()
    {
        DiscViewTrack track = DiscViewBuilder.BuildFlux([Recorded(0, 0)]).Sides[0].Tracks[0];

        track.Density.Should().HaveCount(DiscViewBuilder.FLUX_BINS);
        track.Density.Should().OnlyContain(static d => d >= 0 && d <= 1);
        track.Spans.Should().BeEmpty();
        track.Sectors.Should().Be(0);
    }

    [Test]
    public void DenserFluxIsHigherWhereItIsAlongTheRevolution()
    {
        // The second quarter of the revolution, from the index, is denser
        DiscViewFluxSource source = Track(0, 0, Mfm(1, 0.25, 0.5), Mfm(2, 0.25, 0.5));

        float[] density = DiscViewBuilder.BuildFlux([source]).Sides[0].Tracks[0].Density;

        const int quarter = DiscViewBuilder.FLUX_BINS / 4;

        double dense = density.Skip(quarter + 2).Take(quarter - 4).Average();
        double rest  = density.Take(quarter - 2).Concat(density.Skip(quarter * 2 + 2)).Average();

        dense.Should().BeGreaterThan(0.8);
        rest.Should().BeLessThan(0.4);
    }

    [Test]
    public void NoiseIsUnformatted()
    {
        DiscView view = DiscViewBuilder.BuildFlux([Recorded(0, 0), Track(0, 1, Noise(1), Noise(2))]);

        DiscViewTrack noise = view.Sides[0].Tracks[1];

        noise.Background.Should().Be(DiscViewArea.Unformatted);
        noise.Density.Should().BeNull();
    }

    [Test]
    public void TracksWithNoRevolutionsAreUnformatted()
    {
        DiscView view = DiscViewBuilder.BuildFlux([Track(0, 0)]);

        view.Sides[0].Tracks[0].Background.Should().Be(DiscViewArea.Unformatted);
    }

    [Test]
    public void CaptionCountsTracksSpeedAndTransitions()
    {
        DiscView view = DiscViewBuilder.BuildFlux([Recorded(0, 0), Recorded(0, 1), Track(0, 3, Noise(1), Noise(2))]);

        DiscViewSide side = view.Sides[0];

        side.DumpedTracks.Should().Be(3);
        side.UnformattedTracks.Should().Be(1);
        side.Rpm.Should().BeApproximately(300, 0.01);

        // Runs of 3 cells on average
        side.TransitionsPerRevolution.Should().BeInRange(32000, 35000);
        side.Sectors.Should().Be(0);
    }

    [Test]
    public void HalfTracksAreLeftOut()
    {
        DiscViewFluxSource half = Recorded(0, 1);
        half.SubTrack = 2;

        DiscView view = DiscViewBuilder.BuildFlux([Recorded(0, 0), half]);

        view.Rings.Should().Be(1);
    }
}