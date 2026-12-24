// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FluxViewTests.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Unit tests.
//
// --[ Description ] ----------------------------------------------------------
//
//     Flux visualiser data model on synthetic revolutions.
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

using System;
using System.Collections.Generic;
using System.Linq;
using Aaru.Core.Graphics;
using Aaru.Flux;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Flux;

/// <summary>Series, histogram, bands and polar rings of the flux visualiser</summary>
[TestFixture]
[Category("Unit")]
public class FluxViewTests
{
    const double CELL = 2000;

    /// <summary>A revolution of MFM-like intervals (2, 3 and 4 cells), with a little jitter</summary>
    static Revolution Mfm(int transitions, int seed)
    {
        Random   random = new Random(seed);
        double[] times  = new double[transitions];
        double   time   = 0;

        for(int i = 0; i < transitions; i++)
        {
            time     += (2 + random.Next(3)) * CELL + random.Next(-40, 40);
            times[i] =  time;
        }

        return new Revolution { Transitions = times, Duration = time + 3 * CELL };
    }

    static FluxTrackView Track(int revolutions)
    {
        return FluxTrackView.Build(Enumerable.Range(0, revolutions).Select(r => Mfm(30000, r + 1)).ToList(), 25000);
    }

    [Test]
    public void SeriesKeepOneIntervalPerTransition()
    {
        FluxTrackView view = Track(2);

        view.Revolutions.Should().HaveCount(2);
        view.Revolutions[1].Index.Should().Be(1);
        view.Revolutions[0].Intervals.Should().HaveCount(view.Revolutions[0].Times.Length);
        view.Revolutions[0].Intervals.Sum().Should().BeApproximately(view.Revolutions[0].Times[^1], 0.001);
    }

    [Test]
    public void SelectTakesOneRevolutionOrAll()
    {
        FluxTrackView view = Track(3);

        view.Select(-1).Should().HaveCount(3);
        view.Select(1).Select(static r => r.Index).Should().Equal(1);
        view.Select(7).Should().HaveCount(3);
    }

    [Test]
    public void HistogramCountsIntervalsAndHasThreePeaks()
    {
        FluxTrackView view      = Track(1);
        FluxHistogram histogram = FluxHistogram.Build(view.Select(-1));

        histogram.Total.Should().Be(29999);
        histogram.Counts.Sum().Should().Be(histogram.Total);
        histogram.Limit.Should().BeInRange(8000, 12000);

        // Every run of cells has most of its intervals within 50 ns of it
        foreach(int run in new[] { 2, 3, 4 })
        {
            int near = Enumerable.Range(histogram.BinOf(run * CELL - 50), 10).Sum(b => histogram.Counts[b]);

            near.Should().BeGreaterThan(histogram.Total / 5);
        }
    }

    [Test]
    public void HistogramCountsOverflowSeparately()
    {
        Revolution revolution = new Revolution { Transitions = [1000, 3000, 60000, 62000], Duration = 70000 };

        FluxHistogram histogram = FluxHistogram.Build([new FluxRevolutionSeries(0, revolution)]);

        // The first interval is from the index and left out; 57000 is past the longest bin
        histogram.Total.Should().Be(2);
        histogram.Overflow.Should().Be(1);
        histogram.BinOf(-1).Should().Be(-1);
        histogram.BinOf(FluxHistogram.LONGEST).Should().Be(-1);
    }

    [Test]
    public void AnalyzeFindsFamilyAndBands()
    {
        FluxSelection selection = Track(2).Analyze(-1);

        selection.Family.Should().Be(EncodingFamily.Mfm);
        selection.CellTime.Should().BeApproximately(CELL, 60);
        selection.Bands.Select(static b => b.Run).Should().Equal(2, 3, 4);
        selection.Bands[1].Position.Should().BeApproximately(3 * selection.CellTime, 0.001);
        selection.Statistics.Peaks.Should().HaveCountGreaterThanOrEqualTo(3);
    }

    [Test]
    public void AnalyzeOfOneRevolutionUsesOnlyIt()
    {
        FluxSelection all = Track(2).Analyze(-1);
        FluxSelection one = Track(2).Analyze(0);

        one.Histogram.Total.Should().BeLessThan(all.Histogram.Total);
    }

    [Test]
    public void BandsOfNoFamilyAreEmpty()
    {
        FluxTrackView.Bands(EncodingFamily.None, 2000).Should().BeEmpty();
        FluxTrackView.Bands(EncodingFamily.Fm, 0).Should().BeEmpty();
        FluxTrackView.Bands(EncodingFamily.Fm, 4000).Select(static b => b.Position).Should().Equal(4000, 8000);
    }

    [Test]
    public void ColumnsKeepTheExtremesOfEverySpan()
    {
        Revolution revolution = new Revolution
        {
            Transitions = [100, 300, 350, 900, 950],
            Duration    = 1000
        };

        FluxRevolutionSeries series = new FluxRevolutionSeries(0, revolution);

        FluxColumn[] columns = series.Columns(0, 1000, 2);

        columns[0].Count.Should().Be(3);
        columns[0].Minimum.Should().Be(50);
        columns[0].Maximum.Should().Be(200);
        columns[1].Count.Should().Be(2);
        columns[1].Maximum.Should().Be(550);

        series.Columns(400, 800, 4).Should().OnlyContain(static c => c.Count == 0);
        series.Columns(0, 1000, 0).Should().BeEmpty();
    }

    [Test]
    public void NearestFindsTheClosestTransition()
    {
        FluxRevolutionSeries series = new FluxRevolutionSeries(0, new Revolution { Transitions = [100, 300, 900], Duration = 1000 });

        series.Nearest(0).Should().Be(0);
        series.Nearest(190).Should().Be(0);
        series.Nearest(210).Should().Be(1);
        series.Nearest(5000).Should().Be(2);
        series.LowerBound(300).Should().Be(1);

        new FluxRevolutionSeries(0, new Revolution { Transitions = [], Duration = 1000 }).Nearest(10).Should().Be(-1);
    }

    [Test]
    public void RingOfIntervalsAveragesEverySector()
    {
        // Four sectors of 250 ns: 100 and 200 in the first, none in the second, 300 in the third and the fourth
        FluxRevolutionSeries series = new FluxRevolutionSeries(0, new Revolution
        {
            Transitions = [100, 200, 600, 900],
            Duration    = 1000
        });

        double[] ring = series.Ring(4, FluxPolarMeasure.Interval);

        ring[0].Should().Be(100);
        double.IsNaN(ring[1]).Should().BeTrue();
        ring[2].Should().Be(400);
        ring[3].Should().Be(300);
    }

    [Test]
    public void RingOfDensityCountsTransitionsPerMicrosecond()
    {
        // 1 ms revolution in 4 sectors of 250 us: 2 transitions in the first sector
        FluxRevolutionSeries series = new FluxRevolutionSeries(0, new Revolution
        {
            Transitions = [100_000, 200_000, 600_000],
            Duration    = 1_000_000
        });

        double[] ring = series.Ring(4, FluxPolarMeasure.Density);

        ring[0].Should().BeApproximately(2 / 250.0, 1e-9);
        ring[1].Should().Be(0);
        ring[2].Should().BeApproximately(1 / 250.0, 1e-9);
    }

    [Test]
    public void RingScaleIgnoresTheExtremeValues()
    {
        double[] ring = Enumerable.Range(0, 1000).Select(static i => i == 999 ? 1e9 : 4000.0).ToArray();

        FluxRevolutionSeries.RingScale([ring]).Should().Be(4000);
        FluxRevolutionSeries.RingScale([[double.NaN]]).Should().Be(1);
    }

    [Test]
    public void EmptyTrackHasNothingToShow()
    {
        FluxTrackView view = FluxTrackView.Build([], 25000);

        view.Revolutions.Should().BeEmpty();
        view.Duration.Should().Be(0);
        view.Analyze(-1).Histogram.Total.Should().Be(0);
        view.Analyze(-1).Bands.Should().BeEmpty();
    }
}