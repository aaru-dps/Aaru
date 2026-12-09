// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : MbrBootManagerTests.cs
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

/// <summary>Checks the decoding of the IBM Boot Manager and OS/2 LVM extensions to the MBR</summary>
[TestFixture]
[Category("Unit")]
public class MbrBootManagerTests
{
    [SetUp]
    public void SetUp() => _directory = Directory.CreateTempSubdirectory("aaru-mbr-bm-").FullName;

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, true);

    const int    SECTOR_SIZE       = 512;
    const ulong  DISK_SECTORS      = 8192;
    const ulong  BOOT_MANAGER_LBA  = 63;
    const ulong  HPFS_LBA          = 1008;
    const ulong  HPFS_SECTORS      = 2016;
    const ulong  EXTENDED_LBA      = 3024;
    const ulong  EXTENDED_SECTORS  = 5000;
    const ulong  LOGICAL_OFFSET    = 63;
    const ulong  LOGICAL_SECTORS   = 2000;
    const uint   DLAT_SIGNATURE1   = 0x424D5202;
    const uint   DLAT_SIGNATURE2   = 0x44464D50;
    const ushort THIRTY_SECONDS    = 0x021C;
    const int    EBR_ALIAS_OFFSET  = 0x18A;
    const int    PARTITION_TABLE   = 0x1BE;
    const int    DLAT_ENTRIES      = 0x3C;
    string       _directory;

    /// <summary>DLAT header and first entry of the eComStation 2.0 installation disk</summary>
    static readonly byte[] _ecs20Dlat =
    [
        0x02, 0x52, 0x4D, 0x42, 0x50, 0x4D, 0x46, 0x44, 0x6A, 0x7E, 0xCC, 0x9D, 0x87, 0xB9, 0x80, 0xB9, 0x87, 0xB9,
        0x80, 0xB9, 0x00, 0x00, 0x00, 0x00, 0x8A, 0xA2, 0x00, 0x00, 0x10, 0x00, 0x00, 0x00, 0x3F, 0x00, 0x00, 0x00,
        0x5B, 0x20, 0x44, 0x31, 0x20, 0x5D, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
        0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xC4, 0x15, 0xED, 0x91, 0xA1, 0x72, 0x51, 0x29, 0x31, 0xFB, 0x7F, 0x02,
        0x3F, 0x00, 0x00, 0x00, 0x01, 0x01, 0x43, 0x00, 0x56, 0x6F, 0x6C, 0x75, 0x6D, 0x65, 0x20, 0x32, 0x00, 0x00,
        0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x56, 0x6F, 0x6C, 0x75, 0x6D, 0x65, 0x20, 0x32
    ];

    static void WriteName(byte[] buffer, int offset, string name, int length, byte padding)
    {
        for(var i = 0; i < length; i++) buffer[offset + i] = i < name.Length ? (byte)name[i] : padding;
    }

    static void WritePartitionEntry(byte[] sector, int index, byte status, byte type, byte head, byte sectorByte,
                                    byte cylinder, ulong start, ulong length)
    {
        int offset = PARTITION_TABLE + index * 16;
        sector[offset]     = status;
        sector[offset + 1] = head;
        sector[offset + 2] = sectorByte;
        sector[offset + 3] = cylinder;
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

    static byte[] BuildDlat(ulong start, ulong length, string volume, string partition, char letter)
    {
        var sector = new byte[SECTOR_SIZE];
        BinaryPrimitives.WriteUInt32LittleEndian(sector.AsSpan(0), DLAT_SIGNATURE1);
        BinaryPrimitives.WriteUInt32LittleEndian(sector.AsSpan(4), DLAT_SIGNATURE2);
        WriteName(sector, 0x24, "[ D1 ]", 20, 0);

        BinaryPrimitives.WriteUInt32LittleEndian(sector.AsSpan(DLAT_ENTRIES + 8),  (uint)length);
        BinaryPrimitives.WriteUInt32LittleEndian(sector.AsSpan(DLAT_ENTRIES + 12), (uint)start);
        sector[DLAT_ENTRIES + 16] = 1;
        sector[DLAT_ENTRIES + 17] = 0;
        sector[DLAT_ENTRIES + 18] = (byte)letter;
        WriteName(sector, DLAT_ENTRIES + 20, volume,    20, 0);
        WriteName(sector, DLAT_ENTRIES + 40, partition, 20, 0);

        return sector;
    }

    static byte[] BuildBootManagerBootSector()
    {
        var sector = new byte[SECTOR_SIZE];
        sector[0] = 0xE9;
        sector[1] = 0x8E;
        "APJ&WN"u8.ToArray().CopyTo(sector, 3);
        sector[9] = 0x1F;
        WriteSignature(sector);

        return sector;
    }

    static byte[] BuildBootPathSector()
    {
        var sector = new byte[SECTOR_SIZE];
        BinaryPrimitives.WriteUInt16LittleEndian(sector.AsSpan(6), THIRTY_SECONDS);
        sector[9] = 1;

        // Default entry, short name only
        WriteName(sector, 0x10 + 4, "OS2", 8, 0x20);

        // Last booted entry, short and long names
        WriteName(sector, 0x10 + 5 * 12 + 4, "eCS", 8, 0x20);
        sector[0x58 + 5 * 24] = 20;
        WriteName(sector, 0x58 + 5 * 24 + 4, "eCS2", 20, 0x20);

        return sector;
    }

    static byte[] BuildAliasTable()
    {
        var table = new byte[3 * SECTOR_SIZE];

        // An entry that does not match any partition
        table[0] = 0x80;
        table[1] = 5;
        table[2] = 1;
        table[3] = 9;
        table[4] = 1;
        WriteName(table, 5, "Ghost", 8, 0x20);

        // The HPFS partition, cylinder 1, head 0, sector 1
        table[16] = 0x80;
        table[17] = 0;
        table[18] = 1;
        table[19] = 1;
        table[20] = 1;
        WriteName(table, 21, "OS/2", 8, 0x20);

        return table;
    }

    /// <summary>
    ///     Builds a disk with an IBM Boot Manager partition, a primary HPFS partition on its menu, and a logical
    ///     partition with both a Boot Manager menu name in its EBR and an OS/2 LVM DLAT
    /// </summary>
    string BuildDisk()
    {
        var disk = new byte[DISK_SECTORS * SECTOR_SIZE];

        var mbr = new byte[SECTOR_SIZE];
        WritePartitionEntry(mbr, 0, 0x80, 0x0A, 1, 1, 0, BOOT_MANAGER_LBA, 63);
        WritePartitionEntry(mbr, 1, 0x00, 0x07, 0, 1, 1, HPFS_LBA,         HPFS_SECTORS);
        WritePartitionEntry(mbr, 2, 0x00, 0x05, 0, 1, 3, EXTENDED_LBA,     EXTENDED_SECTORS);
        WriteSignature(mbr);
        mbr.CopyTo(disk, 0);

        BuildBootManagerBootSector().CopyTo(disk, (int)BOOT_MANAGER_LBA       * SECTOR_SIZE);
        BuildBootPathSector().CopyTo(disk, (int)(BOOT_MANAGER_LBA + 1)        * SECTOR_SIZE);
        BuildAliasTable().CopyTo(disk, (int)(BOOT_MANAGER_LBA     + 3)        * SECTOR_SIZE);

        var ebr = new byte[SECTOR_SIZE];
        ebr[EBR_ALIAS_OFFSET] = 1;
        WriteName(ebr, EBR_ALIAS_OFFSET + 1, "DOS", 8, 0x20);
        WritePartitionEntry(ebr, 0, 0x00, 0x06, 1, 1, 3, LOGICAL_OFFSET, LOGICAL_SECTORS);
        WriteSignature(ebr);
        ebr.CopyTo(disk, (int)EXTENDED_LBA * SECTOR_SIZE);

        BuildDlat(EXTENDED_LBA + LOGICAL_OFFSET, LOGICAL_SECTORS, "Data", "Logical", 'D')
           .CopyTo(disk, (int)(EXTENDED_LBA + 62) * SECTOR_SIZE);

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
    public void DecodesEcs20Dlat()
    {
        var sector = new byte[SECTOR_SIZE];
        _ecs20Dlat.CopyTo(sector, 0);

        Mbr.LvmData? dlat = Mbr.DecodeDlat(sector);

        dlat.Should().NotBeNull();
        dlat.Value.DiskName.Should().Be("[ D1 ]");

        Mbr.LvmEntry entry = dlat.Value.Entries[0];
        entry.PartitionStart.Should().Be(63);
        entry.PartitionSize.Should().Be(41941809);
        entry.OnMenu.Should().BeTrue();
        entry.Installable.Should().BeTrue();
        entry.DriveLetter.Should().Be('C');
        entry.VolumeName.Should().Be("Volume 2");
        entry.PartitionName.Should().Be("Volume 2");

        dlat.Value.Entries[1].PartitionStart.Should().Be(0);
    }

    [Test]
    public void RejectsSectorWithoutDlatSignature()
    {
        var sector = new byte[SECTOR_SIZE];
        _ecs20Dlat.CopyTo(sector, 0);
        sector[0] = 0x03;

        Mbr.DecodeDlat(sector).Should().BeNull();
    }

    [TestCase((byte)0x20)]
    [TestCase((byte)0x00)]
    public void DecodesEbrAlias(byte padding)
    {
        var ebr = new byte[SECTOR_SIZE];
        ebr[EBR_ALIAS_OFFSET] = 1;
        WriteName(ebr, EBR_ALIAS_OFFSET + 1, "Win 95", 8, padding);

        Mbr.DecodeEbrAlias(ebr).Should().Be("Win 95");
    }

    [Test]
    public void IgnoresEbrAliasNotOnMenu()
    {
        var ebr = new byte[SECTOR_SIZE];
        WriteName(ebr, EBR_ALIAS_OFFSET + 1, "Win 95", 8, 0x20);

        Mbr.DecodeEbrAlias(ebr).Should().BeNull();
    }

    [TestCase("--> LVM ")]
    [TestCase("--> LVM*")]
    public void IgnoresLvmPlaceholderInEbr(string placeholder)
    {
        var ebr = new byte[SECTOR_SIZE];
        ebr[EBR_ALIAS_OFFSET] = 1;
        WriteName(ebr, EBR_ALIAS_OFFSET + 1, placeholder, 8, 0x20);

        Mbr.DecodeEbrAlias(ebr).Should().BeNull();
    }

    [Test]
    public void IgnoresNonPrintableEbrAlias()
    {
        var ebr = new byte[SECTOR_SIZE];
        ebr[EBR_ALIAS_OFFSET]     = 1;
        ebr[EBR_ALIAS_OFFSET + 1] = 0xB4;
        ebr[EBR_ALIAS_OFFSET + 2] = 0x02;
        ebr[EBR_ALIAS_OFFSET + 3] = 0xCD;
        ebr[EBR_ALIAS_OFFSET + 4] = 0x13;

        Mbr.DecodeEbrAlias(ebr).Should().BeNull();
    }

    [Test]
    public void DecodesBootManager()
    {
        Mbr.BootManagerData? bm =
            Mbr.DecodeBootManager(BuildBootManagerBootSector(), BuildBootPathSector(), BuildAliasTable());

        bm.Should().NotBeNull();
        bm.Value.Version.Should().Be(0x1F);
        bm.Value.HasOptions.Should().BeTrue();
        bm.Value.Timeout.Should().Be(THIRTY_SECONDS);
        bm.Value.AdvancedMode.Should().BeTrue();
        bm.Value.DefaultEntry.Should().Be("OS2");
        bm.Value.LastBootedEntry.Should().Be("eCS2");
        bm.Value.Aliases.Should().HaveCount(2);
        bm.Value.Aliases[1].Cylinder.Should().Be(1);
        bm.Value.Aliases[1].Sector.Should().Be(1);
        bm.Value.Aliases[1].Head.Should().Be(0);
        bm.Value.Aliases[1].Name.Should().Be("OS/2");
    }

    [Test]
    public void RejectsBootManagerWithoutSignature()
    {
        byte[] bootSector = BuildBootManagerBootSector();
        bootSector[3] = (byte)'M';

        Mbr.DecodeBootManager(bootSector, BuildBootPathSector(), BuildAliasTable()).Should().BeNull();
    }

    [Test]
    public void AnnotatesPartitions()
    {
        List<Partition> partitions = GetPartitions(BuildDisk());

        partitions.Should().HaveCount(3);

        Partition bootManager = partitions[0];
        bootManager.Start.Should().Be(BOOT_MANAGER_LBA);
        bootManager.Name.Should().Be(PartitionsLocalization.IBM_Boot_Manager);

        bootManager.Description.Split('\n')
                   .Should()
                   .Contain([
                                PartitionsLocalization.Coherent_swap_OPUS_OS_2_Boot_Manager,
                                PartitionsLocalization.Partition_is_bootable,
                                string.Format(PartitionsLocalization.Boot_Manager_version_0, 0x1F),
                                string.Format(PartitionsLocalization.Boot_Manager_timeout_0_seconds, 30),
                                PartitionsLocalization.Boot_Manager_advanced_mode,
                                string.Format(PartitionsLocalization.Boot_Manager_default_entry_0, "OS2"),
                                string.Format(PartitionsLocalization.Boot_Manager_last_booted_0,   "eCS2")
                            ]);

        Partition hpfs = partitions[1];
        hpfs.Start.Should().Be(HPFS_LBA);
        hpfs.Name.Should().Be("OS/2");

        hpfs.Description.Split('\n')
            .Should()
            .Equal(PartitionsLocalization.IFS_HPFS_NTFS,
                   string.Format(PartitionsLocalization.IBM_Boot_Manager_menu_entry_0, "OS/2"));

        Partition logical = partitions[2];
        logical.Start.Should().Be(EXTENDED_LBA + LOGICAL_OFFSET);
        logical.Name.Should().Be("Data");

        logical.Description.Split('\n')
               .Should()
               .Equal(PartitionsLocalization.FAT16,
                      string.Format(PartitionsLocalization.IBM_Boot_Manager_menu_entry_0, "DOS"),
                      string.Format(PartitionsLocalization.LVM_volume_0,                  "Data"),
                      string.Format(PartitionsLocalization.LVM_partition_0,               "Logical"),
                      string.Format(PartitionsLocalization.Drive_letter_0,                'D'),
                      PartitionsLocalization.On_Boot_Manager_menu,
                      string.Format(PartitionsLocalization.LVM_disk_name_0, "[ D1 ]"));
    }

    [Test]
    public void LeavesPlainPartitionsUntouched()
    {
        var disk = new byte[DISK_SECTORS * SECTOR_SIZE];
        var mbr  = new byte[SECTOR_SIZE];
        WritePartitionEntry(mbr, 0, 0x80, 0x06, 0, 1, 1, HPFS_LBA, HPFS_SECTORS);
        WriteSignature(mbr);
        mbr.CopyTo(disk, 0);

        string path = Path.Combine(_directory, "plain.img");
        File.WriteAllBytes(path, disk);

        List<Partition> partitions = GetPartitions(path);

        partitions.Should().HaveCount(1);
        partitions[0].Name.Should().Be(PartitionsLocalization.FAT16);
        partitions[0].Description.Should().Be(PartitionsLocalization.Partition_is_bootable);
    }
}