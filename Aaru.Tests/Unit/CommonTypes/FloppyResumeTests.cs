using System.Collections.Generic;
using System.Text.Json;
using Aaru.CommonTypes.AaruMetadata;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Metadata;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.CommonTypes;

/// <summary>
///     The floppy part of the resume file survives being written and read back, and old files load without it
/// </summary>
[TestFixture]
public class FloppyResumeTests
{
    static Resume RoundTrip(Resume resume)
    {
        string json = JsonSerializer.Serialize(new ResumeJson
                                               {
                                                   Resume = resume
                                               },
                                               typeof(ResumeJson),
                                               ResumeJsonContext.Default);

        return (JsonSerializer.Deserialize(json, typeof(ResumeJson), ResumeJsonContext.Default) as ResumeJson)
             ?.Resume;
    }

    [Test]
    public void Floppy_part_round_trips()
    {
        Resume read = RoundTrip(new Resume
        {
            Removable = true,
            Tries     = [],
            Floppy = new FloppyResume
            {
                Dumped = TrackExtent.FromTracks([(0, 0, 0), (1, 0, 0), (0, 1, 0)]),
                Failed =
                [
                    new FloppyFailedTrack
                    {
                        Head     = 1,
                        Track    = 12,
                        SubTrack = 2,
                        Tries    = 10
                    }
                ],
                LastTried = new FloppyTrackPosition
                {
                    Head     = 1,
                    Track    = 41,
                    SubTrack = 3
                },
                Parameters = new FloppyResumeParameters
                {
                    Unit         = 1,
                    LastTrack    = 81,
                    Heads        = 2,
                    SubTracks    = 4,
                    Revolutions  = 5,
                    DensityHigh  = true,
                    PackingWidth = 6,
                    PackingBase  = 40,
                    Rpm          = 300.1,
                    Encoding     = "Mfm",
                    Step         = FloppyStepping.Double,
                    DensityLine  = FloppyDensityLine.High,
                    PackingMode  = FloppyFluxPacking.Off,
                    Tries        = 7
                }
            }
        });

        FloppyResume floppy = read.Floppy;
        floppy.Should().NotBeNull();
        floppy.Dumped.Should().HaveCount(2);
        floppy.Failed.Should().ContainSingle().Which.Should().Be(new FloppyFailedTrack
        {
            Head     = 1,
            Track    = 12,
            SubTrack = 2,
            Tries    = 10
        });

        floppy.LastTried.SubTrack.Should().Be(3);
        floppy.LastTried.Track.Should().Be(41);
        floppy.Parameters.SubTracks.Should().Be(4);
        floppy.Parameters.PackingWidth.Should().Be(6);
        floppy.Parameters.PackingBase.Should().Be(40);
        floppy.Parameters.DensityHigh.Should().BeTrue();
        floppy.Parameters.Encoding.Should().Be("Mfm");
        floppy.Parameters.Step.Should().Be(FloppyStepping.Double);
        floppy.Parameters.DensityLine.Should().Be(FloppyDensityLine.High);
        floppy.Parameters.PackingMode.Should().Be(FloppyFluxPacking.Off);
        floppy.Parameters.Tries.Should().Be(7);
    }

    [Test]
    public void Resume_files_of_other_dumps_have_no_floppy_part()
    {
        Resume read = RoundTrip(new Resume
        {
            NextBlock = 100,
            BadBlocks = new List<ulong>
            {
                5
            }
        });

        read.Floppy.Should().BeNull();
        read.NextBlock.Should().Be(100);
    }
}