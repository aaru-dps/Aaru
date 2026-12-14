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

/// <summary>
///     Mappings with a byte stream: logical sectors cut from the one big sector of each track, across tracks and zones,
///     as 2MGUI does
/// </summary>
[TestFixture]
[Category("Unit")]
public class FloppyStreamLayoutTests
{
    const int ZONE1_BYTES = 12313;
    const int ZONE2_BYTES = 6151;

    static FloppyMapping StreamMapping(ushort firstCylinder, ushort lastCylinder, byte sizeCode, ushort streamBytes) =>
        new()
        {
            FirstLba        = 0,
            Region          = FloppyMappingRegion.User,
            FirstCylinder   = firstCylinder,
            LastCylinder    = lastCylinder,
            FirstHead       = 0,
            LastHead        = 1,
            SectorsPerTrack = 1,
            FirstSectorId   = 0,
            SectorSize      = 128,
            SizeCode        = sizeCode,
            Order           = FloppyTrackOrder.Interleaved,
            SkewTable       = 1,
            Flags           = FloppyMappingFlags.Stream,
            StreamBytes     = streamBytes
        };

    /// <summary>
    ///     Cylinders 0 to 2 with 12313 bytes of a 16 KiB sector each track, then 3 and 4 with 6151 of 8 KiB
    /// </summary>
    static readonly FloppyMapping[] Zones =
    [
        StreamMapping(0, 2, 7, ZONE1_BYTES), StreamMapping(3, 4, 6, ZONE2_BYTES)
    ];

    static byte[] Random(int length, int seed)
    {
        byte[] data = new byte[length];
        new Random(seed).NextBytes(data);

        return data;
    }

    /// <summary>
    ///     A 2MGUI style disk with cylinders 0 to 4: cylinder 0 head 1's stream sector has a bad CRC, cylinder 1 head 0
    ///     has a small sector before its stream sector, and cylinder 4 head 1 was not read
    /// </summary>
    /// <param name="stream">The bytes of the stream, in order, the missing track's included</param>
    /// <param name="physical">The data of each track's stream sector</param>
    static FloppyLayout Disk(out byte[] stream, out Dictionary<(uint head, ushort track), byte[]> physical)
    {
        FloppyLayout layout = new();
        layout.SetMappings(Zones);

        List<byte> bytes = [];
        physical = [];

        for(ushort cylinder = 0; cylinder <= 4; cylinder++)
        {
            for(byte head = 0; head < 2; head++)
            {
                byte   sizeCode = cylinder < 3 ? (byte)7 : (byte)6;
                int    taken    = cylinder < 3 ? ZONE1_BYTES : ZONE2_BYTES;
                byte[] data     = Random(128 << sizeCode, cylinder * 2 + head);

                bytes.AddRange(data.Take(taken));
                physical[(head, cylinder)] = data;

                if(cylinder == 4 && head == 1) continue;

                layout.AddTrack(new FloppyTrackInfo
                {
                    Head     = head,
                    Track    = cylinder,
                    Encoding = FloppyEncoding.Mfm,
                    Flags    = FloppyTrackFlags.Complete
                });

                if(cylinder == 1 && head == 0)
                {
                    layout.AddSector(head, cylinder, 0, new FloppySectorInfo
                    {
                        IdCylinder = cylinder,
                        IdHead     = head,
                        IdSector   = 5,
                        IdSizeCode = 2,
                        Status     = SectorStatus.Dumped
                    }, Random(512, 99));
                }

                bool badCrc = cylinder == 0 && head == 1;

                layout.AddSector(head, cylinder, 0, new FloppySectorInfo
                {
                    IdCylinder = cylinder,
                    IdHead     = head,
                    IdSector   = 0,
                    IdSizeCode = sizeCode,
                    Flags      = badCrc ? FloppySectorFlags.DataCrcError : FloppySectorFlags.None,
                    Status     = badCrc ? SectorStatus.Errored : SectorStatus.Dumped
                }, data);
            }
        }

        layout.Complete();
        stream = bytes.ToArray();

        return layout;
    }

    [Test]
    public void MappingHasLibaaruformatLayout()
    {
        Marshal.SizeOf<FloppyMapping>().Should().Be(32);
        Marshal.OffsetOf<FloppyMapping>(nameof(FloppyMapping.Flags)).ToInt32().Should().Be(26);
        Marshal.OffsetOf<FloppyMapping>(nameof(FloppyMapping.StreamBytes)).ToInt32().Should().Be(28);
    }

    [Test]
    public void StreamGivesItsWholeLogicalSectors()
    {
        const ulong total = (6 * ZONE1_BYTES + 4 * ZONE2_BYTES) / 128;

        FloppyLayout.StreamAddresses(Zones).Should().Be(total);
        FloppyLayout.MappingAddresses(Zones, Zones[0]).Should().Be(total);
        FloppyLayout.MappingAddresses(Zones, Zones[1]).Should().Be(0);

        FloppyLayout.ValidateMappings(Zones, out ulong userEnd, out _, out bool hasUser).Should().BeTrue();
        userEnd.Should().Be(total);
        hasUser.Should().BeTrue();

        // The stream sectors have loose addresses after the stream's
        FloppyLayout layout = Disk(out _, out _);

        layout.UserSectors.Should().Be(total);
        layout.OverflowSectors.Should().Be(10);

        layout.GetFloppyTrackLayout(0, 0, 0, out _, out FloppySectorInfo[] sectors).Should().Be(ErrorNumber.NoError);
        sectors[0].SectorAddress.Should().Be(total);
        sectors[0].AddressKind.Should().Be(FloppyAddressKind.Overflow);
    }

    [Test]
    public void StreamSectorsCrossTracksAndZones()
    {
        FloppyLayout layout = Disk(out byte[] stream, out _);

        // Within the first track, across from head 0 to head 1 (whose sector has a bad CRC), within head 1, across
        // cylinders, and across zones
        foreach((ulong lba, SectorStatus expected) in new[]
                {
                    (0ul, SectorStatus.Dumped), (95ul, SectorStatus.Dumped), (96ul, SectorStatus.Errored),
                    (100ul, SectorStatus.Errored), (192ul, SectorStatus.Errored), (288ul, SectorStatus.Dumped),
                    (577ul, SectorStatus.Dumped), (578ul, SectorStatus.Dumped), (720ul, SectorStatus.Dumped)
                })
        {
            layout.ReadSector(lba, false, out byte[] buffer, out SectorStatus status).Should().Be(ErrorNumber.NoError);

            buffer.Should().Equal(stream.Skip((int)lba * 128).Take(128), $"LBA {lba} is its part of the stream");
            status.Should().Be(expected, $"LBA {lba} has the status of the stream sectors it is in");

            layout.ReadSectorLong(lba, false, out byte[] longBuffer, out _).Should().Be(ErrorNumber.NoError);
            longBuffer.Should().Equal(buffer);
        }

        layout.ReadSectors(0, false, 721, out byte[] all, out SectorStatus[] statuses).Should().Be(ErrorNumber.NoError);
        all.Should().Equal(stream.Take(721 * 128));
        statuses.Should().NotContain(SectorStatus.NotDumped);

        // Logical sectors have no twins, nor physical sectors of their own
        layout.ReadSectorTwin(96, false, 1, out _, out _).Should().Be(ErrorNumber.OutOfRange);
        layout.GetSectorTwinCount(96, false, out uint count).Should().Be(ErrorNumber.NoError);
        count.Should().Be(0);
    }

    [Test]
    public void StreamSectorsOfAMissingTrackAreNotDumped()
    {
        FloppyLayout layout = Disk(out _, out _);

        // The missing track starts at byte 6 * 12313 + 3 * 6151 = 92331, in LBA 721
        for(ulong lba = 721; lba < layout.UserSectors; lba++)
        {
            layout.ReadSector(lba, false, out byte[] buffer, out SectorStatus status).Should().Be(ErrorNumber.NoError);
            buffer.Should().HaveCount(128).And.OnlyContain(static b => b == 0);
            status.Should().Be(SectorStatus.NotDumped);
        }

        layout.FloppyAddressToSlot(721, false, 0, out uint head, out ushort track, out _, out _).
               Should().
               Be(ErrorNumber.NoError);

        (head, track).Should().Be((0u, (ushort)4));

        layout.FloppyAddressToSlot(722, false, 0, out _, out _, out _, out _).Should().Be(ErrorNumber.SectorNotFound);
    }

    [Test]
    public void StreamSectorsAreInTheStreamSectorOfTheirFirstByte()
    {
        FloppyLayout layout = Disk(out _, out Dictionary<(uint head, ushort track), byte[]> physical);

        // LBA 96 starts in cylinder 0 head 0, LBA 97 in head 1
        layout.FloppyAddressToSlot(96, false, 0, out uint head, out ushort track, out byte subTrack, out uint slot).
               Should().
               Be(ErrorNumber.NoError);

        (head, track, subTrack, slot).Should().Be((0u, (ushort)0, (byte)0, 0u));

        layout.FloppyAddressToSlot(97, false, 0, out head, out track, out _, out slot).Should().Be(ErrorNumber.NoError);
        (head, track, slot).Should().Be((1u, (ushort)0, 0u));

        // Cylinder 1 head 0 has another sector before the stream sector
        layout.FloppyAddressToSlot(193, false, 0, out head, out track, out _, out slot).
               Should().
               Be(ErrorNumber.NoError);

        (head, track, slot).Should().Be((0u, (ushort)1, 1u));

        // The stream sector itself reads whole
        layout.ReadFloppySector(0, 1, 0, 1, out byte[] buffer, out FloppySectorInfo info).
               Should().
               Be(ErrorNumber.NoError);

        buffer.Should().Equal(physical[(0, 1)]);
        info.IdSizeCode.Should().Be(7);
    }

    [Test]
    public void InvalidStreamMappingsAreRefused()
    {
        bool Valid(params FloppyMapping[] mappings) => FloppyLayout.ValidateMappings(mappings, out _, out _, out _);

        Valid(Zones).Should().BeTrue();
        Valid(Zones[0]).Should().BeTrue();

        // One sector per track, a stream number, at least a byte and no more than the sector has
        Valid(Zones[0] with { SectorsPerTrack = 2 }).Should().BeFalse();
        Valid(Zones[0] with { SkewTable = 0 }).Should().BeFalse();
        Valid(Zones[0] with { StreamBytes = 0 }).Should().BeFalse();
        Valid(Zones[0] with { SizeCode = 6 }).Should().BeFalse();
        Valid(Zones[0] with { Order = FloppyTrackOrder.SidesSequential }).Should().BeFalse();
        Valid(Zones[0] with { Flags = FloppyMappingFlags.Stream | FloppyMappingFlags.Pieces }).Should().BeFalse();

        // A stream sector can be of 32 KiB
        Valid(Zones[0] with { SizeCode = 8 }).Should().BeTrue();
        Valid(Zones[0] with { SizeCode = 9 }).Should().BeFalse();

        // Only stream mappings take stream bytes
        Valid(Zones[0] with { Flags = FloppyMappingFlags.None, SkewTable = 0 }).Should().BeFalse();

        // The zones of a stream: same sector size, heads and first address, cylinders apart
        Valid(Zones[0], Zones[1] with { SectorSize = 256 }).Should().BeFalse();
        Valid(Zones[0], Zones[1] with { LastHead = 0 }).Should().BeFalse();
        Valid(Zones[0], Zones[1] with { FirstLba = 1 }).Should().BeFalse();
        Valid(Zones[0], Zones[1] with { FirstCylinder = 2 }).Should().BeFalse();

        // Another stream, numbered apart, follows the first one's addresses
        FloppyMapping other = Zones[1] with
        {
            SkewTable = 2,
            FirstLba = FloppyLayout.MappingSectors(Zones[0])
        };

        Valid(Zones[0], other).Should().BeTrue();
        Valid(Zones[0], other with { FirstLba = 0 }).Should().BeFalse();

        // The stream sector's ID is covered like any other
        FloppyMapping ibm = new()
        {
            FirstLba        = 0,
            Region          = FloppyMappingRegion.Overflow,
            FirstCylinder   = 0,
            LastCylinder    = 4,
            FirstHead       = 0,
            LastHead        = 1,
            SectorsPerTrack = 2,
            FirstSectorId   = 0,
            SectorSize      = 512,
            SizeCode        = 2
        };

        Valid(Zones[0], Zones[1], ibm).Should().BeFalse();
        Valid(Zones[0], Zones[1], ibm with { FirstSectorId = 1 }).Should().BeTrue();
    }
}