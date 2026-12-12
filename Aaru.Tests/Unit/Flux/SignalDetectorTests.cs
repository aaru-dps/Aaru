// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : SignalDetectorTests.cs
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
using Aaru.Flux.Recovery;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Flux;

/// <summary>Telling recorded data from noise, on synthetic tracks</summary>
[TestFixture]
[Category("Unit")]
public class SignalDetectorTests
{
    const double DURATION = 200_000_000 / 1000.0 * 1000; // 200 ms in ns

    /// <summary>Transitions of the given cells, with jitter, one revolution</summary>
    static Revolution Clocked(bool[] cells, double cellTime, double jitter, int seed)
    {
        Random       random      = new(seed);
        List<double> transitions = [];

        for(int i = 0; i < cells.Length; i++)
        {
            if(!cells[i]) continue;

            double u1 = 1.0 - random.NextDouble();
            double u2 = random.NextDouble();
            transitions.Add((i + 0.5) * cellTime + Math.Sqrt(-2 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2) * jitter * cellTime);
        }

        return new Revolution { Transitions = transitions.ToArray(), Duration = cells.Length * cellTime };
    }

    /// <summary>Unclocked flux: intervals spread from 1 to 12 µs</summary>
    static Revolution Noise(int seed, double from = 1000, double to = 12_000)
    {
        Random       random      = new(seed);
        List<double> transitions = [];
        double       t           = 0;

        while(true)
        {
            t += from + random.NextDouble() * (to - from);

            if(t >= DURATION) break;

            transitions.Add(t);
        }

        return new Revolution { Transitions = transitions.ToArray(), Duration = DURATION };
    }

    static bool[] Cells(CellCode code, int count, int seed)
    {
        Random     random = new(seed);
        List<bool> cells  = [];

        while(cells.Count < count)
        {
            int run = code.Classes[random.Next(code.Classes.Length)];

            for(int i = 1; i < run; i++) cells.Add(false);

            cells.Add(true);
        }

        return cells.Take(count).ToArray();
    }

    [TestCase(2000, "MFM")]
    [TestCase(4000, "FM")]
    [TestCase(4000, "GCR")]
    [TestCase(500, "MFM")]
    public void Recorded_data_is_recorded(double cellTime, string family)
    {
        CellCode code  = family switch { "FM" => CellCode.Fm, "GCR" => CellCode.Gcr, _ => CellCode.Mfm };
        bool[]   cells = Cells(code, (int)(DURATION / cellTime), 1);

        SignalReport report = SignalDetector.Examine([Clocked(cells, cellTime, 0.04, 2), Clocked(cells, cellTime, 0.04, 3)],
                                                     code);

        report.Content.Should().Be(TrackContent.Recorded);
        report.CellTime.Should().BeApproximately(cellTime, cellTime * 0.02);
        report.CoherentShare.Should().BeGreaterThan(0.9);
        // 4% jitter on every transition is harsher than real media, where FM and GCR tracks match 0.99 or more
        report.Repeatability.Should().BeGreaterThan(0.5);
        report.Violations.Should().BeLessThan(0.01);
    }

    [Test]
    public void Noise_is_not_recorded_data()
    {
        SignalReport report = SignalDetector.Examine([Noise(1), Noise(2)], CellCode.Mfm);

        report.Content.Should().Be(TrackContent.NoRecordedData);
        report.CoherentShare.Should().BeLessThan(0.05);
        report.Repeatability.Should().BeLessThan(0.2);
    }

    [Test]
    public void Empty_track_is_not_recorded_data()
    {
        SignalDetector.Examine([new Revolution { Transitions = [], Duration = DURATION }]).Content.Should()
                      .Be(TrackContent.NoRecordedData);
    }

    /// <summary>Flux that is the same on every revolution is recorded, even with no clock to find</summary>
    [Test]
    public void Repeating_unclocked_flux_is_recorded()
    {
        Revolution first  = Noise(7);
        Revolution second = new() { Transitions = first.Transitions.Select(t => t + 3).ToArray(), Duration = DURATION };

        SignalReport report = SignalDetector.Examine([first, second]);

        report.Content.Should().Be(TrackContent.Recorded);
    }
}