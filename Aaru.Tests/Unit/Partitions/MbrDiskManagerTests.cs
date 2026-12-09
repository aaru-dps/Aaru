// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : MbrDiskManagerTests.cs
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
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.Filters;
using Aaru.Images;
using FluentAssertions;
using NUnit.Framework;
using Mbr = Aaru.Partitions.MBR;
using PartitionsLocalization = Aaru.Partitions.Localization;

namespace Aaru.Tests.Unit.Partitions;

/// <summary>Checks the decoding of the Ontrack Disk Manager and EZ-Drive extensions to the MBR</summary>
[TestFixture]
[Category("Unit")]
public class MbrDiskManagerTests
{
    [SetUp]
    public void SetUp() => _directory = Directory.CreateTempSubdirectory("aaru-mbr-dm-").FullName;

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, true);

    const int   SECTOR_SIZE      = 512;
    const ulong DISK_SECTORS     = 8192;
    const ulong DDO_OFFSET       = 63;
    const ulong FAT_LBA          = 63;
    const ulong FAT_SECTORS      = 2000;
    const ulong EXTENDED_LBA     = 3000;
    const ulong EXTENDED_SECTORS = 4000;
    const ulong LOGICAL_OFFSET   = 63;
    const ulong LOGICAL_SECTORS  = 1000;
    const int   PARTITION_TABLE  = 0x1BE;
    const int   DM_SIGNATURE     = 0xFC;
    string      _directory;

    static void WriteEntry(byte[] sector, int offset, byte status, byte type, ulong start, ulong length)
    {
        sector[offset]     = status;
        sector[offset + 1] = 1;
        sector[offset + 2] = 1;
        sector[offset + 3] = 0;
        sector[offset + 4] = type;
        sector[offset + 5] = 0xFE;
        sector[offset + 6] = 0xFF;
        sector[offset + 7] = 0xFF;
        BinaryPrimitives.WriteUInt32LittleEndian(sector.AsSpan(offset + 8),  (uint)start);
        BinaryPrimitives.WriteUInt32LittleEndian(sector.AsSpan(offset + 12), (uint)length);
    }

    static void WriteSignature(byte[] sector)
    {
        sector[510] = 0x55;
        sector[511] = 0xAA;
    }

    /// <summary>Builds a MBR with a FAT partition and an extended partition holding one logical partition</summary>
    static void WriteRealMbr(byte[] disk, ulong mbrSector)
    {
        var mbr = new byte[SECTOR_SIZE];
        WriteEntry(mbr, PARTITION_TABLE,      0x80, 0x06, FAT_LBA,      FAT_SECTORS);
        WriteEntry(mbr, PARTITION_TABLE + 16, 0x00, 0x05, EXTENDED_LBA, EXTENDED_SECTORS);
        WriteSignature(mbr);
        mbr.CopyTo(disk, (int)mbrSector * SECTOR_SIZE);

        var ebr = new byte[SECTOR_SIZE];
        WriteEntry(ebr, PARTITION_TABLE, 0x00, 0x06, LOGICAL_OFFSET, LOGICAL_SECTORS);
        WriteSignature(ebr);
        ebr.CopyTo(disk, (int)(mbrSector + EXTENDED_LBA) * SECTOR_SIZE);
    }

    string WriteDisk(byte[] disk)
    {
        string path = Path.Combine(_directory, "disk.img");
        File.WriteAllBytes(path, disk);

        return path;
    }

    static byte[] BuildOverlayMbr(byte type)
    {
        var mbr = new byte[SECTOR_SIZE];
        WriteEntry(mbr, PARTITION_TABLE, 0x80, type, 1, DISK_SECTORS - 1);
        WriteSignature(mbr);

        return mbr;
    }

    static List<Partition> GetPartitions(string path)
    {
        ZZZNoFilter filter = new();
        filter.Open(path).Should().Be(ErrorNumber.NoError);

        ZZZRawImage image = new();
        image.Open(filter).Should().Be(ErrorNumber.NoError);

        new Mbr().GetInformation(image, out List<Partition> partitions, 0).Should().BeTrue();

        return partitions;
    }

    [Test]
    public void FollowsDynamicDriveOverlay()
    {
        var disk = new byte[DISK_SECTORS * SECTOR_SIZE];
        BuildOverlayMbr(0x54).CopyTo(disk, 0);
        WriteRealMbr(disk, DDO_OFFSET);

        List<Partition> partitions = GetPartitions(WriteDisk(disk));

        partitions.Should().HaveCount(2);

        partitions[0].Type.Should().Be("0x06");
        partitions[0].Start.Should().Be(DDO_OFFSET + FAT_LBA);
        partitions[0].Length.Should().Be(FAT_SECTORS);
        partitions[0].Offset.Should().Be((DDO_OFFSET + FAT_LBA) * SECTOR_SIZE);
        partitions[0].Description.Should().Contain(PartitionsLocalization.Partition_is_bootable);

        partitions[1].Start.Should().Be(DDO_OFFSET + EXTENDED_LBA + LOGICAL_OFFSET);
        partitions[1].Length.Should().Be(LOGICAL_SECTORS);

        partitions.Should()
                  .OnlyContain(static p => p.Description.Contains(PartitionsLocalization
                                                              .Partition_is_behind_Disk_Manager_overlay));

        partitions.Select(static p => p.Sequence).Should().Equal(0UL, 1UL);
    }

    [Test]
    public void KeepsOverlayPartitionWithoutRealMbr()
    {
        var disk = new byte[DISK_SECTORS * SECTOR_SIZE];
        BuildOverlayMbr(0x54).CopyTo(disk, 0);

        List<Partition> partitions = GetPartitions(WriteDisk(disk));

        partitions.Should().ContainSingle();
        partitions[0].Type.Should().Be("0x54");
        partitions[0].Description.Should().NotContain(PartitionsLocalization.Partition_is_behind_Disk_Manager_overlay);
    }

    [Test]
    public void FollowsEzDrive()
    {
        var disk = new byte[DISK_SECTORS * SECTOR_SIZE];
        BuildOverlayMbr(0x55).CopyTo(disk, 0);
        WriteRealMbr(disk, 0);

        // The real MBR goes to sector 1, partitions stay where they are
        Array.Copy(disk, 0, disk, SECTOR_SIZE, SECTOR_SIZE);
        BuildOverlayMbr(0x55).CopyTo(disk, 0);

        List<Partition> partitions = GetPartitions(WriteDisk(disk));

        partitions.Should().HaveCount(2);
        partitions[0].Type.Should().Be("0x06");
        partitions[0].Start.Should().Be(FAT_LBA);
        partitions[1].Start.Should().Be(EXTENDED_LBA + LOGICAL_OFFSET);

        partitions.Should()
                  .OnlyContain(static p => p.Description.Contains(PartitionsLocalization
                                                              .Partition_table_relocated_by_EZ_Drive));
    }

    [Test]
    public void ReadsDiskManagerEntriesInOrder()
    {
        var disk = new byte[DISK_SECTORS * SECTOR_SIZE];
        var mbr  = new byte[SECTOR_SIZE];

        WriteEntry(mbr, PARTITION_TABLE,      0x80, 0x06, 63,   1000);
        WriteEntry(mbr, PARTITION_TABLE + 16, 0x00, 0x06, 1063, 1000);

        // Entries 5, 6 and 16 grow backwards from the partition table
        WriteEntry(mbr, PARTITION_TABLE - 16, 0x00, 0x06, 2063, 1000);
        WriteEntry(mbr, PARTITION_TABLE - 32, 0x00, 0x06, 3063, 1000);
        WriteEntry(mbr, 0xFE,                 0x00, 0x06, 4063, 1000);

        mbr[DM_SIGNATURE]     = 0xAA;
        mbr[DM_SIGNATURE + 1] = 0x55;
        WriteSignature(mbr);
        mbr.CopyTo(disk, 0);

        List<Partition> partitions = GetPartitions(WriteDisk(disk));

        partitions.Select(static p => p.Start).Should().Equal(63UL, 1063UL, 2063UL, 3063UL, 4063UL);
        partitions.Select(static p => p.Sequence).Should().Equal(0UL, 1UL, 2UL, 3UL, 4UL);
    }
}