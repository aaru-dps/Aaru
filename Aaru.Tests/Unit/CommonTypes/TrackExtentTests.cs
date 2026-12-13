// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : TrackExtentTests.cs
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

using System.Collections.Generic;
using System.Linq;
using Aaru.CommonTypes.AaruMetadata;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.CommonTypes;

/// <summary>Physical tracks a drive read, as the fewest ranges</summary>
[TestFixture]
public class TrackExtentTests
{
    static IEnumerable<(uint head, ushort cylinder, byte subTrack)> Tracks(uint heads, int cylinders,
                                                                            byte subTracks = 1)
    {
        for(byte s = 0; s < subTracks; s++)
        {
            for(uint h = 0; h < heads; h++)
            {
                for(ushort c = 0; c < cylinders; c++) yield return (h, c, s);
            }
        }
    }

    static string Show(List<TrackExtent> ranges) => string.Join(" ",
                                                                ranges.Select(static r =>
                                                                    $"h{r.StartHead}-{r.EndHead} c{r.StartCylinder}-{r.EndCylinder} s{r.StartSubTrack}-{r.EndSubTrack}"));

    [Test]
    public void WholeDiskIsOneRange() => Show(TrackExtent.FromTracks(Tracks(2, 80).Reverse()))
                                            .Should()
                                            .Be("h0-1 c0-79 s0-0");

    [Test]
    public void QuarterTracksAreOneRange() => Show(TrackExtent.FromTracks(Tracks(1, 35, 4)))
                                                 .Should()
                                                 .Be("h0-0 c0-34 s0-3");

    [Test]
    public void MissingTrackSplitsItsHead() =>
        Show(TrackExtent.FromTracks(Tracks(2, 80).Where(static t => t is not { head: 1, cylinder: 40 })))
           .Should()
           .Be("h0-0 c0-79 s0-0 h1-1 c0-39 s0-0 h1-1 c41-79 s0-0");

    [Test]
    public void HeadsOfDifferentLengthsStaySeparate() =>
        Show(TrackExtent.FromTracks(Tracks(1, 84).Concat(Tracks(2, 80).Where(static t => t.head == 1))))
           .Should()
           .Be("h0-0 c0-83 s0-0 h1-1 c0-79 s0-0");

    [Test]
    public void RepeatsAreIgnored() => Show(TrackExtent.FromTracks(Tracks(1, 3).Concat(Tracks(1, 3))))
                                          .Should()
                                          .Be("h0-0 c0-2 s0-0");

    [Test]
    public void NothingReadIsNoRange() => TrackExtent.FromTracks([]).Should().BeEmpty();
}