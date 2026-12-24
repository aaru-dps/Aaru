// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : DiscViewBuilderTests.cs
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
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;
using Aaru.Core.Graphics;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Graphics;

/// <summary>Disc views built from synthetic floppy tracks</summary>
[TestFixture]
[Category("Unit")]
public class DiscViewBuilderTests
{
    const uint CELLS = 100000;

    static FloppySectorInfo Sector(ushort id, uint idCell, uint dataCell, SectorStatus status = SectorStatus.Dumped,
                                   FloppySectorFlags flags = FloppySectorFlags.None) => new()
    {
        IdSector      = id,
        IdSizeCode    = 2,
        Length        = 512,
        BitOffset     = idCell,
        DataBitOffset = dataCell,
        Status        = status,
        Flags         = flags
    };

    static DiscViewSource Track(uint head, ushort track, FloppySectorInfo[] sectors, uint cells = CELLS,
                                FloppyTrackFlags flags = FloppyTrackFlags.None, bool[] reconstructed = null) => new()
    {
        Info = new FloppyTrackInfo
        {
            Head         = head,
            Track        = track,
            Encoding     = FloppyEncoding.Mfm,
            Flags        = flags,
            SectorCount  = (ushort)sectors.Length,
            DataRateKbps = 250,
            Rpm          = 300
        },
        Sectors       = sectors,
        Cells         = cells,
        Reconstructed = reconstructed
    };

    static FloppySectorInfo[] NineSectors()
    {
        FloppySectorInfo[] sectors = new FloppySectorInfo[9];

        for(int i = 0; i < 9; i++)
            sectors[i] = Sector((ushort)(i + 1), (uint)(1000 + i * 11000), (uint)(1000 + i * 11000 + 700));

        return sectors;
    }

    [Test]
    public void NoTracksGivesNoView() => DiscViewBuilder.Build([]).Should().BeNull();

    [Test]
    public void RingsGoUpToTheLastTrackAndUndumpedOnesAreMarked()
    {
        DiscView view = DiscViewBuilder.Build([Track(0, 0, NineSectors()), Track(0, 3, NineSectors())]);

        view.Rings.Should().Be(4);
        view.Sides.Should().HaveCount(1);
        view.Sides[0].Tracks.Select(static t => t.Background)
            .Should()
            .Equal(DiscViewArea.Gap, DiscViewArea.NotDumped, DiscViewArea.NotDumped, DiscViewArea.Gap);

        view.Sides[0].DumpedTracks.Should().Be(2);
    }

    [Test]
    public void ADiskRecordedOnEveryOtherTrackIsDrawnAsAnEightyTrackOneWithItsTracksSideBySide()
    {
        DiscView view = DiscViewBuilder.Build([Track(0, 0, NineSectors()), Track(0, 2, NineSectors()),
                                               Track(0, 4, NineSectors())]);

        view.Rings.Should().Be(80);

        DiscViewTrack[] tracks = view.Sides[0].Tracks;

        tracks.Take(3).Select(static t => t.Background).Should().OnlyContain(static b => b == DiscViewArea.Gap);
        tracks.Take(3).Select(static t => t.Track).Should().Equal((ushort)0, (ushort)1, (ushort)2);
        tracks.Skip(3).Take(37).Select(static t => t.Background).Should()
              .OnlyContain(static b => b == DiscViewArea.NotDumped);
        tracks.Skip(40).Select(static t => t.Background).Should()
              .OnlyContain(static b => b == DiscViewArea.Unformatted);
        view.Sides[0].DumpedTracks.Should().Be(3);
        view.Sides[0].UnformattedTracks.Should().Be(0);
    }

    [TestCase(new[] { 0, 2, 4, 78 }, 2)]
    [TestCase(new[] { 0, 1, 2 }, 1)]
    [TestCase(new[] { 0, 2, 3 }, 1)]
    [TestCase(new[] { 40 }, 1)]
    [TestCase(new[] { 0, 0 }, 1)]
    public void TheRingStepIsTwoOnlyWhenEveryTrackIsEven(int[] tracks, int step)
    {
        DiscViewBuilder.RingStep(tracks).Should().Be(step);
    }

    [Test]
    public void OneDiscPerHead()
    {
        DiscView view = DiscViewBuilder.Build([Track(1, 0, NineSectors()), Track(0, 0, NineSectors())]);

        view.Sides.Select(static s => s.Head).Should().Equal(0u, 1u);
    }

    [Test]
    public void SectorsArePlacedByTheirCells()
    {
        DiscView      view  = DiscViewBuilder.Build([Track(0, 0, NineSectors())]);
        DiscViewTrack track = view.Sides[0].Tracks[0];

        track.PositionsKnown.Should().BeTrue();

        DiscViewSpan id = track.Spans.First(static s => s.Area == DiscViewArea.IdField);
        id.Start.Should().BeApproximately(1000.0 / CELLS, 1e-9);

        DiscViewSpan data = track.Spans.First(static s => s.Area == DiscViewArea.Good);
        data.Start.Should().BeApproximately(1700.0 / CELLS, 1e-9);

        // 6 bytes of marks and check and 512 of data, 16 cells each
        data.End.Should().BeApproximately((1700.0 + (512 + 6) * 16) / CELLS, 1e-9);

        track.Spans.Count(static s => s.Area == DiscViewArea.IdField).Should().Be(9);
        track.Spans.Count(static s => s.Area == DiscViewArea.Good).Should().Be(9);
        track.Spans.Should().OnlyContain(static s => s.Start >= 0 && s.End <= 1 && s.Start < s.End);
    }

    [Test]
    public void DataIsCutWhereTheNextSectorStarts()
    {
        FloppySectorInfo[] sectors = [Sector(1, 1000, 1700), Sector(2, 3000, 3700)];

        DiscViewTrack track = DiscViewBuilder.Build([Track(0, 0, sectors)]).Sides[0].Tracks[0];

        track.Spans.First(static s => s.Area == DiscViewArea.Good).End.Should().BeApproximately(3000.0 / CELLS, 1e-9);
    }

    [Test]
    public void DataRunningThroughTheIndexIsSplit()
    {
        FloppySectorInfo[] sectors = [Sector(1, 98000, 98700)];

        DiscViewTrack track = DiscViewBuilder.Build([Track(0, 0, sectors)]).Sides[0].Tracks[0];

        List<DiscViewSpan> data = track.Spans.Where(static s => s.Area == DiscViewArea.Good).ToList();

        data.Should().HaveCount(2);
        data[0].End.Should().Be(1);
        data[1].Start.Should().Be(0);
        data[1].End.Should().BeApproximately((98700.0 + 518 * 16 - CELLS) / CELLS, 1e-9);
    }

    [Test]
    public void TrackLengthComesFromDataRateWithoutBitstream()
    {
        FloppySectorInfo[] sectors = [Sector(1, 1000, 1700)];

        DiscViewTrack track = DiscViewBuilder.Build([Track(0, 0, sectors, 0)]).Sides[0].Tracks[0];

        // 250 kbit/s at 300 rpm: 100 000 cells
        track.Spans.First(static s => s.Area == DiscViewArea.IdField).Start.Should().BeApproximately(0.01, 1e-9);
    }

    [Test]
    public void UnknownPositionsAreSpreadEvenly()
    {
        FloppySectorInfo[] sectors = [Sector(1, 0, 0), Sector(2, 0, 0), Sector(3, 0, 0), Sector(4, 0, 0)];

        DiscViewTrack track = DiscViewBuilder.Build([Track(0, 0, sectors)]).Sides[0].Tracks[0];

        track.PositionsKnown.Should().BeFalse();

        track.Spans.Where(static s => s.Area == DiscViewArea.IdField)
             .Select(static s => s.Start)
             .Should()
             .Equal(0, 0.25, 0.5, 0.75);
    }

    [TestCase(SectorStatus.Dumped, FloppySectorFlags.None, false, DiscViewArea.Good)]
    [TestCase(SectorStatus.Dumped, FloppySectorFlags.None, true, DiscViewArea.Recovered)]
    [TestCase(SectorStatus.Errored, FloppySectorFlags.DataCrcError, false, DiscViewArea.Bad)]
    [TestCase(SectorStatus.Errored, FloppySectorFlags.DataCrcError | FloppySectorFlags.Weak, false,
              DiscViewArea.Weak)]
    [TestCase(SectorStatus.Dumped, FloppySectorFlags.DataCrcError, false, DiscViewArea.Good)]
    [TestCase(SectorStatus.Dumped, FloppySectorFlags.NoDataField, false, DiscViewArea.NotFound)]
    [TestCase(SectorStatus.NotDumped, FloppySectorFlags.None, false, DiscViewArea.NotFound)]
    public void SectorStatusGivesItsArea(SectorStatus status, FloppySectorFlags flags, bool reconstructed,
                                         DiscViewArea area) =>
        DiscViewBuilder.SectorArea(Sector(1, 0, 0, status, flags), reconstructed).Should().Be(area);

    [Test]
    public void CaptionCountsSectorsAndBytes()
    {
        FloppySectorInfo[] sectors =
        [
            Sector(1, 1000, 1700), Sector(2, 12000, 12700, SectorStatus.Errored, FloppySectorFlags.DataCrcError),
            Sector(3, 23000, 23700)
        ];

        DiscViewSide side = DiscViewBuilder
                           .Build([
                                      Track(0, 0, sectors, reconstructed: [false, false, true]),
                                      Track(0, 1, [], flags: FloppyTrackFlags.Unformatted)
                                  ])
                           .Sides[0];

        side.DumpedTracks.Should().Be(2);
        side.UnformattedTracks.Should().Be(1);
        side.Sectors.Should().Be(3);
        side.Read.Should().Be(2);
        side.BadSectors.Should().Be(1);
        side.Bytes.Should().Be(1024);
        side.Encodings.Should().Equal(FloppyEncoding.Mfm);
        side.Tracks[0].Recovered.Should().Be(1);
        side.Tracks[1].Background.Should().Be(DiscViewArea.Unformatted);
    }

    [Test]
    public void SectorsTheMappingsHaveAndTheTrackLacksAreNotFound()
    {
        FloppyMapping mapping = new()
        {
            FirstCylinder   = 0,
            LastCylinder    = 0,
            FirstHead       = 0,
            LastHead        = 0,
            SectorsPerTrack = 9,
            FirstSectorId   = 1,
            SectorSize      = 512,
            SizeCode        = 2
        };

        FloppySectorInfo[] sectors = NineSectors().Take(7).ToArray();

        DiscViewSide side = DiscViewBuilder.Build([Track(0, 0, sectors)], [mapping]).Sides[0];

        side.Sectors.Should().Be(9);
        side.Read.Should().Be(7);
        side.BadSectors.Should().Be(2);
        side.Tracks[0].NotFound.Should().Be(2);
    }

    [Test]
    public void QuarterTracksAreLeftOut()
    {
        DiscViewSource quarter = Track(0, 5, NineSectors());
        quarter.Info.SubTrack = 1;

        DiscView view = DiscViewBuilder.Build([Track(0, 0, NineSectors()), quarter]);

        view.Rings.Should().Be(1);
    }
}