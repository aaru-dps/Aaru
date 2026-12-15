// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : EOS.cs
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
using System.IO;
using Aaru.Checksums;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Core;
using FluentAssertions;
using NUnit.Framework;
using FileSystemInfo = Aaru.CommonTypes.Structs.FileSystemInfo;

namespace Aaru.Tests.Filesystems;

/// <summary>Coleco Adam disks with the Elementary Operating System filesystem</summary>
[TestFixture]
public class Eos() : ReadOnlyFilesystemTest("eos")
{
    /// <summary>DSKA0162 of the Gotek set (ADAMAKER Adam), decoded from its HFE</summary>
    const string DSKA0162 = "DSKA0162.aaruf";

    public override string      DataFolder => Path.Combine(Consts.TestFilesRoot, "Filesystems", "EOS");
    public override IFilesystem Plugin     => new Aaru.Filesystems.EOS();
    public override bool        Partitions => false;

    public override FileSystemTest[] Tests =>
    [
        new()
        {
            TestFile    = DSKA0162,
            MediaType   = MediaType.ADAM_525_SS_DD,
            Sectors     = 320,
            SectorSize  = 512,
            Clusters    = 160,
            ClusterSize = 1024,
            VolumeName  = "FIRST DIR",
            Bootable    = true
        },
        new()
        {
            TestFile    = "Addictus (1989)(Reedy Software).dsk",
            MediaType   = MediaType.DOS_525_SS_DD_8,
            Sectors     = 320,
            SectorSize  = 512,
            Clusters    = 255,
            ClusterSize = 1024,
            VolumeName  = "ADDICTUS",
            Bootable    = true
        },
        new()
        {
            TestFile    = "SmartBasic v1.2 (1983)(Coleco - LMI).dsk",
            MediaType   = MediaType.DOS_525_SS_DD_8,
            Sectors     = 320,
            SectorSize  = 512,
            Clusters    = 160,
            ClusterSize = 1024,
            VolumeName  = "1st.DIR-UK",
            Bootable    = true
        },
        new()
        {
            TestFile    = "SmartLOGO (1984)(LOGO Computer Systems).dsk",
            MediaType   = MediaType.DOS_525_SS_DD_8,
            Sectors     = 320,
            SectorSize  = 512,
            Clusters    = 255,
            ClusterSize = 1024,
            VolumeName  = "SMARTLOGO",
            Bootable    = true
        }
    ];

    [Test]
    public void Dska0162_files_are_listed()
    {
        IReadOnlyFilesystem filesystem = MountFilesystem(DSKA0162);

        filesystem.OpenDir("/", out IDirNode node).Should().Be(ErrorNumber.NoError);

        List<string> entries = [];

        while(filesystem.ReadDir(node, out string filename) == ErrorNumber.NoError && filename is not null)
            entries.Add(filename);

        filesystem.CloseDir(node).Should().Be(ErrorNumber.NoError);

        entries.Should().Equal("BOOT", "DIRECTORY", "DISK_MGR", "EOS");

        filesystem.Stat("/EOS", out FileEntryInfo stat).Should().Be(ErrorNumber.NoError);
        stat.Length.Should().Be(7519);
        stat.Blocks.Should().Be(8);
        stat.Inode.Should().Be(17);

        filesystem.StatFs(out FileSystemInfo statFs).Should().Be(ErrorNumber.NoError);
        statFs.FreeBlocks.Should().Be(135);
    }

    [Test]
    public void A_file_read_through_the_interleave_matches_its_data_pack_copy()
    {
        // BASICPGM is 28 blocks, the same as on the Digital Data Pack of Addictus v1.01, where blocks follow each other
        IReadOnlyFilesystem filesystem = MountFilesystem("Addictus (1989)(Reedy Software).dsk");

        filesystem.OpenFile("/BASICPGM␂", out IFileNode node).Should().Be(ErrorNumber.NoError);
        node.Length.Should().Be(28672);

        byte[] buffer = new byte[node.Length];
        filesystem.ReadFile(node, node.Length, buffer, out long read).Should().Be(ErrorNumber.NoError);
        read.Should().Be(node.Length);
        filesystem.CloseFile(node).Should().Be(ErrorNumber.NoError);

        Sha1Context.Data(buffer, out _).Should().Be("d72e468a46a88d23a6d6d5acbdbfeb63f999cc79");
    }

    IReadOnlyFilesystem MountFilesystem(string testFile)
    {
        IFilter inputFilter = PluginRegister.Singleton.GetFilter(Path.Combine(DataFolder, testFile));

        inputFilter.Should().NotBeNull();

        IMediaImage image = ImageFormat.Detect(inputFilter) as IMediaImage;
        image.Should().NotBeNull();
        image.Open(inputFilter).Should().Be(ErrorNumber.NoError);

        Partition partition = new()
        {
            Name   = "Whole device",
            Length = image.Info.Sectors,
            Size   = image.Info.Sectors * image.Info.SectorSize
        };

        IReadOnlyFilesystem filesystem = new Aaru.Filesystems.EOS();

        filesystem.Mount(image, partition, null, null, null).Should().Be(ErrorNumber.NoError);

        return filesystem;
    }
}