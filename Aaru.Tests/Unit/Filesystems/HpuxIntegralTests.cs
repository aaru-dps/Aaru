// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : HpuxIntegralTests.cs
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
using System.Linq;
using System.Text;
using Aaru.CommonTypes;
using Aaru.CommonTypes.AaruMetadata;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Filesystems;
using FluentAssertions;
using NUnit.Framework;
using FileAttributes = Aaru.CommonTypes.Structs.FileAttributes;
using ImageInfo = Aaru.CommonTypes.Structs.ImageInfo;
using Partition = Aaru.CommonTypes.Partition;

namespace Aaru.Tests.Unit.Filesystems;

/// <summary>The HP-UX file system of the HP Integral PC, on volumes built in memory</summary>
[TestFixture]
[Category("Unit")]
public class HpuxIntegralTests
{
    const int BLOCK      = 1024;
    const int BLOCKS     = 400;
    const int ISIZE      = 6;
    const int INODES     = (ISIZE - 2) * 16;
    const int MODIFIED   = 477048138;
    const int SUPER_TIME = 477048180;

    static readonly byte[] _small = Pattern(1500, 1);
    static readonly byte[] _big   = Pattern(300 * BLOCK + 100, 2);
    static readonly byte[] _inner = Pattern(2048, 3);
    static readonly byte[] _head  = Pattern(BLOCK, 4);
    static readonly byte[] _tail  = Pattern(10, 5);

    /// <summary>A pattern that differs in every block, to catch blocks out of place</summary>
    static byte[] Pattern(int length, int seed)
    {
        byte[] data = new byte[length];

        for(int i = 0; i < length; i++) data[i] = (byte)(i / BLOCK * 37 + i + seed);

        return data;
    }

    /// <summary>Builds a volume as the Integral PC writes it</summary>
    sealed class VolumeBuilder
    {
        public readonly byte[] Volume = new byte[BLOCKS * BLOCK];
        uint                   _next  = ISIZE;
        int                    _usedInodes;

        public uint Allocate()
        {
            return _next++;
        }

        public uint FreeBlocks => BLOCKS - _next;

        public int UsedInodes => _usedInodes;

        public void WriteInode(uint number, ushort mode, short links, uint size, uint[] addresses, int time = MODIFIED)
        {
            int offset = 2 * BLOCK + (int)(number - 1) * 64;
            BinaryPrimitives.WriteUInt16BigEndian(Volume.AsSpan(offset), mode);
            BinaryPrimitives.WriteInt16BigEndian(Volume.AsSpan(offset + 2), links);
            BinaryPrimitives.WriteUInt16BigEndian(Volume.AsSpan(offset + 4), 608);
            BinaryPrimitives.WriteUInt16BigEndian(Volume.AsSpan(offset + 6), 7);
            BinaryPrimitives.WriteUInt32BigEndian(Volume.AsSpan(offset + 8), size);

            for(int i = 0; i < addresses.Length; i++)
            {
                Volume[offset + 12 + i * 3]     = (byte)(addresses[i] >> 16);
                Volume[offset + 12 + i * 3 + 1] = (byte)(addresses[i] >> 8);
                Volume[offset + 12 + i * 3 + 2] = (byte)addresses[i];
            }

            BinaryPrimitives.WriteInt32BigEndian(Volume.AsSpan(offset + 0x34), time + 2);
            BinaryPrimitives.WriteInt32BigEndian(Volume.AsSpan(offset + 0x38), time);
            BinaryPrimitives.WriteInt32BigEndian(Volume.AsSpan(offset + 0x3C), time + 1);

            _usedInodes++;
        }

        /// <summary>Writes a file in consecutive blocks, with indirect blocks as needed</summary>
        public void WriteFile(uint number, ushort mode, short links, byte[] data)
        {
            int      count     = (data.Length + BLOCK - 1) / BLOCK;
            uint[]   blocks    = new uint[count];
            uint[]   addresses = new uint[13];

            for(int i = 0; i < count; i++)
            {
                blocks[i] = Allocate();
                Array.Copy(data, i * BLOCK, Volume, blocks[i] * BLOCK, Math.Min(BLOCK, data.Length - i * BLOCK));
            }

            for(int i = 0; i < Math.Min(10, count); i++) addresses[i] = blocks[i];

            if(count > 10)
            {
                addresses[10] = Allocate();

                for(int i = 10; i < Math.Min(count, 266); i++)
                {
                    BinaryPrimitives.WriteUInt32BigEndian(Volume.AsSpan((int)addresses[10] * BLOCK + (i - 10) * 4),
                                                          blocks[i]);
                }
            }

            if(count > 266)
            {
                addresses[11] = Allocate();
                uint single = Allocate();
                BinaryPrimitives.WriteUInt32BigEndian(Volume.AsSpan((int)addresses[11] * BLOCK), single);

                for(int i = 266; i < count; i++)
                {
                    BinaryPrimitives.WriteUInt32BigEndian(Volume.AsSpan((int)single * BLOCK + (i - 266) * 4),
                                                          blocks[i]);
                }
            }

            WriteInode(number, mode, links, (uint)data.Length, addresses);
        }

        public static byte[] Directory(params (ushort number, string name)[] entries)
        {
            byte[] data = new byte[entries.Length * 16];

            for(int i = 0; i < entries.Length; i++)
            {
                BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(i * 16), entries[i].number);
                Encoding.ASCII.GetBytes(entries[i].name).CopyTo(data, i * 16 + 2);
            }

            return data;
        }

        public void WriteSuperBlock(int freeInodes)
        {
            Span<byte> sb = Volume.AsSpan(BLOCK, BLOCK);
            BinaryPrimitives.WriteUInt32BigEndian(sb, ISIZE);
            BinaryPrimitives.WriteUInt32BigEndian(sb[4..], BLOCKS);
            BinaryPrimitives.WriteUInt32BigEndian(sb[8..], 3);
            BinaryPrimitives.WriteUInt32BigEndian(sb[0x0C..], 0);
            BinaryPrimitives.WriteUInt32BigEndian(sb[0x10..], BLOCKS - 1);
            BinaryPrimitives.WriteUInt32BigEndian(sb[0x14..], BLOCKS - 2);
            BinaryPrimitives.WriteInt32BigEndian(sb[0x398..], SUPER_TIME);
            BinaryPrimitives.WriteUInt16BigEndian(sb[0x39C..], 2);
            BinaryPrimitives.WriteUInt16BigEndian(sb[0x39E..], 500);
            BinaryPrimitives.WriteUInt32BigEndian(sb[0x3A4..], FreeBlocks);
            BinaryPrimitives.WriteUInt16BigEndian(sb[0x3A8..], (ushort)freeInodes);
            Encoding.ASCII.GetBytes("test").CopyTo(sb[0x3AA..]);
            Encoding.ASCII.GetBytes("pack").CopyTo(sb[0x3B0..]);
        }

        public void WriteVolumeHeader()
        {
            BinaryPrimitives.WriteUInt16BigEndian(Volume, 0x3000);
            Encoding.ASCII.GetBytes("label").CopyTo(Volume, 2);
            BinaryPrimitives.WriteUInt32BigEndian(Volume.AsSpan(0x08), 2);
            BinaryPrimitives.WriteUInt32BigEndian(Volume.AsSpan(0x10), 1);
            new byte[] { 0x85, 0x02, 0x12, 0x04, 0x20, 0x04 }.CopyTo(Volume, 0x24);

            Encoding.ASCII.GetBytes("HPUX").CopyTo(Volume, 0x200);
            BinaryPrimitives.WriteUInt16BigEndian(Volume.AsSpan(0x20A), 0xE942);
            BinaryPrimitives.WriteUInt32BigEndian(Volume.AsSpan(0x20C), 4);
            BinaryPrimitives.WriteUInt32BigEndian(Volume.AsSpan(0x210), BLOCKS * 4);
            BinaryPrimitives.WriteUInt16BigEndian(Volume.AsSpan(0x22A), 0xFFFF);
        }
    }

    /// <summary>Builds the test volume</summary>
    /// <param name="header">Whether to write the volume header in the boot block</param>
    static byte[] BuildVolume(bool header = true)
    {
        VolumeBuilder builder = new();

        // The bad block file
        builder.WriteInode(1, 0x8000, 0, 0, new uint[13]);

        builder.WriteFile(2, 0x41FF, 3, VolumeBuilder.Directory((2, "."), (2, ".."), (3, "small"), (4, "big"),
                                                                (0, "gone"), (5, "sub"), (6, "holey"), (7, "tty"),
                                                                (8, "pipe"), (3, "link"), (9, "stale")));

        builder.WriteFile(3, 0x81B6, 2, _small);
        builder.WriteFile(4, 0x816D, 1, _big);
        builder.WriteFile(5, 0x41FF, 2, VolumeBuilder.Directory((5, "."), (2, ".."), (10, "fourteen_chars")));
        builder.WriteFile(10, 0x81A4, 1, _inner);

        // A file with holes: data in the first and third blocks, nothing in between, and an empty single indirect
        uint first = builder.Allocate();
        uint third = builder.Allocate();
        _head.CopyTo(builder.Volume, first * BLOCK);
        _tail.CopyTo(builder.Volume, third * BLOCK);
        uint[] holey = new uint[13];
        holey[0] = first;
        holey[2] = third;
        builder.WriteInode(6, 0x81B6, 1, 2 * BLOCK + 10, holey);

        uint[] device = new uint[13];
        device[0] = 0x0C0102;
        builder.WriteInode(7, 0x2190, 1, 0, device);
        builder.WriteInode(8, 0x11B6, 1, 0, new uint[13]);

        builder.WriteSuperBlock(INODES - builder.UsedInodes);

        if(header) builder.WriteVolumeHeader();

        return builder.Volume;
    }

    static Partition WholeImage(IMediaImage image)
    {
        return new Partition
        {
            Start  = 0,
            Length = image.Info.Sectors,
            Size   = image.Info.Sectors * image.Info.SectorSize
        };
    }

    static HPUXIntegral Mounted(byte[] volume)
    {
        MemoryImage  image = new(volume);
        HPUXIntegral fs    = new();

        fs.Identify(image, WholeImage(image)).Should().BeTrue();
        fs.Mount(image, WholeImage(image), null, null, null).Should().Be(ErrorNumber.NoError);

        return fs;
    }

    static List<string> List(HPUXIntegral fs, string path)
    {
        fs.OpenDir(path, out IDirNode node).Should().Be(ErrorNumber.NoError);

        List<string> names = [];

        while(fs.ReadDir(node, out string name) == ErrorNumber.NoError && name is not null) names.Add(name);

        fs.CloseDir(node).Should().Be(ErrorNumber.NoError);

        return names;
    }

    static byte[] Read(HPUXIntegral fs, string path)
    {
        fs.OpenFile(path, out IFileNode node).Should().Be(ErrorNumber.NoError);

        byte[] buffer = new byte[node.Length];

        // Two reads, the first ending in the middle of a block
        long first = Math.Min(700, node.Length);
        fs.ReadFile(node, first, buffer, out long read).Should().Be(ErrorNumber.NoError);
        read.Should().Be(first);

        byte[] rest = new byte[node.Length - first];
        fs.ReadFile(node, rest.Length, rest, out read).Should().Be(ErrorNumber.NoError);
        read.Should().Be(rest.Length);
        rest.CopyTo(buffer, first);

        fs.CloseFile(node).Should().Be(ErrorNumber.NoError);

        return buffer;
    }

    [Test]
    public void A_volume_is_identified_and_described()
    {
        MemoryImage  image = new(BuildVolume());
        HPUXIntegral fs    = new();

        fs.Identify(image, WholeImage(image)).Should().BeTrue();
        fs.GetInformation(image, WholeImage(image), null, out string information, out FileSystem metadata);

        information.Should().Contain("label");
        information.Should().Contain("test");
        information.Should().Contain("pack");
        metadata.Type.Should().Be("hpux_integral");
        metadata.VolumeName.Should().Be("test");
        metadata.Clusters.Should().Be(BLOCKS);
        metadata.ClusterSize.Should().Be(BLOCK);
        metadata.Files.Should().Be(9, "inodes 1 to 8 and 10 are in use");
        metadata.CreationDate.Should().Be(new DateTime(1985, 2, 12, 4, 20, 4), "the BCD date of the volume header");
        metadata.ModificationDate.Should().Be(DateTimeOffset.FromUnixTimeSeconds(SUPER_TIME).UtcDateTime);
    }

    [Test]
    public void The_volume_header_is_not_needed()
    {
        MemoryImage  image = new(BuildVolume(false));
        HPUXIntegral fs    = new();

        fs.Identify(image, WholeImage(image)).Should().BeTrue();
        fs.GetInformation(image, WholeImage(image), null, out _, out FileSystem metadata);

        metadata.CreationDate.Should().BeNull();
        metadata.VolumeName.Should().Be("test");
    }

    [Test]
    public void Other_volumes_are_not_identified()
    {
        HPUXIntegral fs = new();

        MemoryImage empty = new(new byte[BLOCKS * BLOCK]);
        fs.Identify(empty, WholeImage(empty)).Should().BeFalse();

        // A System V superblock, with 16-bit s_isize and s_nfree
        byte[] sysv = BuildVolume();
        BinaryPrimitives.WriteUInt16BigEndian(sysv.AsSpan(BLOCK), ISIZE);
        BinaryPrimitives.WriteUInt32BigEndian(sysv.AsSpan(BLOCK + 2), BLOCKS);
        BinaryPrimitives.WriteUInt16BigEndian(sysv.AsSpan(BLOCK + 6), 3);
        fs.Identify(new MemoryImage(sysv), WholeImage(new MemoryImage(sysv))).Should().BeFalse();

        // System V magic
        byte[] magic = BuildVolume();
        BinaryPrimitives.WriteUInt32BigEndian(magic.AsSpan(BLOCK + 0x3F8), 0xFD187E20);
        fs.Identify(new MemoryImage(magic), WholeImage(new MemoryImage(magic))).Should().BeFalse();

        // Root inode is not a directory
        byte[] noRoot = BuildVolume();
        BinaryPrimitives.WriteUInt16BigEndian(noRoot.AsSpan(2 * BLOCK + 64), 0x81B6);
        fs.Identify(new MemoryImage(noRoot), WholeImage(new MemoryImage(noRoot))).Should().BeFalse();

        // Root directory does not start with "." and ".."
        byte[] noDots = BuildVolume();
        uint   root   = (uint)(noDots[2 * BLOCK + 64 + 12] << 16 | noDots[2 * BLOCK + 64 + 13] << 8 |
                               noDots[2 * BLOCK + 64 + 14]);
        noDots[root * BLOCK + 2] = (byte)'x';
        fs.Identify(new MemoryImage(noDots), WholeImage(new MemoryImage(noDots))).Should().BeFalse();

        // Bigger than the partition
        byte[] shortVolume = BuildVolume()[..(200 * BLOCK)];
        fs.Identify(new MemoryImage(shortVolume), WholeImage(new MemoryImage(shortVolume))).Should().BeFalse();
    }

    [Test]
    public void Directories_are_listed_without_free_or_stale_entries()
    {
        HPUXIntegral fs = Mounted(BuildVolume());

        List(fs, "/").Should().Equal("small", "big", "sub", "holey", "tty", "pipe", "link");
        List(fs, "/sub").Should().Equal("fourteen_chars");

        fs.Stat("/gone", out _).Should().Be(ErrorNumber.NoSuchFile);
        fs.Stat("/stale", out _).Should().Be(ErrorNumber.NoSuchFile);
        fs.OpenDir("/small", out _).Should().Be(ErrorNumber.NotDirectory);
        fs.OpenDir("/sub/nothing", out _).Should().Be(ErrorNumber.NoSuchFile);
        fs.Unmount().Should().Be(ErrorNumber.NoError);
    }

    [Test]
    public void Files_are_read_through_direct_and_indirect_blocks()
    {
        HPUXIntegral fs = Mounted(BuildVolume());

        Read(fs, "/small").Should().Equal(_small);
        Read(fs, "/link").Should().Equal(_small);
        Read(fs, "/big").Should().Equal(_big, "it needs the double indirect block");
        Read(fs, "/sub/fourteen_chars").Should().Equal(_inner);

        byte[] holey = Read(fs, "/holey");
        holey.Take(BLOCK).Should().Equal(_head);
        holey.Skip(BLOCK).Take(BLOCK).Should().OnlyContain(static b => b == 0);
        holey.Skip(2 * BLOCK).Should().Equal(_tail);
    }

    [Test]
    public void Entries_tell_sizes_dates_owners_and_types()
    {
        HPUXIntegral fs = Mounted(BuildVolume());

        fs.Stat("/big", out FileEntryInfo big).Should().Be(ErrorNumber.NoError);
        big.Length.Should().Be(_big.Length);
        big.Blocks.Should().Be(301);
        big.BlockSize.Should().Be(BLOCK);
        big.Inode.Should().Be(4);
        big.Mode.Should().Be(0x16D);
        big.UID.Should().Be(608);
        big.GID.Should().Be(7);
        big.Attributes.Should().Be(FileAttributes.File);
        big.LastWriteTimeUtc.Should().Be(DateTimeOffset.FromUnixTimeSeconds(MODIFIED).UtcDateTime);
        big.AccessTimeUtc.Should().Be(DateTimeOffset.FromUnixTimeSeconds(MODIFIED + 2).UtcDateTime);
        big.StatusChangeTimeUtc.Should().Be(DateTimeOffset.FromUnixTimeSeconds(MODIFIED + 1).UtcDateTime);

        fs.Stat("/link", out FileEntryInfo link).Should().Be(ErrorNumber.NoError);
        link.Inode.Should().Be(3);
        link.Links.Should().Be(2);

        fs.Stat("/sub", out FileEntryInfo sub).Should().Be(ErrorNumber.NoError);
        sub.Attributes.Should().Be(FileAttributes.Directory);

        fs.Stat("/tty", out FileEntryInfo tty).Should().Be(ErrorNumber.NoError);
        tty.Attributes.Should().Be(FileAttributes.CharDevice);
        tty.DeviceNo.Should().Be(0x0C0102);

        fs.Stat("/pipe", out FileEntryInfo pipe).Should().Be(ErrorNumber.NoError);
        pipe.Attributes.Should().Be(FileAttributes.FIFO);

        fs.OpenFile("/tty", out _).Should().Be(ErrorNumber.InvalidArgument);
        fs.OpenFile("/sub", out _).Should().Be(ErrorNumber.IsDirectory);
        fs.ReadLink("/small", out _).Should().Be(ErrorNumber.InvalidArgument);
    }

    [Test]
    public void The_volume_reports_its_free_space()
    {
        HPUXIntegral fs = Mounted(BuildVolume());

        fs.StatFs(out FileSystemInfo stat).Should().Be(ErrorNumber.NoError);
        stat.Blocks.Should().Be(BLOCKS);
        stat.Files.Should().Be(INODES);
        stat.FreeFiles.Should().Be(INODES - 9);
        stat.FilenameLength.Should().Be(14);
        stat.FreeBlocks.Should().Be(fs.Metadata.FreeClusters);
    }

    [Test]
    public void Files_are_found_by_their_sectors()
    {
        byte[]       volume = BuildVolume();
        HPUXIntegral fs     = Mounted(volume);

        fs.Stat("/sub/fourteen_chars", out _).Should().Be(ErrorNumber.NoError);

        // The block of the first part of /holey
        uint   first   = (uint)(volume[2 * BLOCK + 5 * 64 + 12] << 16 | volume[2 * BLOCK + 5 * 64 + 13] << 8 |
                                volume[2 * BLOCK + 5 * 64 + 14]);
        ulong  sector  = first * 2;

        fs.GetFilesWithAffectedSectors([(sector, sector + 1)], out List<FileSectorInfo> files)
          .Should()
          .Be(ErrorNumber.NoError);

        files.Select(static f => f.Path).Should().Equal("/holey");
    }

#region Nested type: MemoryImage

    /// <summary>A sector by sector image in memory</summary>
    sealed class MemoryImage(byte[] data) : IMediaImage
    {
        /// <inheritdoc />
        public string Author => null;

        /// <inheritdoc />
        public Metadata AaruMetadata => null;

        /// <inheritdoc />
        public List<DumpHardware> DumpHardware => null;

        /// <inheritdoc />
        public string Format => "Memory";

        /// <inheritdoc />
        public Guid Id => Guid.Empty;

        /// <inheritdoc />
        public ImageInfo Info { get; } = new()
        {
            Sectors           = (ulong)data.Length / 512,
            SectorSize        = 512,
            MetadataMediaType = MetadataMediaType.BlockMedia
        };

        /// <inheritdoc />
        public string Name => "Memory";

        /// <inheritdoc />
        public bool Identify(IFilter imageFilter) => false;

        /// <inheritdoc />
        public ErrorNumber Open(IFilter imageFilter) => ErrorNumber.NotSupported;

        /// <inheritdoc />
        public ErrorNumber ReadMediaTag(MediaTagType tag, out byte[] buffer)
        {
            buffer = null;

            return ErrorNumber.NotSupported;
        }

        /// <inheritdoc />
        public ErrorNumber ReadSector(ulong sectorAddress, bool negative, out byte[] buffer,
                                      out SectorStatus sectorStatus)
        {
            sectorStatus = SectorStatus.Dumped;
            buffer       = null;

            if(negative || sectorAddress >= Info.Sectors) return ErrorNumber.OutOfRange;

            buffer = data[((int)sectorAddress * 512)..((int)(sectorAddress + 1) * 512)];

            return ErrorNumber.NoError;
        }

        /// <inheritdoc />
        public ErrorNumber ReadSectorLong(ulong sectorAddress, bool negative, out byte[] buffer,
                                          out SectorStatus sectorStatus) =>
            ReadSector(sectorAddress, negative, out buffer, out sectorStatus);

        /// <inheritdoc />
        public ErrorNumber ReadSectors(ulong              sectorAddress, bool negative, uint length, out byte[] buffer,
                                       out SectorStatus[] sectorStatus)
        {
            buffer       = new byte[length * 512];
            sectorStatus = new SectorStatus[length];

            for(uint i = 0; i < length; i++)
            {
                ErrorNumber errno = ReadSector(sectorAddress + i, negative, out byte[] sector, out sectorStatus[i]);

                if(errno != ErrorNumber.NoError) return errno;

                sector.CopyTo(buffer, i * 512);
            }

            return ErrorNumber.NoError;
        }

        /// <inheritdoc />
        public ErrorNumber ReadSectorsLong(ulong              sectorAddress, bool negative, uint length,
                                           out byte[]         buffer,
                                           out SectorStatus[] sectorStatus) =>
            ReadSectors(sectorAddress, negative, length, out buffer, out sectorStatus);

        /// <inheritdoc />
        public ErrorNumber ReadSectorsTag(ulong      sectorAddress, bool negative, uint length, SectorTagType tag,
                                          out byte[] buffer)
        {
            buffer = null;

            return ErrorNumber.NotSupported;
        }

        /// <inheritdoc />
        public ErrorNumber ReadSectorTag(ulong sectorAddress, bool negative, SectorTagType tag, out byte[] buffer)
        {
            buffer = null;

            return ErrorNumber.NotSupported;
        }
    }

#endregion
}