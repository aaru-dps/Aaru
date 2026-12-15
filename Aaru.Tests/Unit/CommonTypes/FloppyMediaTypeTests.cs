using System;
using System.Linq;
using System.Reflection;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.CommonTypes;

/// <summary>The media type a decoded floppy layout is known as, with the size of the drive it was read in</summary>
[TestFixture]
public class FloppyMediaTypeTests
{
    static FloppyLayout Linear(ushort cylinders, byte heads, ushort sectorsPerTrack, uint sectorSize,
                               ushort firstSectorId = 1)
    {
        FloppyLayout layout = new();

        layout.AddLinearImage(cylinders, heads, sectorsPerTrack, firstSectorId, sectorSize, FloppyEncoding.Mfm, 250,
                              _ => new byte[sectorSize]);

        layout.Complete();

        return layout;
    }

    [TestCase(FloppyDriveType.Unknown, MediaType.DOS_35_DS_DD_9)]
    [TestCase(FloppyDriveType.ThreeAndHalfInch, MediaType.DOS_35_DS_DD_9)]
    [TestCase(FloppyDriveType.FiveAndQuarterInch, MediaType.Unknown)]
    [TestCase(FloppyDriveType.ThreeInch, MediaType.CompactFloppy)]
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

    [Test]
    public void A_media_type_is_of_the_machine_its_names_say()
    {
        MediaType.DOS_35_DS_DD_9.Platform().Should().Be(FloppyPlatform.IbmPc, "ECMA_100 is another name of it");
        MediaType.CBM_35_DD.Platform().Should().Be(FloppyPlatform.Commodore);
        MediaType.ACORN_35_DS_DD.Platform().Should().Be(FloppyPlatform.Acorn);
        MediaType.CBM_AMIGA_35_DD.Platform().Should().Be(FloppyPlatform.Amiga);
    }

    [Test]
    public void The_filesystem_says_which_machine_the_geometry_is_of()
    {
        // 80 × 2 × 10 × 512 is known as Commodore's 1581: a FAT disk of that geometry is not one
        Linear(80, 2, 10, 512).GuessMediaType().Should().Be(MediaType.CBM_35_DD);
        Linear(80, 2, 10, 512).GuessMediaType(platforms: [FloppyPlatform.Commodore]).Should().Be(MediaType.CBM_35_DD);

        Linear(80, 2, 10, 512).GuessMediaType(platforms: [FloppyPlatform.IbmPc, FloppyPlatform.Atari]).
                               Should().
                               Be(MediaType.Unknown);

        // A 720K FAT disk is the PC's
        Linear(80, 2, 9, 512).GuessMediaType(platforms: [FloppyPlatform.IbmPc]).
                              Should().
                              Be(MediaType.DOS_35_DS_DD_9);
    }

    [Test]
    public void Machines_of_one_geometry_are_told_by_the_number_their_sectors_count_from()
    {
        // 80 × 1 × 16 × 256: Thomson counts from 1, Acorn ADFS from 0
        Linear(80, 1, 16, 256).GuessMediaType().Should().Be(MediaType.THOMSON_35_SS_DD);
        Linear(80, 1, 16, 256, 0).GuessMediaType().Should().Be(MediaType.ACORN_525_SS_DD_80);

        // 40 × 1 × 9 × 512: the Amstrad CPC's data format counts from C1, the PC from 1
        Linear(40, 1, 9, 512, 0xC1).GuessMediaType().Should().Be(MediaType.CompactFloppy);
        Linear(40, 1, 9, 512).GuessMediaType().Should().Be(MediaType.DOS_525_SS_DD_9);
        Linear(40, 1, 9, 512).GuessMediaType(FloppyDriveType.ThreeInch).Should().Be(MediaType.CompactFloppy);

        // 40 × 1 × 10 × 512: Kaypro II counts from 0, DOS extended formats from 1
        Linear(40, 1, 10, 512, 0).GuessMediaType().Should().Be(MediaType.KAYPRO_525_SS_DD);
    }

    [Test]
    public void A_Coleco_Adam_disk_is_told_from_a_PC_one_by_its_filesystem()
    {
        // 40 × 1 × 8 × 512 and 40 × 2 × 8 × 512, numbered from 1 on both machines: the PC's without a filesystem
        Linear(40, 1, 8, 512).GuessMediaType().Should().Be(MediaType.DOS_525_SS_DD_8);
        Linear(40, 2, 8, 512).GuessMediaType().Should().Be(MediaType.DOS_525_DS_DD_8);

        Linear(40, 1, 8, 512).GuessMediaType(FloppyDriveType.FiveAndQuarterInch, [FloppyPlatform.Coleco]).
                              Should().
                              Be(MediaType.ADAM_525_SS_DD);

        Linear(40, 2, 8, 512).GuessMediaType(platforms: [FloppyPlatform.Coleco]).
                              Should().
                              Be(MediaType.ADAM_525_DS_DD);

        Linear(40, 1, 8, 512).GuessMediaType(platforms: [FloppyPlatform.IbmPc]).
                              Should().
                              Be(MediaType.DOS_525_SS_DD_8);

        MediaType.ADAM_525_SS_DD.Platform().Should().Be(FloppyPlatform.Coleco);
        Geometry.GetGeometry(MediaType.ADAM_525_DS_DD).heads.Should().Be(2);
    }

    /// <summary>A disk of one sector a track, as decoded: its encoding, size and ID by track</summary>
    static FloppyLayout OneSectorDisk(ushort cylinders, byte heads, Func<ushort, byte, FloppyEncoding> encoding,
                                      Func<ushort, byte, int> size, Func<ushort, byte, ushort> idCylinder,
                                      FloppySectorFlags flags)
    {
        FloppyLayout layout = new();

        for(ushort track = 0; track < cylinders; track++)
        {
            for(byte head = 0; head < heads; head++)
            {
                layout.AddTrack(new FloppyTrackInfo
                {
                    Head     = head,
                    Track    = track,
                    Encoding = encoding(track, head)
                });

                layout.AddSector(head, track, 0, new FloppySectorInfo
                {
                    IdCylinder = idCylinder(track, head),
                    IdHead     = head,
                    IdSector   = 1,
                    IdSizeCode = 5,
                    Flags      = flags | FloppySectorFlags.NoSizeCode,
                    Status     = SectorStatus.Dumped
                }, new byte[size(track, head)]);
            }
        }

        layout.Complete();

        return layout;
    }

    [Test]
    public void E_mu_disks_are_known_by_their_geometry()
    {
        // Emulator I: 35 tracks of one side, the ID holding the track
        OneSectorDisk(35, 1, static (_, _) => FloppyEncoding.EmuFm, static (_, _) => 3584, static (t, _) => t,
                      FloppySectorFlags.None).
            GuessMediaType().
            Should().
            Be(MediaType.EMU_525_SS_SD);

        // Emulator II and SP-1200: 80 tracks of two sides, the ID holding 2 × cylinder + head; the drive tells them
        FloppyLayout emulatorII = OneSectorDisk(80, 2, static (_, _) => FloppyEncoding.EmuFm, static (_, _) => 3584,
                                                static (t, h) => (ushort)(t * 2 + h), FloppySectorFlags.None);

        emulatorII.GuessMediaType().Should().Be(MediaType.EMU_525_DS_SD);
        emulatorII.GuessMediaType(FloppyDriveType.ThreeAndHalfInch).Should().Be(MediaType.EMU_35_DS_SD);
        emulatorII.UserSectors.Should().Be(160);

        MediaType.EMU_35_DS_SD.Platform().Should().Be(FloppyPlatform.Emu);
    }

    [Test]
    public void Arburg_disks_are_known_by_their_encoding_and_block_size()
    {
        OneSectorDisk(80, 2, static (_, _) => FloppyEncoding.ArburgData, static (_, _) => 2560, static (t, _) => t,
                      FloppySectorFlags.NoIdField).
            GuessMediaType().
            Should().
            Be(MediaType.ARBURG_DATA);

        // They are 3.5" disks
        OneSectorDisk(80, 2, static (_, _) => FloppyEncoding.ArburgData, static (_, _) => 2560, static (t, _) => t,
                      FloppySectorFlags.NoIdField).
            GuessMediaType(FloppyDriveType.ThreeAndHalfInch).
            Should().
            Be(MediaType.ARBURG_DATA);

        OneSectorDisk(80, 2, static (_, _) => FloppyEncoding.ArburgData, static (_, _) => 2560, static (t, _) => t,
                      FloppySectorFlags.NoIdField).
            GuessMediaType(FloppyDriveType.FiveAndQuarterInch).
            Should().
            Be(MediaType.Unknown);

        // Side 0 of cylinders 0 to 9 of a system disk holds data blocks
        OneSectorDisk(80, 2,
                      static (t, h) => t < 10 && h == 0 ? FloppyEncoding.ArburgData : FloppyEncoding.ArburgSys,
                      static (t, h) => t < 10 && h == 0 ? 2560 : 3840, static (t, _) => t,
                      FloppySectorFlags.NoIdField).
            GuessMediaType().
            Should().
            Be(MediaType.ARBURG_SYSTEM);

        MediaType.ARBURG_SYSTEM.Platform().Should().Be(FloppyPlatform.Arburg);
    }

    [Test]
    public void Names_of_one_media_type_share_its_description()
    {
        // .NET may name a value by any of its names, and which one changes as members are added: every name of a
        // value must describe it the same, or the description shown changes with unrelated additions
        string[] differing = typeof(MediaType).GetFields(BindingFlags.Public | BindingFlags.Static)
                                              .GroupBy(static f => f.GetValue(null))
                                              .Where(static g => g.Count() > 1)
                                              .Where(static g => g.Select(static f => f.GetCustomAttribute<
                                                                                    System.ComponentModel.
                                                                                    DescriptionAttribute>()
                                                                                ?.Description)
                                                                  .Distinct()
                                                                  .Count() >
                                                                 1)
                                              .Select(static g => string.Join(", ", g.Select(static f => f.Name)))
                                              .ToArray();

        differing.Should().BeEmpty();
    }
}