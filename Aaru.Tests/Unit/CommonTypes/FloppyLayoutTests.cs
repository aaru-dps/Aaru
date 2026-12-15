using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.CommonTypes;

[TestFixture]
[Category("Unit")]
public class FloppyLayoutTests
{
    static FloppyMapping Mapping(ulong firstLba, FloppyMappingRegion region, ushort firstCylinder, ushort lastCylinder,
                                 byte  firstHead, byte lastHead, ushort sectorsPerTrack, ushort firstSectorId,
                                 uint  sectorSize = 512, byte sizeCode = 2) => new()
    {
        FirstLba        = firstLba,
        Region          = region,
        FirstCylinder   = firstCylinder,
        LastCylinder    = lastCylinder,
        FirstHead       = firstHead,
        LastHead        = lastHead,
        SectorsPerTrack = sectorsPerTrack,
        FirstSectorId   = firstSectorId,
        SectorSize      = sectorSize,
        SizeCode        = sizeCode
    };

    static FloppySectorInfo Sector(ushort cylinder, byte head, ushort id, byte sizeCode = 2,
                                   FloppySectorFlags flags = FloppySectorFlags.None,
                                   SectorStatus status = SectorStatus.Dumped) => new()
    {
        IdCylinder = cylinder,
        IdHead     = head,
        IdSector   = id,
        IdSizeCode = sizeCode,
        Flags      = flags,
        Status     = status
    };

    static byte[] Pattern(int length, byte seed)
    {
        byte[] data = new byte[length];

        for(int i = 0; i < length; i++) data[i] = (byte)(seed + i * 7);

        return data;
    }

    /// <summary>DOS 360K with a formatted cylinder 40 in the overflow area, as libaaruformat's tests</summary>
    static readonly FloppyMapping[] Dos360 =
    [
        Mapping(0, FloppyMappingRegion.User, 0, 39, 0, 1, 9, 1), Mapping(0, FloppyMappingRegion.Overflow, 40, 40, 0, 1, 9, 1)
    ];

    /// <summary>The protected track of the design: sectors 1 to 9 with a repeated 5, a sector 0xF7, a deleted sector, an ID with no data and data with no ID</summary>
    static FloppyLayout ProtectedTrack(out List<byte[]> contents)
    {
        var layout = new FloppyLayout();
        layout.SetMappings(Dos360);
        layout.AddTrack(new FloppyTrackInfo
        {
            Head         = 0,
            Track        = 5,
            Encoding     = FloppyEncoding.Mfm,
            Flags        = FloppyTrackFlags.Complete,
            DataRateKbps = 250
        });

        var written = new List<byte[]>();

        void Add(FloppySectorInfo sector, byte seed, bool hasData = true)
        {
            byte[] data = hasData ? Pattern(512, seed) : null;
            written.Add(data);
            layout.AddSector(0, 5, 0, sector, data);
        }

        for(ushort r = 1; r <= 5; r++) Add(Sector(5, 0, r), (byte)r);

        Add(Sector(5, 0, 5, 2, FloppySectorFlags.DataCrcError, SectorStatus.Errored), 0x55);
        Add(Sector(5, 0, 6), 6);
        Add(Sector(5, 0, 7), 7);
        Add(Sector(5, 0, 0xF7, 6, FloppySectorFlags.DataCrcError, SectorStatus.Errored), 0xF7);
        Add(Sector(5, 0, 8, 2, FloppySectorFlags.DeletedMark), 8);
        Add(Sector(5, 0, 9, 2, FloppySectorFlags.NoDataField, SectorStatus.NotDumped), 9, false);
        Add(Sector(0, 0, 0, 2, FloppySectorFlags.NoIdField | FloppySectorFlags.IdMismatch), 0x99);

        layout.Complete();
        contents = written;

        return layout;
    }

    [Test]
    public void StructuresHaveLibaaruformatLayout()
    {
        Marshal.SizeOf<FloppyMapping>().Should().Be(32);
        Marshal.SizeOf<FloppyTrackInfo>().Should().Be(24);
        Marshal.SizeOf<FloppySectorInfo>().Should().Be(48);
        Marshal.OffsetOf<FloppyMapping>(nameof(FloppyMapping.Region)).ToInt32().Should().Be(22);
        Marshal.OffsetOf<FloppyMapping>(nameof(FloppyMapping.Flags)).ToInt32().Should().Be(26);
        Marshal.OffsetOf<FloppyMapping>(nameof(FloppyMapping.StreamBytes)).ToInt32().Should().Be(28);
        Marshal.SizeOf(Enum.GetUnderlyingType(typeof(FloppyMappingFlags))).Should().Be(2);
        Marshal.OffsetOf<FloppyTrackInfo>(nameof(FloppyTrackInfo.Encoding)).ToInt32().Should().Be(8);
        Marshal.OffsetOf<FloppySectorInfo>(nameof(FloppySectorInfo.IdCylinder)).ToInt32().Should().Be(28);
        Marshal.OffsetOf<FloppySectorInfo>(nameof(FloppySectorInfo.Status)).ToInt32().Should().Be(39);
        Marshal.OffsetOf<FloppySectorInfo>(nameof(FloppySectorInfo.AddressKind)).ToInt32().Should().Be(40);
    }

    [Test]
    public void ProtectedTrackGetsTheAddressesOfLibaaruformat()
    {
        FloppyLayout layout = ProtectedTrack(out List<byte[]> contents);

        layout.UserSectors.Should().Be(720);
        layout.OverflowSectors.Should().Be(20);

        layout.GetFloppyTrackLayout(0, 5, 0, out FloppyTrackInfo info, out FloppySectorInfo[] sectors).
               Should().
               Be(ErrorNumber.NoError);

        info.Flags.Should().Be(FloppyTrackFlags.Complete);
        info.SectorCount.Should().Be(12);

        (ulong address, FloppyAddressKind kind, uint twin, SectorStatus status)[] expected =
        [
            (90, FloppyAddressKind.User, 0, SectorStatus.Dumped), (91, FloppyAddressKind.User, 0, SectorStatus.Dumped),
            (92, FloppyAddressKind.User, 0, SectorStatus.Dumped), (93, FloppyAddressKind.User, 0, SectorStatus.Dumped),
            (94, FloppyAddressKind.User, 0, SectorStatus.Dumped), (94, FloppyAddressKind.User, 1, SectorStatus.Errored),
            (95, FloppyAddressKind.User, 0, SectorStatus.Dumped), (96, FloppyAddressKind.User, 0, SectorStatus.Dumped),
            (738, FloppyAddressKind.Overflow, 0, SectorStatus.Errored),
            (97, FloppyAddressKind.User, 0, SectorStatus.Dumped), (0, FloppyAddressKind.None, 0, SectorStatus.NotDumped),
            (739, FloppyAddressKind.Overflow, 0, SectorStatus.Dumped)
        ];

        for(int i = 0; i < expected.Length; i++)
        {
            sectors[i].SectorAddress.Should().Be(expected[i].address, "slot {0}", i);
            sectors[i].AddressKind.Should().Be(expected[i].kind, "slot {0}", i);
            sectors[i].TwinIndex.Should().Be(expected[i].twin, "slot {0}", i);
            sectors[i].Status.Should().Be(expected[i].status, "slot {0}", i);
        }

        // By address: twin #0 first, the repeat as twin #1, the ID with no data not dumped
        layout.ReadSector(94, false, out byte[] first, out _).Should().Be(ErrorNumber.NoError);
        first.Should().Equal(contents[4]);
        layout.GetSectorTwinCount(94, false, out uint count).Should().Be(ErrorNumber.NoError);
        count.Should().Be(2);
        layout.ReadSectorTwin(94, false, 1, out byte[] second, out SectorStatus status).Should().Be(ErrorNumber.NoError);
        second.Should().Equal(contents[5]);
        status.Should().Be(SectorStatus.Errored);
        layout.ReadSector(98, false, out byte[] missing, out status).Should().Be(ErrorNumber.NoError);
        status.Should().Be(SectorStatus.NotDumped);
        missing.Should().HaveCount(512).And.OnlyContain(static b => b == 0);
        layout.ReadSector(738, false, out byte[] protection, out _).Should().Be(ErrorNumber.NoError);
        protection.Should().Equal(contents[8]);
        layout.ReadSector(740, false, out _, out _).Should().Be(ErrorNumber.OutOfRange);

        layout.GetTwinSectors(out List<TwinSectorInfo> twins).Should().Be(ErrorNumber.NoError);
        twins.Should().ContainSingle().Which.sectorAddress.Should().Be(94);

        // By slot and by track
        layout.FindFloppySector(0, 5, 0, 5, 1, out uint slot).Should().Be(ErrorNumber.NoError);
        slot.Should().Be(5);
        layout.FindFloppySector(0, 5, 0, 5, 2, out _).Should().Be(ErrorNumber.SectorNotFound);
        layout.ReadFloppySector(0, 5, 0, 10, out _, out FloppySectorInfo noData).Should().Be(ErrorNumber.NoData);
        noData.Flags.Should().Be(FloppySectorFlags.NoDataField);
        layout.FloppyAddressToSlot(94, false, 1, out uint head, out ushort track, out _, out slot).
               Should().
               Be(ErrorNumber.NoError);
        (head, track, slot).Should().Be((0u, (ushort)5, 5u));

        layout.ReadFloppyTrack(0, 5, 0, out byte[] trackData, out FloppySectorInfo[] trackSectors).
               Should().
               Be(ErrorNumber.NoError);

        trackData.Should().HaveCount(11 * 512);

        for(int i = 0; i < trackSectors.Length; i++)
        {
            if(contents[i] == null)
            {
                trackSectors[i].Length.Should().Be(0);

                continue;
            }

            trackData.Skip((int)trackSectors[i].Offset).Take((int)trackSectors[i].Length).Should().Equal(contents[i]);
        }
    }

    [Test]
    public void ZonedMappingsAndGeneratedOrder()
    {
        var layout = new FloppyLayout();

        layout.SetMappings([
            Mapping(0, FloppyMappingRegion.User, 0, 15, 0, 0, 12, 0),
            Mapping(192, FloppyMappingRegion.User, 16, 31, 0, 0, 11, 0),
            Mapping(368, FloppyMappingRegion.User, 32, 47, 0, 0, 10, 0),
            Mapping(528, FloppyMappingRegion.User, 48, 63, 0, 0, 9, 0),
            Mapping(672, FloppyMappingRegion.User, 64, 79, 0, 0, 8, 0)
        ]);

        // Track 17 with a 2:1 interleave
        ushort[] order = [0, 6, 1, 7, 2, 8, 3, 9, 4, 10, 5];

        foreach(ushort id in order) layout.AddSector(0, 17, 0, Sector(17, 0, id), Pattern(512, (byte)id));

        layout.Complete();

        layout.UserSectors.Should().Be(800);
        layout.Geometry.Should().Be(((ushort)80, (byte)1, (ushort)12));
        layout.GetFloppyTrackLayout(0, 17, 0, out FloppyTrackInfo info, out FloppySectorInfo[] sectors);
        info.Flags.Should().HaveFlag(FloppyTrackFlags.Mapped);

        for(int i = 0; i < order.Length; i++) sectors[i].SectorAddress.Should().Be(192u + 11u + order[i]);
    }

    [Test]
    public void InfersExtraCylindersAsOverflow()
    {
        var tracks = new List<(FloppyTrackInfo track, FloppySectorInfo[] sectors)>();

        for(ushort cylinder = 0; cylinder < 84; cylinder++)
        for(byte head = 0; head < 2; head++)
        {
            FloppySectorInfo[] sectors = Enumerable.Range(1, 18).
                                                    Select(r => Sector(cylinder, head, (ushort)r) with
                                                    {
                                                        Length = 512
                                                    }).
                                                    ToArray();

            tracks.Add((new FloppyTrackInfo
            {
                Head  = head,
                Track = cylinder
            }, sectors));
        }

        FloppyMapping[] mappings = FloppyLayout.InferMappings(tracks, out _, out _);

        mappings.Should().HaveCount(2);
        // Rule 5.4: 84 cylinders of 18 sectors, no known layout, are a 1.494 MB disk (83 cylinders) formatted past its end
        mappings[0].Should().Be(Mapping(0, FloppyMappingRegion.User, 0, 82, 0, 1, 18, 1));
        mappings[1].Should().Be(Mapping(0, FloppyMappingRegion.Overflow, 83, 83, 0, 1, 18, 1));
    }

    /// <summary>Tracks of the given cylinders, heads and sectors of 512 bytes, with their data</summary>
    static List<(FloppyTrackInfo track, FloppySectorInfo[] sectors, byte[][] data)> Disk(
        ushort cylinders, byte heads, ushort sectors, Func<ushort, byte, ushort, byte[]> data = null)
    {
        var tracks = new List<(FloppyTrackInfo track, FloppySectorInfo[] sectors, byte[][] data)>();

        for(ushort cylinder = 0; cylinder < cylinders; cylinder++)
        for(byte head = 0; head < heads; head++)
        {
            ushort[] ids = Enumerable.Range(1, sectors).Select(static r => (ushort)r).ToArray();

            tracks.Add((new FloppyTrackInfo
            {
                Head  = head,
                Track = cylinder
            }, ids.Select(r => Sector(cylinder, head, r)).ToArray(),
                ids.Select(r => data?.Invoke(cylinder, head, r) ?? Pattern(512, (byte)(cylinder + head + r))).
                    ToArray()));
        }

        return tracks;
    }

    [Test]
    public void InfersTheGeometryAFatFilesystemSays()
    {
        // Rule 5.1: 84 cylinders of 18 sectors whose FAT filesystem says 2880 or 3024 sectors
        foreach((ushort total, ushort userCylinders) in new (ushort total, ushort userCylinders)[]
                {
                    (2880, 80), (3024, 84)
                })
        {
            byte[] Boot(ushort cylinder, byte head, ushort id)
            {
                if(cylinder != 0 || head != 0 || id != 1) return null;

                var boot = new byte[512];
                boot[0] = 0xEB;
                BitConverter.GetBytes((ushort)512).CopyTo(boot, 11);
                BitConverter.GetBytes(total).CopyTo(boot, 19);
                boot[21] = 0xF0;
                BitConverter.GetBytes((ushort)18).CopyTo(boot, 24);
                BitConverter.GetBytes((ushort)2).CopyTo(boot, 26);

                return boot;
            }

            FloppyMapping[] mappings = FloppyMappingInference.Infer(Disk(84, 2, 18, Boot), out _, out _);

            mappings[0].Should().Be(Mapping(0, FloppyMappingRegion.User, 0, (ushort)(userCylinders - 1), 0, 1, 18, 1));
            mappings.Should().HaveCount(userCylinders == 84 ? 1 : 2);
        }
    }

    [Test]
    public void InfersKnownExtendedLayouts()
    {
        // Rule 5.2: 1.743 MB, 83 cylinders of 21 sectors, has no tracks past its geometry
        FloppyMapping[] mappings = FloppyMappingInference.Infer(Disk(83, 2, 21), out _, out _);

        mappings.Should().HaveCount(1);
        mappings[0].Should().Be(Mapping(0, FloppyMappingRegion.User, 0, 82, 0, 1, 21, 1));
    }

    [Test]
    public void InfersTheLayoutOfADiskImagedWithoutItsLastCylinder()
    {
        // Rule 5.3: 81 cylinders of 20 sectors are a 1.64 MB disk (82 cylinders) without its last one
        FloppyMapping[] mappings = FloppyMappingInference.Infer(Disk(81, 2, 20), out _, out _);

        mappings.Should().HaveCount(1);
        mappings[0].Should().Be(Mapping(0, FloppyMappingRegion.User, 0, 81, 0, 1, 20, 1));
    }

    [Test]
    public void InfersASingleSideFromASideReadTwice()
    {
        // Rule 2: a single-sided disk read on both heads, side 1 with side 0's IDs and data
        List<(FloppyTrackInfo track, FloppySectorInfo[] sectors, byte[][] data)> tracks =
            Disk(80, 2, 9, static (cylinder, _, id) => Pattern(512, (byte)(cylinder + id)));

        for(int i = 0; i < tracks.Count; i++)
        {
            if(tracks[i].track.Head == 0) continue;

            tracks[i] = (tracks[i].track, tracks[i].sectors.Select(static s => s with
                                                                    {
                                                                        IdHead = 0
                                                                    }).
                                                            ToArray(), tracks[i].data);
        }

        FloppyMapping[] mappings = FloppyMappingInference.Infer(tracks, out _, out _);

        mappings.Should().HaveCount(1);
        mappings[0].Should().Be(Mapping(0, FloppyMappingRegion.User, 0, 79, 0, 0, 9, 1));
    }

    [Test]
    public void InfersTracksNumberedFromOne()
    {
        // Rule 1: a Commodore disk, 35 tracks of 17 sectors from 0, whose IDs number the tracks from 1
        List<(FloppyTrackInfo track, FloppySectorInfo[] sectors, byte[][] data)> tracks = [];

        for(ushort track = 0; track < 35; track++)
        {
            ushort[] ids = Enumerable.Range(0, 17).Select(static r => (ushort)r).ToArray();

            tracks.Add((new FloppyTrackInfo
            {
                Track = track
            }, ids.Select(r => Sector((ushort)(track + 1), 0, r, 1)).ToArray(),
                ids.Select(r => Pattern(256, (byte)(track + r))).ToArray()));
        }

        FloppyMapping[] mappings = FloppyMappingInference.Infer(tracks, out _, out _);

        mappings.Should().HaveCount(1);
        mappings[0].Flags.Should().Be(FloppyMappingFlags.IdCylinderFromOne);
        mappings[0].FirstCylinder.Should().Be(0);
        mappings[0].LastCylinder.Should().Be(34);
        mappings[0].SectorsPerTrack.Should().Be(17);
        mappings[0].FirstSectorId.Should().Be(0);
        FloppyLayout.MappingIdCylinder(mappings[0], 4, 0).Should().Be(5);
    }

    [Test]
    public void RefusesUndefinedMappingFlags()
    {
        // The flags are 16 bits: those of the high byte are not defined
        FloppyMapping mapping = Mapping(0, FloppyMappingRegion.User, 0, 39, 0, 1, 9, 1);
        FloppyLayout.ValidateMappings([mapping], out _, out _, out _).Should().BeTrue();

        mapping.Flags = (FloppyMappingFlags)0x0100;
        FloppyLayout.ValidateMappings([mapping], out _, out _, out _).Should().BeFalse();
    }

    [Test]
    public void MapsIdCylinderIsTrack()
    {
        // An E-mu Emulator II disk: one sector a track, its ID cylinder the logical track number 2 × cylinder + head; a
        // sector whose ID gives the physical cylinder, as an Emulator I's, is not covered
        FloppyMapping mapping = Mapping(0, FloppyMappingRegion.User, 0, 79, 0, 1, 1, 1, 3584, 5);
        mapping.Flags = FloppyMappingFlags.IdCylinderIsTrack;

        var layout = new FloppyLayout();
        layout.SetMappings([mapping]);
        layout.AddSector(1, 40, 0, Sector(81, 1, 1, 5), Pattern(3584, 81));
        layout.AddSector(1, 40, 0, Sector(40, 1, 1, 5), Pattern(3584, 40));
        layout.Complete();

        FloppyLayout.MappingIdCylinder(mapping, 40, 1).Should().Be(81);
        layout.UserSectors.Should().Be(160);
        layout.GetFloppyTrackLayout(1, 40, 0, out _, out FloppySectorInfo[] sectors);
        sectors[0].AddressKind.Should().Be(FloppyAddressKind.User);
        sectors[0].SectorAddress.Should().Be(81);
        sectors[1].AddressKind.Should().Be(FloppyAddressKind.Overflow);
    }

    [Test]
    public void MapsSectorsWithNoIdField()
    {
        // A NoIdFields mapping covers the sectors with no ID field, by their order on the track, and none with one
        FloppyMapping mapping = Mapping(0, FloppyMappingRegion.User, 0, 79, 0, 0, 1, 1, 2560, 5);
        mapping.Flags = FloppyMappingFlags.NoIdFields;

        var layout = new FloppyLayout();
        layout.SetMappings([mapping]);
        layout.AddSector(0, 9, 0, Sector(9, 0, 1, 5), Pattern(2560, 1));
        layout.AddSector(0, 9, 0, Sector(9, 0, 1, 5, FloppySectorFlags.NoIdField), Pattern(2560, 2));
        layout.AddSector(0, 9, 0, Sector(9, 0, 1, 5, FloppySectorFlags.NoIdField), Pattern(2560, 3));
        layout.AddSector(0, 10, 0, Sector(10, 0, 1, 5, FloppySectorFlags.NoIdField), Pattern(2560, 4));
        layout.Complete();

        layout.UserSectors.Should().Be(80);
        layout.GetFloppyTrackLayout(0, 9, 0, out FloppyTrackInfo info, out FloppySectorInfo[] sectors);
        sectors[0].AddressKind.Should().Be(FloppyAddressKind.Overflow);
        sectors[1].AddressKind.Should().Be(FloppyAddressKind.User);
        sectors[1].SectorAddress.Should().Be(9);
        sectors[2].AddressKind.Should().Be(FloppyAddressKind.Overflow);
        info.Flags.Should().NotHaveFlag(FloppyTrackFlags.Mapped);

        layout.GetFloppyTrackLayout(0, 10, 0, out info, out _);
        info.Flags.Should().HaveFlag(FloppyTrackFlags.Mapped);

        layout.ReadSector(10, false, out byte[] data, out _);
        data.Should().Equal(Pattern(2560, 4));

        // Its sectors have no ID to check
        mapping.Flags |= FloppyMappingFlags.AnyIdHead;
        FloppyLayout.ValidateMappings([mapping], out _, out _, out _).Should().BeFalse();
    }

    /// <summary>
    ///     An Arburg disk: 80 cylinders of two heads, one block a track with no ID field; a system disk has 2560-byte data
    ///     blocks on head 0 of cylinders 0 to 9 and 3840-byte system blocks everywhere else
    /// </summary>
    static FloppyLayout ArburgDisk(bool system)
    {
        var layout = new FloppyLayout();

        for(ushort track = 0; track < 80; track++)
        {
            for(byte head = 0; head < 2; head++)
            {
                int size = system && (track >= 10 || head == 1) ? 3840 : 2560;

                layout.AddSector(head, track, 0,
                                 Sector(track, head, 1, 5,
                                        FloppySectorFlags.NoIdField | FloppySectorFlags.NoSizeCode),
                                 Pattern(size, (byte)(track * 2 + head)));
            }
        }

        layout.Complete();

        return layout;
    }

    [Test]
    public void InfersSectorsWithNoIdField()
    {
        // An Arburg data disk: one mapping, side 0 then side 1, as HxC's raw images
        FloppyLayout layout = ArburgDisk(false);

        layout.FloppyMappings.Should().HaveCount(1);
        layout.FloppyMappings[0].Flags.Should().Be(FloppyMappingFlags.NoIdFields);
        layout.FloppyMappings[0].Order.Should().Be(FloppyTrackOrder.SidesSequential);
        layout.FloppyMappings[0].LastCylinder.Should().Be(79);
        layout.FloppyMappings[0].LastHead.Should().Be(1);
        layout.FloppyMappings[0].SectorSize.Should().Be(2560);
        layout.UserSectors.Should().Be(160);
        layout.OverflowSectors.Should().Be(0);

        layout.ReadSector(81, false, out byte[] data, out _);
        data.Should().Equal(Pattern(2560, 1 * 2 + 1));
    }

    [Test]
    public void InfersSidesWithNoIdFieldOfDifferentSizes()
    {
        // An Arburg system disk: head 0 in two runs, then head 1, three mappings
        FloppyLayout layout = ArburgDisk(true);

        layout.FloppyMappings.Should().HaveCount(3);

        layout.FloppyMappings.Select(static m => (m.FirstLba, m.FirstCylinder, m.LastCylinder, m.FirstHead, m.LastHead,
                                                  m.SectorSize)).
               Should().
               Equal((0UL, (ushort)0, (ushort)9, (byte)0, (byte)0, 2560u),
                     (10UL, (ushort)10, (ushort)79, (byte)0, (byte)0, 3840u),
                     (80UL, (ushort)0, (ushort)79, (byte)1, (byte)1, 3840u));

        layout.UserSectors.Should().Be(160);
        layout.OverflowSectors.Should().Be(0);

        layout.ReadSector(9, false, out byte[] data, out _);
        data.Should().Equal(Pattern(2560, 9 * 2));
        layout.ReadSector(80, false, out data, out _);
        data.Should().Equal(Pattern(3840, 1));
        layout.ReadSector(159, false, out data, out _);
        data.Should().Equal(Pattern(3840, unchecked((byte)(79 * 2 + 1))));
    }

    [Test]
    public void InfersLogicalTrackNumbers()
    {
        // An E-mu Emulator II disk: 80 cylinders of two heads, one 3584-byte sector a track, whose ID cylinder is the
        // logical track number 2 × cylinder + head
        var layout = new FloppyLayout();

        for(ushort track = 0; track < 80; track++)
        {
            for(byte head = 0; head < 2; head++)
            {
                var logical = (ushort)(track * 2 + head);

                layout.AddSector(head, track, 0, Sector(logical, head, 1, 5, FloppySectorFlags.NoSizeCode),
                                 Pattern(3584, (byte)logical));
            }
        }

        layout.Complete();

        layout.FloppyMappings.Should().HaveCount(1);
        layout.FloppyMappings[0].Flags.Should().Be(FloppyMappingFlags.IdCylinderIsTrack);
        layout.FloppyMappings[0].LastCylinder.Should().Be(79);
        layout.FloppyMappings[0].LastHead.Should().Be(1);
        layout.FloppyMappings[0].SectorSize.Should().Be(3584);
        layout.UserSectors.Should().Be(160);
        layout.OverflowSectors.Should().Be(0);

        layout.ReadSector(81, false, out byte[] data, out _);
        data.Should().Equal(Pattern(3584, 81));
    }

    [Test]
    public void InfersPhysicalTrackNumbersOfEmulatorI()
    {
        // An E-mu Emulator I disk: 35 tracks of one head, one 3584-byte sector a track, whose ID cylinder is the track;
        // read on both sides, its second side repeats the first, and only the first is mapped
        var layout = new FloppyLayout();

        for(ushort track = 0; track < 35; track++)
        {
            for(byte head = 0; head < 2; head++)
            {
                layout.AddTrack(new FloppyTrackInfo
                {
                    Head     = head,
                    Track    = track,
                    Encoding = FloppyEncoding.EmuFm
                });

                layout.AddSector(head, track, 0, Sector(track, head, 1, 5, FloppySectorFlags.NoSizeCode),
                                 Pattern(3584, (byte)track));
            }
        }

        // Read in an 80-track drive: the tracks past the disk's are unformatted, with no encoding
        for(ushort track = 35; track < 80; track++)
        {
            for(byte head = 0; head < 2; head++)
            {
                layout.AddTrack(new FloppyTrackInfo
                {
                    Head  = head,
                    Track = track
                });
            }
        }

        layout.Complete();

        layout.FloppyMappings.Should().HaveCount(1);
        layout.FloppyMappings[0].Flags.Should().Be(FloppyMappingFlags.None);
        layout.FloppyMappings[0].LastCylinder.Should().Be(34);
        layout.FloppyMappings[0].LastHead.Should().Be(0);
        layout.FloppyMappings[0].SectorSize.Should().Be(3584);
        layout.UserSectors.Should().Be(35);
        layout.OverflowSectors.Should().Be(35);
        layout.GuessMediaType().Should().Be(MediaType.EMU_525_SS_SD);

        layout.GetFloppyTrackLayout(1, 7, 0, out _, out FloppySectorInfo[] sectors);
        sectors[0].AddressKind.Should().Be(FloppyAddressKind.Overflow);
    }

    [Test]
    public void KeepsRepeatedSidesOfOtherDisks()
    {
        // The same disk in another encoding keeps both sides: dropping a repeated side is E-mu Emulator I's alone
        List<(FloppyTrackInfo track, FloppySectorInfo[] sectors, byte[][] data)> tracks = [];

        for(ushort track = 0; track < 35; track++)
        {
            for(byte head = 0; head < 2; head++)
            {
                tracks.Add((new FloppyTrackInfo
                {
                    Head     = head,
                    Track    = track,
                    Encoding = FloppyEncoding.Fm
                }, [Sector(track, head, 1, 5, FloppySectorFlags.NoSizeCode)], [Pattern(3584, (byte)track)]));
            }
        }

        FloppyMapping[] mappings = FloppyMappingInference.Infer(tracks, out _, out _);

        mappings.Should().HaveCount(1);
        mappings[0].LastHead.Should().Be(1);
    }

    [Test]
    public void InfersZonesThroughTracksWithSectorsMissing()
    {
        // Rule 4: a CPC system disk (40 tracks of 9 sectors from 65) whose last track lacks its last sector
        List<(FloppyTrackInfo track, FloppySectorInfo[] sectors, byte[][] data)> tracks = [];

        for(ushort cylinder = 0; cylinder < 40; cylinder++)
        {
            ushort[] ids = Enumerable.Range(65, cylinder == 39 ? 8 : 9).Select(static r => (ushort)r).ToArray();

            tracks.Add((new FloppyTrackInfo
            {
                Track = cylinder
            }, ids.Select(r => Sector(cylinder, 0, r)).ToArray(), null));
        }

        FloppyMapping[] mappings = FloppyMappingInference.Infer(tracks, out _, out _);

        mappings.Should().HaveCount(1);
        mappings[0].Should().Be(Mapping(0, FloppyMappingRegion.User, 0, 39, 0, 0, 9, 65));
    }

    [Test]
    public void InfersZonesThroughRunsOfTracksMissingTheirFirstSector()
    {
        // Rule 4: a CoCo disk (35 tracks of 18 sectors of 256 bytes from 1) imaged without sector 1 of tracks 1 to 13
        // and 20 to 34
        var tracks = new List<(FloppyTrackInfo track, FloppySectorInfo[] sectors)>();

        for(ushort cylinder = 0; cylinder < 35; cylinder++)
        {
            int first = cylinder is >= 1 and <= 13 or >= 20 ? 2 : 1;

            tracks.Add((new FloppyTrackInfo
            {
                Track = cylinder
            }, Enumerable.Range(first, 19 - first).Select(r => Sector(cylinder, 0, (ushort)r, 1)).ToArray()));
        }

        FloppyMapping[] mappings = FloppyLayout.InferMappings(tracks, out _, out _);

        mappings.Should().HaveCount(1);
        mappings[0].Should().Be(Mapping(0, FloppyMappingRegion.User, 0, 34, 0, 0, 18, 1, 256, 1));
    }

    /// <summary>A 720K disk with the given tracks changed: (cylinder, head) to its sector IDs</summary>
    static List<(FloppyTrackInfo track, FloppySectorInfo[] sectors)> Dos720(
        Dictionary<(ushort cylinder, byte head), ushort[]> odd)
    {
        var tracks = new List<(FloppyTrackInfo track, FloppySectorInfo[] sectors)>();

        for(ushort cylinder = 0; cylinder < 80; cylinder++)
        for(byte head = 0; head < 2; head++)
        {
            ushort[] ids = odd.TryGetValue((cylinder, head), out ushort[] changed)
                               ? changed
                               : [1, 2, 3, 4, 5, 6, 7, 8, 9];

            tracks.Add((new FloppyTrackInfo
            {
                Head  = head,
                Track = cylinder
            }, ids.Select(r => Sector(cylinder, head, r)).ToArray()));
        }

        return tracks;
    }

    [Test]
    public void InfersOneZoneThroughOddTracks()
    {
        // Rule 4: a track on one side lacking the last sector, the first one, or all but one; the first cylinder
        // lacking a sector on one side; and a track with an extra sector
        Dictionary<(ushort cylinder, byte head), ushort[]>[] disks =
        [
            new()
            {
                [(20, 0)] = [1, 2, 3, 4, 5, 6, 7, 8]
            },
            new()
            {
                [(20, 1)] = [1]
            },
            new()
            {
                [(0, 1)] = [1, 2, 3, 4, 5, 6, 7, 8]
            },
            new()
            {
                [(0, 0)] = [1, 2, 3, 4, 6, 7, 8, 9]
            },
            new()
            {
                [(33, 0)] = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10]
            },
            new()
            {
                [(33, 0)] = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10],
                [(33, 1)] = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10]
            },
            new()
            {
                [(79, 1)] = [1, 2, 3]
            }
        ];

        foreach(Dictionary<(ushort cylinder, byte head), ushort[]> disk in disks)
        {
            FloppyMapping[] mappings = FloppyLayout.InferMappings(Dos720(disk), out _, out _);

            mappings.Should().HaveCount(1, "tracks {0}", string.Join(", ", disk.Keys));
            mappings[0].Should().Be(Mapping(0, FloppyMappingRegion.User, 0, 79, 0, 1, 9, 1));
        }
    }

    [Test]
    public void LeavesOutSectorsWithAnIdFarPastTheOthers()
    {
        // Rule 3: a sector with a far ID on every track, the same one or a different one on each, or on some tracks
        // only, is not part of the geometry
        var same    = new Dictionary<(ushort cylinder, byte head), ushort[]>();
        var varying = new Dictionary<(ushort cylinder, byte head), ushort[]>();
        var some    = new Dictionary<(ushort cylinder, byte head), ushort[]>();

        for(ushort cylinder = 0; cylinder < 80; cylinder++)
        for(byte head = 0; head < 2; head++)
        {
            same[(cylinder, head)]    = [116, 1, 2, 3, 4, 5, 6, 7, 8, 9];
            varying[(cylinder, head)] = [1, 2, 3, 4, 5, 6, 7, 8, 9, (ushort)(60 + cylinder + head)];

            if(cylinder is >= 5 and < 30 || cylinder == 40) some[(cylinder, head)] = [116, 1, 2, 3, 4, 5, 6, 7, 8, 9];
        }

        foreach(Dictionary<(ushort cylinder, byte head), ushort[]> disk in new[]
                {
                    same, varying, some
                })
        {
            FloppyMapping[] mappings = FloppyLayout.InferMappings(Dos720(disk), out _, out _);

            mappings.Should().HaveCount(1);
            mappings[0].Should().Be(Mapping(0, FloppyMappingRegion.User, 0, 79, 0, 1, 9, 1));
        }

        // A gap that is not far is part of the format: sectors 1 to 4 and 9
        var gap = new Dictionary<(ushort cylinder, byte head), ushort[]>();

        for(ushort cylinder = 0; cylinder < 80; cylinder++)
        for(byte head = 0; head < 2; head++)
            gap[(cylinder, head)] = [1, 2, 3, 4, 9];

        FloppyMapping[] holes = FloppyLayout.InferMappings(Dos720(gap), out IReadOnlyDictionary<byte, ushort[]> tables, out _);

        holes.Should().HaveCount(1);
        holes[0].SectorsPerTrack.Should().Be(5);
        tables.Should().HaveCount(1);
    }

    [Test]
    public void InfersADiskImagedOneTrackOff()
    {
        // Rule 1: an 8" disk of 77 cylinders of 26 sectors of 128 bytes imaged one track off: track 0 is cylinder 0 read
        // again, tracks 1 to 77 are cylinders 0 to 76, and tracks 78 and 79 are cylinder 76 read again
        var tracks = new List<(FloppyTrackInfo track, FloppySectorInfo[] sectors)>();

        for(ushort track = 0; track < 80; track++)
        {
            var cylinder = (ushort)Math.Clamp(track - 1, 0, 76);

            tracks.Add((new FloppyTrackInfo
            {
                Track = track
            }, Enumerable.Range(1, 26).Select(r => Sector(cylinder, 0, (ushort)r, 0)).ToArray()));
        }

        FloppyMapping[] mappings = FloppyLayout.InferMappings(tracks, out _, out _);

        mappings.Should().HaveCount(1);

        mappings[0].Should().Be(Mapping(0, FloppyMappingRegion.User, 1, 77, 0, 0, 26, 1, 128, 0) with
        {
            Flags = FloppyMappingFlags.AnyIdCylinder
        });
    }

    [Test]
    public void InfersTrailingTracksOfAnotherGeometryAsOverflow()
    {
        // Rule 6: 77 cylinders of 8 sectors of 1024 bytes, then a cylinder of 26 sectors of 256 bytes
        var tracks = new List<(FloppyTrackInfo track, FloppySectorInfo[] sectors)>();

        for(ushort cylinder = 0; cylinder < 78; cylinder++)
        for(byte head = 0; head < 2; head++)
        {
            bool extra = cylinder == 77;

            tracks.Add((new FloppyTrackInfo
            {
                Head  = head,
                Track = cylinder
            }, Enumerable.Range(1, extra ? 26 : 8).
                          Select(r => Sector(cylinder, head, (ushort)r, extra ? (byte)1 : (byte)3)).
                          ToArray()));
        }

        FloppyMapping[] mappings = FloppyLayout.InferMappings(tracks, out _, out _);

        mappings.Should().HaveCount(2);
        mappings[0].Should().Be(Mapping(0, FloppyMappingRegion.User, 0, 76, 0, 1, 8, 1, 1024, 3));
        mappings[1].Should().Be(Mapping(0, FloppyMappingRegion.Overflow, 77, 77, 0, 1, 26, 1, 256, 1));
    }

    [Test]
    public void InfersNoOverflowForAGeometryOfMoreCylinders()
    {
        var tracks = new List<(FloppyTrackInfo track, FloppySectorInfo[] sectors)>();

        // 80 cylinders of 16 sectors of 256 bytes: not a 40 cylinder disk over-formatted
        for(ushort cylinder = 0; cylinder < 80; cylinder++)
        for(byte head = 0; head < 2; head++)
        {
            tracks.Add((new FloppyTrackInfo
            {
                Head  = head,
                Track = cylinder
            }, Enumerable.Range(1, 16).Select(r => Sector(cylinder, head, (ushort)r, 1)).ToArray()));
        }

        FloppyMapping[] mappings = FloppyLayout.InferMappings(tracks, out _, out _);

        mappings.Should().HaveCount(1);
        mappings[0].Region.Should().Be(FloppyMappingRegion.User);
        mappings[0].LastCylinder.Should().Be(79);
    }

    [Test]
    public void InfersNothingFromTracksWithGapsInTheirIds()
    {
        var tracks = new List<(FloppyTrackInfo track, FloppySectorInfo[] sectors)>();

        // An XDF disk read in part: track 0 side 0 mixes two runs of IDs, every other track has four scattered IDs
        for(ushort cylinder = 0; cylinder < 80; cylinder++)
        for(byte head = 0; head < 2; head++)
        {
            int[] ids = cylinder == 0 && head == 0
                            ? [1, 2, 129, 136, 130, 3, 131, 4, 132, 5, 133, 6, 134, 7, 135, 8]
                            : [0, 131, 130, 134];

            tracks.Add((new FloppyTrackInfo
            {
                Head  = head,
                Track = cylinder
            }, ids.Select(r => Sector(cylinder, head, (ushort)r)).ToArray()));
        }

        FloppyLayout.InferMappings(tracks, out _, out _).Should().BeEmpty();
    }

    [Test]
    public void InfersMappingsNotCheckingTheIdHead()
    {
        // Side 1 records head 0 in its IDs, as some systems do
        var layout = new FloppyLayout();

        for(ushort cylinder = 0; cylinder < 40; cylinder++)
        for(byte head = 0; head < 2; head++)
        for(ushort id = 1; id <= 9; id++)
            layout.AddSector(head, cylinder, 0, Sector(cylinder, 0, id), Pattern(512, (byte)(cylinder + head * 64 + id)));

        layout.Complete();

        layout.FloppyMappings.Should().HaveCount(1);
        layout.FloppyMappings[0].Flags.Should().Be(FloppyMappingFlags.AnyIdHead);
        layout.UserSectors.Should().Be(720);
        layout.OverflowSectors.Should().Be(0);

        layout.ReadSector((3 * 2 + 1) * 9 + 4, false, out byte[] data, out _);
        data.Should().Equal(Pattern(512, 3 + 64 + 5));
    }

    [Test]
    public void InfersDoubleSteppedMappings()
    {
        // A 40-track disk read in an 80-track drive: physical track 2k holds cylinder k, the tracks between are blank
        var layout = new FloppyLayout();

        for(ushort track = 0; track < 80; track++)
        {
            layout.AddTrack(new FloppyTrackInfo
            {
                Track = track
            });

            if(track % 2 != 0) continue;

            for(ushort id = 1; id <= 8; id++)
            {
                layout.AddSector(0, track, 0, Sector((ushort)(track / 2), 0, id),
                                 Pattern(512, (byte)(track / 2 + id)));
            }
        }

        layout.Complete();

        layout.FloppyMappings.Should().HaveCount(1);
        layout.FloppyMappings[0].Flags.Should().Be(FloppyMappingFlags.DoubleStep);
        layout.FloppyMappings[0].FirstCylinder.Should().Be(0);
        layout.FloppyMappings[0].LastCylinder.Should().Be(78);
        layout.UserSectors.Should().Be(320);
        layout.OverflowSectors.Should().Be(0);
        layout.Geometry.Should().Be(((ushort)40, (byte)1, (ushort)8));

        layout.ReadSector(7 * 8 + 4, false, out byte[] data, out _);
        data.Should().Equal(Pattern(512, 7 + 5));

        layout.GetFloppyTrackLayout(0, 14, 0, out FloppyTrackInfo info, out _);
        info.Flags.Should().HaveFlag(FloppyTrackFlags.Mapped);
    }

    [Test]
    public void InfersDoubleSteppedTracksNumberedFromOne()
    {
        // A Commodore disk read in an 80-track drive: physical track 2k holds track k + 1 of the disk, 17 sectors
        // from 0
        var layout = new FloppyLayout();

        for(ushort track = 0; track < 70; track++)
        {
            layout.AddTrack(new FloppyTrackInfo
            {
                Track = track
            });

            if(track % 2 != 0) continue;

            for(ushort id = 0; id < 17; id++)
            {
                layout.AddSector(0, track, 0, Sector((ushort)(track / 2 + 1), 0, id, 1),
                                 Pattern(256, (byte)(track / 2 + id)));
            }
        }

        layout.Complete();

        layout.FloppyMappings.Should().HaveCount(1);

        layout.FloppyMappings[0].
               Flags.Should().
               Be(FloppyMappingFlags.DoubleStep | FloppyMappingFlags.IdCylinderFromOne);

        layout.FloppyMappings[0].FirstCylinder.Should().Be(0);
        layout.FloppyMappings[0].LastCylinder.Should().Be(68);
        layout.UserSectors.Should().Be(35 * 17);
        FloppyLayout.MappingIdCylinder(layout.FloppyMappings[0], 8, 0).Should().Be(5);

        layout.ReadSector(4 * 17 + 3, false, out byte[] data, out _);
        data.Should().Equal(Pattern(256, 4 + 3));
    }

    [Test]
    public void DoubleSteppedMappingsCoverEveryOtherTrack()
    {
        FloppyMapping stepped = Mapping(0, FloppyMappingRegion.User, 0, 78, 0, 0, 8, 1) with
        {
            Flags = FloppyMappingFlags.DoubleStep
        };

        FloppyMapping between = Mapping(0, FloppyMappingRegion.Overflow, 1, 79, 0, 0, 8, 1) with
        {
            Flags = FloppyMappingFlags.DoubleStep
        };

        FloppyLayout.MappingSectors(stepped).Should().Be(320);
        FloppyLayout.MappingAddress(stepped, null, 0, 14, 3, out ulong address).Should().BeTrue();
        address.Should().Be(7 * 8 + 2);
        FloppyLayout.MappingAddress(stepped, null, 0, 15, 3, out _).Should().BeFalse();

        FloppyLayout.ValidateMappings([stepped, between], out ulong userEnd, out ulong overflowEnd, out _).
                     Should().
                     BeTrue();

        userEnd.Should().Be(320);
        overflowEnd.Should().Be(320);

        FloppyLayout.ValidateMappings([stepped with { LastCylinder = 79 }], out _, out _, out _).Should().BeFalse();

        FloppyLayout.ValidateMappings([stepped, between with { Flags = FloppyMappingFlags.None }], out _, out _,
                                      out _).
                     Should().
                     BeFalse();
    }

    [Test]
    public void InfersSkewTablesWithHolesForGapsInTheIds()
    {
        // Five sectors of 1024 bytes with IDs 1 to 4 and 9
        ushort[] ids    = [1, 2, 3, 4, 9];
        var      layout = new FloppyLayout();

        for(ushort cylinder = 0; cylinder < 80; cylinder++)
        for(byte head = 0; head < 2; head++)
            foreach(ushort id in ids)
                layout.AddSector(head, cylinder, 0, Sector(cylinder, head, id, 3), Pattern(1024, (byte)(cylinder + id)));

        layout.Complete();

        layout.FloppyMappings.Should().HaveCount(1);
        layout.FloppyMappings[0].SectorsPerTrack.Should().Be(5);
        layout.FloppyMappings[0].SkewTable.Should().Be(1);

        const ushort hole = FloppyLayout.SKEW_NO_SECTOR;
        layout.FloppySkewTables[1].Should().Equal(0, 1, 2, 3, hole, hole, hole, hole, 4);
        layout.UserSectors.Should().Be(800);
        layout.OverflowSectors.Should().Be(0);

        layout.ReadSector(10 * 2 * 5 + 4, false, out byte[] data, out _);
        data.Should().Equal(Pattern(1024, 10 + 9));
    }

    [Test]
    public void InfersPerHeadZonesWhenHeadsDisagree()
    {
        var tracks = new List<(FloppyTrackInfo track, FloppySectorInfo[] sectors)>();

        // 2M: track 0 side 0 with 19 sectors of 512 bytes, every other track 11 of 1024 bytes
        for(ushort cylinder = 0; cylinder < 82; cylinder++)
        for(byte head = 0; head < 2; head++)
        {
            bool small = cylinder == 0 && head == 0;

            FloppySectorInfo[] sectors = Enumerable.Range(1, small ? 19 : 11).
                                                    Select(r => Sector(cylinder, head, (ushort)r, (byte)(small ? 2 : 3))
                                                        with
                                                        {
                                                            Length = small ? 512u : 1024u
                                                        }).
                                                    ToArray();

            tracks.Add((new FloppyTrackInfo
            {
                Head  = head,
                Track = cylinder
            }, sectors));
        }

        FloppyMapping[] mappings = FloppyLayout.InferMappings(tracks, out _, out _);

        mappings.Should().HaveCount(3);
        mappings[0].Should().Be(Mapping(0, FloppyMappingRegion.User, 0, 0, 0, 0, 19, 1));
        mappings[1].Should().Be(Mapping(19, FloppyMappingRegion.User, 0, 0, 1, 1, 11, 1, 1024, 3));
        mappings[2].Should().Be(Mapping(30, FloppyMappingRegion.User, 1, 81, 0, 1, 11, 1, 1024, 3));
        FloppyLayout.ValidateMappings(mappings, out ulong userEnd, out _, out _).Should().BeTrue();
        userEnd.Should().Be(30 + 81 * 2 * 11);
    }

    [Test]
    public void InvalidMappingsAreRefused()
    {
        var layout = new FloppyLayout();

        Action overlap = () => layout.SetMappings([
            Mapping(0, FloppyMappingRegion.User, 0, 39, 0, 1, 9, 1),
            Mapping(720, FloppyMappingRegion.User, 39, 40, 0, 1, 9, 1)
        ]);

        overlap.Should().Throw<ArgumentException>();

        FloppyLayout.ValidateMappings([
                         Mapping(0, FloppyMappingRegion.User, 0, 39, 0, 1, 9, 1),
                         Mapping(721, FloppyMappingRegion.User, 40, 41, 0, 1, 9, 1)
                     ], out _, out _, out _).
                     Should().
                     BeFalse("a gap between the runs");

        FloppyLayout.ValidateMappings([Mapping(0, FloppyMappingRegion.User, 0, 0, 0, 0, 10, 65530)], out _, out _,
                                      out _).
                     Should().
                     BeFalse("the last sector ID past 65535");
    }

    [Test]
    public void LinearImageKeepsItsAddresses()
    {
        var layout = new FloppyLayout();

        // DOS 720K, with sector 20 not stored
        layout.AddLinearImage(80, 2, 9, 1, 512, FloppyEncoding.Mfm, 250, a => a == 20 ? null : Pattern(512, (byte)a));
        layout.Complete();

        layout.UserSectors.Should().Be(1440);
        layout.OverflowSectors.Should().Be(0);
        layout.Geometry.Should().Be(((ushort)80, (byte)2, (ushort)9));
        layout.SectorSize.Should().Be(512);

        layout.ReadSector(1439, false, out byte[] last, out SectorStatus status).Should().Be(ErrorNumber.NoError);
        last.Should().Equal(Pattern(512, 1439 & 0xFF));
        status.Should().Be(SectorStatus.Dumped);

        layout.ReadSector(20, false, out byte[] missing, out status).Should().Be(ErrorNumber.NoError);
        status.Should().Be(SectorStatus.NotDumped);
        missing.Should().HaveCount(512);

        layout.GetFloppyTrackLayout(1, 1, 0, out FloppyTrackInfo info, out FloppySectorInfo[] sectors);
        info.Flags.Should().Be(FloppyTrackFlags.Complete | FloppyTrackFlags.LogicalOrder | FloppyTrackFlags.Mapped);
        sectors.Select(static s => s.IdSector).Should().Equal(1, 2, 3, 4, 5, 6, 7, 8, 9);
        sectors[0].SectorAddress.Should().Be(3 * 9);
    }

    [Test]
    public void InterleaveAndSkewGivePhysicalOrder()
    {
        FloppyLayout.PhysicalOrder(9, 1, 0).Should().Equal(0, 1, 2, 3, 4, 5, 6, 7, 8);
        FloppyLayout.PhysicalOrder(9, 2, 0).Should().Equal(0, 5, 1, 6, 2, 7, 3, 8, 4);
        FloppyLayout.PhysicalOrder(9, 1, 2).Should().Equal(7, 8, 0, 1, 2, 3, 4, 5, 6);

        var layout = new FloppyLayout();
        layout.AddLinearImage(2, 1, 9, 1, 512, FloppyEncoding.Mfm, 250, a => Pattern(512, (byte)a), 2);
        layout.Complete();

        layout.GetFloppyTrackLayout(0, 1, 0, out FloppyTrackInfo info, out FloppySectorInfo[] sectors);
        info.Flags.Should().HaveFlag(FloppyTrackFlags.Complete).And.NotHaveFlag(FloppyTrackFlags.LogicalOrder);
        sectors.Select(static s => s.IdSector).Should().Equal(1, 6, 2, 7, 3, 8, 4, 9, 5);
        sectors.Select(static s => s.SectorAddress).Should().Equal(9ul, 14, 10, 15, 11, 16, 12, 17, 13);

        // Addresses still follow the IDs
        layout.ReadSector(14, false, out byte[] data, out _);
        data.Should().Equal(Pattern(512, 14));
    }

    [Test]
    public void AppleSonyZonesAndTags()
    {
        var layout = new FloppyLayout();

        layout.AddAppleSonyImage(2,
                                 a => Pattern(512, (byte)a),
                                 a => Pattern(512, (byte)a).Concat(Pattern(12, (byte)(a + 1))).ToArray(),
                                 a => Pattern(12, (byte)(a + 1)));

        layout.Complete();

        layout.UserSectors.Should().Be(1600);
        layout.FloppyMappings.Should().HaveCount(5);
        layout.FloppyMappings[1].FirstLba.Should().Be(16 * 2 * 12);

        // Cylinder 17, head 1: zone 1 (11 sectors), its third track
        layout.GetFloppyTrackLayout(1, 17, 0, out FloppyTrackInfo info, out FloppySectorInfo[] sectors);
        info.Encoding.Should().Be(FloppyEncoding.SonyGcr);
        sectors.Should().HaveCount(11);
        sectors[0].SectorAddress.Should().Be(384u + 3u * 11u);
        sectors[0].IdFormat.Should().Be(0x22);
        sectors[0].Flags.Should().Be(FloppySectorFlags.NoSizeCode);

        layout.ReadFloppySectorLong(1, 17, 0, 0, out byte[] longSector, out _).Should().Be(ErrorNumber.NoError);
        longSector.Should().HaveCount(524);
        layout.ReadSectorTag(417, false, SectorTagType.AppleSonyTag, out byte[] tag).Should().Be(ErrorNumber.NoError);
        tag.Should().Equal(Pattern(12, 418 & 0xFF));
    }

    [Test]
    public void SkewTableGivesPositions()
    {
        // Position in the track (logical sector) of each Apple II DOS 3.3 physical sector ID
        ushort[] dos33 = [0, 7, 14, 6, 13, 5, 12, 4, 11, 3, 10, 2, 9, 1, 8, 15];

        var    layout = new FloppyLayout();
        Action badTable = () => layout.SetSkewTable(1, [0, 1, 1]);
        badTable.Should().Throw<ArgumentException>();

        FloppyMapping mapping = Mapping(0, FloppyMappingRegion.User, 0, 34, 0, 0, 16, 0, 256, 1) with
        {
            SkewTable = 1
        };

        Action noTable = () => layout.SetMappings([mapping]);
        noTable.Should().Throw<ArgumentException>();

        layout.SetSkewTable(1, dos33);
        layout.SetMappings([mapping]);

        for(ushort id = 0; id < 16; id++) layout.AddSector(0, 3, 0, Sector(3, 0, id, 1), Pattern(256, (byte)id));

        layout.Complete();

        layout.GetFloppyTrackLayout(0, 3, 0, out _, out FloppySectorInfo[] sectors);

        for(ushort id = 0; id < 16; id++) sectors[id].SectorAddress.Should().Be(3u * 16u + dos33[id]);

        layout.ReadSector(3 * 16 + 7, false, out byte[] data, out _);
        data.Should().Equal(Pattern(256, 1));
        layout.FloppySkewTables[1].Should().Equal(dos33);
    }
}