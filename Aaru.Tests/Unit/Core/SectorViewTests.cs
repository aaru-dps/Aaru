// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : SectorViewTests.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Unit tests.
//
// --[ Description ] ----------------------------------------------------------
//
//     Tests of the data the sector visualiser shows.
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

using System.Collections.Generic;
using System.Linq;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;
using Aaru.Core.Image.SectorView;
using Aaru.Flux.Recovery;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Core;

[TestFixture]
[Category("Unit")]
public class SectorViewTests
{
    static FloppySectorInfo Sector(ushort id, SectorStatus status = SectorStatus.Dumped,
                                   FloppySectorFlags flags = FloppySectorFlags.None, ushort onMedium = 0,
                                   ushort cylinder = 5, byte head = 1)
    {
        return new FloppySectorInfo
        {
            IdCylinder   = cylinder,
            IdHead       = head,
            IdSector     = id,
            IdSizeCode   = 2,
            Status       = status,
            Flags        = flags,
            Length       = 512,
            DataOnMedium = onMedium
        };
    }

    static RecoverableField Field(string key) => new(key, 0, 0, 16, 0xFB, [1, 2, 3], true);

    static RecoveredField Recovered(string key, RecoveryMethod method, double risk, int revolution, char tier) =>
        new(Field(key), [1, 2, 3], method, risk, revolution, tier);

    static TrackRecoveryResult Result(params RecoveredField[] fields)
    {
        TrackRecoveryResult result = new();

        foreach(RecoveredField field in fields) result.Fields[field.Field.Key] = field;

        return result;
    }

    [Test]
    public void StatusOf_JudgesStoredSectors()
    {
        SectorViewBuilder.StatusOf(Sector(1)).Should().Be(SectorViewStatus.Good);
        SectorViewBuilder.StatusOf(Sector(1, SectorStatus.Errored, FloppySectorFlags.DataCrcError))
                         .Should()
                         .Be(SectorViewStatus.Bad);

        SectorViewBuilder.StatusOf(Sector(1, SectorStatus.Errored, FloppySectorFlags.DataCrcError |
                                                                    FloppySectorFlags.Weak))
                         .Should()
                         .Be(SectorViewStatus.Weak);

        SectorViewBuilder.StatusOf(Sector(1, SectorStatus.Errored, FloppySectorFlags.DataCrcError, 100))
                         .Should()
                         .Be(SectorViewStatus.WrittenOver);

        SectorViewBuilder.StatusOf(Sector(1, SectorStatus.NotDumped)).Should().Be(SectorViewStatus.NotFound);
        SectorViewBuilder.StatusOf(Sector(1, flags: FloppySectorFlags.NoDataField))
                         .Should()
                         .Be(SectorViewStatus.NotFound);
    }

    [Test]
    public void Build_KeepsPhysicalOrderAndNumbersTwins()
    {
        SectorViewTrack track = SectorViewBuilder.Build(new FloppyTrackInfo(), [Sector(3), Sector(1), Sector(3)]);

        track.Rows.Select(static r => r.Sector.IdSector).Should().Equal(3, 1, 3);
        track.Rows.Select(static r => r.Key).Should().Equal("5/1/3/2#0", "5/1/1/2#0", "5/1/3/2#1");
        track.Rows.Select(static r => r.HasTwin).Should().Equal(true, false, true);
        track.Twins.Should().Be(1);
        track.ProvenanceKnown.Should().BeFalse();
        track.Rows.Should().OnlyContain(static r => !r.ProvenanceKnown);
    }

    [Test]
    public void Count_CountsByStatus()
    {
        SectorViewTrack track =
            SectorViewBuilder.Build(new FloppyTrackInfo(), [Sector(1), Sector(2), Sector(3, SectorStatus.Errored)]);

        track.Count(SectorViewStatus.Good).Should().Be(2);
        track.Count(SectorViewStatus.Bad).Should().Be(1);
        track.Count(SectorViewStatus.Voted).Should().Be(0);
    }

    [Test]
    public void Apply_RefinesGoodSectorsByMethodAndRisk()
    {
        SectorViewTrack track =
            SectorViewBuilder.Build(new FloppyTrackInfo(), [Sector(1), Sector(2), Sector(3), Sector(4)]);

        TrackRecoveryResult result = Result(Recovered("5/1/1/2#0", RecoveryMethod.Direct, 0, 0, 'A'),
                                            Recovered("5/1/2/2#0", RecoveryMethod.Voted, 1e-5, -1, 'A'),
                                            Recovered("5/1/3/2#0", RecoveryMethod.Spliced, 2e-5, -1, 'B'),
                                            Recovered("5/1/4/2#0", RecoveryMethod.Repaired, 3e-5, 1, 'E'));

        TrackRecoveryResult one = Result(Recovered("5/1/1/2#0", RecoveryMethod.Direct, 0, 0, 'A'));

        SectorViewProvenance.Apply(track, result, [one, new TrackRecoveryResult()], [(0, 0), (0, 1)]);

        track.ProvenanceKnown.Should().BeTrue();
        track.Revolutions.Should().Be(2);

        track.Rows.Select(static r => r.Status)
             .Should()
             .Equal(SectorViewStatus.Good, SectorViewStatus.Voted, SectorViewStatus.Spliced,
                    SectorViewStatus.Repaired);

        track.Rows[1].Risk.Should().Be(1e-5);
        track.Rows[1].Revolution.Should().Be(-1);
        track.Rows[3].Revolution.Should().Be(1);
        track.Rows[3].Tier.Should().Be('E');
    }

    [Test]
    public void Apply_ReportsHowEachRevolutionReadTheSector()
    {
        SectorViewTrack track = SectorViewBuilder.Build(new FloppyTrackInfo(), [Sector(1)]);

        TrackRecoveryResult result = Result(Recovered("5/1/1/2#0", RecoveryMethod.Direct, 0, 1, 'B'));

        TrackRecoveryResult bad = new();
        bad.Failed.Add("5/1/1/2#0");

        TrackRecoveryResult good = Result(Recovered("5/1/1/2#0", RecoveryMethod.Direct, 0, 0, 'B'));

        SectorViewProvenance.Apply(track, result, [bad, good, new TrackRecoveryResult()],
                                   [(0, 0), (0, 1), (1, 0)]);

        List<SectorRevolutionRead> reads = track.Rows[0].Reads;

        reads.Select(static r => r.Read).Should().Equal(SectorViewRead.CrcError, SectorViewRead.Ok,
                                                        SectorViewRead.NotSeen);

        reads.Select(static r => r.Kept).Should().Equal(false, true, false);
        reads[1].Tier.Should().Be('B');
        reads[2].Capture.Should().Be(1);
        reads[2].CaptureRevolution.Should().Be(0);
    }

    [Test]
    public void Apply_KeepsStoredErrorsAndMarksWrittenOver()
    {
        SectorViewTrack track = SectorViewBuilder.Build(new FloppyTrackInfo(),
                                                        [
                                                            Sector(1, SectorStatus.Errored),
                                                            Sector(2, SectorStatus.Errored), Sector(3)
                                                        ]);

        // The decoding recovers sector 1, which the image holds as errored: the image is what was kept
        TrackRecoveryResult result = Result(Recovered("5/1/1/2#0", RecoveryMethod.Voted, 1e-5, -1, 'A'));
        result.Overwritten.Add("5/1/2/2#0");

        SectorViewProvenance.Apply(track, result, [], []);

        track.Rows[0].Status.Should().Be(SectorViewStatus.Bad);
        track.Rows[1].Status.Should().Be(SectorViewStatus.WrittenOver);
        track.Rows[1].ProvenanceKnown.Should().BeTrue();

        // Sector 3 was not found by the decoding: unknown provenance
        track.Rows[2].ProvenanceKnown.Should().BeFalse();
        track.Rows[2].Status.Should().Be(SectorViewStatus.Good);
    }
}