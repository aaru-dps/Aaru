// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : MbrAapTests.cs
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
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.Filters;
using Aaru.Images;
using FluentAssertions;
using NUnit.Framework;
using Mbr = Aaru.Partitions.MBR;
using PartitionsLocalization = Aaru.Partitions.Localization;

namespace Aaru.Tests.Unit.Partitions;

/// <summary>Checks the decoding of the Advanced Active Partition (AAP) extension to the MBR</summary>
[TestFixture]
[Category("Unit")]
public class MbrAapTests
{
    [SetUp]
    public void SetUp() => _directory = Directory.CreateTempSubdirectory("aaru-mbr-aap-").FullName;

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, true);

    const int   SECTOR_SIZE     = 512;
    const ulong DISK_SECTORS    = 8192;
    const ulong FAT_LBA         = 63;
    const ulong FAT_SECTORS     = 2000;
    const ulong HIDDEN_LBA      = 4096;
    const ulong HIDDEN_SECTORS  = 1024;
    const int   AAP_SIGNATURE   = 0x1AC;
    const int   AAP_RECORD      = 0x1AE;
    const int   PARTITION_TABLE = 0x1BE;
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

    /// <summary>Builds a disk with one FAT partition and an AAP record</summary>
    string BuildDisk(bool signature, byte drive, ulong aapStart, ulong aapLength)
    {
        var disk = new byte[DISK_SECTORS * SECTOR_SIZE];
        var mbr  = new byte[SECTOR_SIZE];

        WriteEntry(mbr, PARTITION_TABLE, 0x80, 0x06, FAT_LBA, FAT_SECTORS);

        if(signature)
        {
            mbr[AAP_SIGNATURE]     = 0x78;
            mbr[AAP_SIGNATURE + 1] = 0x56;
        }

        WriteEntry(mbr, AAP_RECORD, drive, 0x00, aapStart, aapLength);

        mbr[510] = 0x55;
        mbr[511] = 0xAA;
        mbr.CopyTo(disk, 0);

        string path = Path.Combine(_directory, "disk.img");
        File.WriteAllBytes(path, disk);

        return path;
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
    public void MarksMatchingPartition()
    {
        List<Partition> partitions = GetPartitions(BuildDisk(true, 0x80, FAT_LBA, 0));

        partitions.Should().ContainSingle();
        partitions[0].Description.Should().Contain(PartitionsLocalization.Partition_is_AAP);
        partitions[0].Description.Should().Contain(PartitionsLocalization.Partition_is_bootable);
    }

    [Test]
    public void AddsUnmatchedPartitionWithSize()
    {
        List<Partition> partitions = GetPartitions(BuildDisk(true, 0x80, HIDDEN_LBA, HIDDEN_SECTORS));

        partitions.Should().HaveCount(2);
        partitions[0].Description.Should().NotContain(PartitionsLocalization.Partition_is_AAP);

        Partition aap = partitions[1];
        aap.Type.Should().Be("AAP");
        aap.Name.Should().Be(PartitionsLocalization.Advanced_Active_Partition);
        aap.Start.Should().Be(HIDDEN_LBA);
        aap.Length.Should().Be(HIDDEN_SECTORS);
        aap.Offset.Should().Be(HIDDEN_LBA     * SECTOR_SIZE);
        aap.Size.Should().Be(HIDDEN_SECTORS * SECTOR_SIZE);
        aap.Sequence.Should().Be(1);
    }

    [Test]
    public void IgnoresUnmatchedPartitionWithoutSize()
    {
        List<Partition> partitions = GetPartitions(BuildDisk(true, 0x80, HIDDEN_LBA, 0));

        partitions.Should().ContainSingle();
        partitions[0].Description.Should().NotContain(PartitionsLocalization.Partition_is_AAP);
    }

    [Test]
    public void IgnoresUnmatchedPartitionBeyondDisk()
    {
        List<Partition> partitions = GetPartitions(BuildDisk(true, 0x80, HIDDEN_LBA, DISK_SECTORS));

        partitions.Should().ContainSingle();
    }

    [Test]
    public void IgnoresOtherDrive()
    {
        List<Partition> partitions = GetPartitions(BuildDisk(true, 0x81, FAT_LBA, 0));

        partitions.Should().ContainSingle();
        partitions[0].Description.Should().NotContain(PartitionsLocalization.Partition_is_AAP);
    }

    [Test]
    public void IgnoresReservedDrive()
    {
        List<Partition> partitions = GetPartitions(BuildDisk(true, 0x7F, HIDDEN_LBA, HIDDEN_SECTORS));

        partitions.Should().ContainSingle();
    }

    [Test]
    public void IgnoresRecordWithoutSignature()
    {
        List<Partition> partitions = GetPartitions(BuildDisk(false, 0x80, HIDDEN_LBA, HIDDEN_SECTORS));

        partitions.Should().ContainSingle();
        partitions[0].Description.Should().NotContain(PartitionsLocalization.Partition_is_AAP);
    }
}