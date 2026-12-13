using System;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.CommonTypes;

/// <summary>The media type a decoded floppy layout is known as, with the size of the drive it was read in</summary>
[TestFixture]
public class FloppyMediaTypeTests
{
    static FloppyLayout Linear(ushort cylinders, byte heads, ushort sectorsPerTrack, uint sectorSize)
    {
        FloppyLayout layout = new();

        layout.AddLinearImage(cylinders, heads, sectorsPerTrack, 1, sectorSize, FloppyEncoding.Mfm, 250,
                              _ => new byte[sectorSize]);

        layout.Complete();

        return layout;
    }

    [TestCase(FloppyDriveType.Unknown, MediaType.DOS_35_DS_DD_9)]
    [TestCase(FloppyDriveType.ThreeAndHalfInch, MediaType.DOS_35_DS_DD_9)]
    [TestCase(FloppyDriveType.FiveAndQuarterInch, MediaType.Unknown)]
    [TestCase(FloppyDriveType.ThreeInch, MediaType.Unknown)]
    public void Pc_720K_by_drive_size(FloppyDriveType drive, MediaType expected) =>
        Linear(80, 2, 9, 512).GuessMediaType(drive).Should().Be(expected);

    [TestCase(FloppyDriveType.Unknown, MediaType.NEC_525_HD)]
    [TestCase(FloppyDriveType.FiveAndQuarterInch, MediaType.NEC_525_HD)]
    [TestCase(FloppyDriveType.EightInch, MediaType.Unknown)]
    [TestCase(FloppyDriveType.ThreeAndHalfInch, MediaType.NEC_35_HD_8)]
    public void Nec_2HD_by_drive_size(FloppyDriveType drive, MediaType expected) =>
        Linear(77, 2, 8, 1024).GuessMediaType(drive).Should().Be(expected);

    [TestCase(FloppyDriveType.Unknown, MediaType.DOS_525_HD)]
    [TestCase(FloppyDriveType.FiveAndQuarterInch, MediaType.DOS_525_HD)]
    [TestCase(FloppyDriveType.ThreeAndHalfInch, MediaType.NEC_35_HD_15)]
    public void Pc_1200K_by_drive_size(FloppyDriveType drive, MediaType expected) =>
        Linear(80, 2, 15, 512).GuessMediaType(drive).Should().Be(expected);

    [Test]
    public void Fm_8_inch_is_not_taken_for_a_5_25_inch_one() =>
        FloppyDriveType.FiveAndQuarterInch.Fits(MediaType.NEC_8_SD).Should().BeFalse();

    [Test]
    public void Unknown_geometry_is_unknown() => Linear(4, 2, 9, 512).GuessMediaType().Should().Be(MediaType.Unknown);
}