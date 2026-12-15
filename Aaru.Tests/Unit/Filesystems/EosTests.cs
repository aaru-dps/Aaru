// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : EosTests.cs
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
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Aaru.CommonTypes;
using Aaru.CommonTypes.AaruMetadata;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Core;
using Aaru.Core.Image;
using Aaru.Filesystems;
using FluentAssertions;
using NUnit.Framework;
using FileAttributes = Aaru.CommonTypes.Structs.FileAttributes;
using ImageInfo = Aaru.CommonTypes.Structs.ImageInfo;
using Partition = Aaru.CommonTypes.Partition;

namespace Aaru.Tests.Unit.Filesystems;

/// <summary>The Coleco Adam's EOS filesystem, on volumes built in memory</summary>
[TestFixture]
[Category("Unit")]
public class EosTests
{
    const int BLOCK = 1024;

    /// <summary>A file to put in a volume</summary>
    readonly record struct EosFile(string Name, byte Attributes, uint Start, ushort Allocated, byte[] Data,
                                   byte[] Date = null);

    /// <summary>Builds the blocks of a volume, in logical order</summary>
    static byte[] BuildVolume(int blocks, string volumeName, IEnumerable<EosFile> files, uint blocksLeftStart,
                              byte volumeAttributes = 0x81, byte[] volumeDate = null)
    {
        byte[] volume = new byte[blocks * BLOCK];

        // Boot block naming the system, as Coleco's
        Encoding.ASCII.GetBytes("\u0003EOS\u0003DISK_MGR\u0003").CopyTo(volume, 2);

        int offset = BLOCK;
        WriteName(volume, offset, volumeName);
        volume[offset + 12] = volumeAttributes;
        new byte[] { 0x55, 0xAA, 0x00, 0xFF }.CopyTo(volume, offset + 13);
        BitConverter.GetBytes((uint)blocks).CopyTo(volume, offset + 17);
        volumeDate?.CopyTo(volume, offset + 23);

        List<EosFile> all =
        [
            new("BOOT", 0x88, 0, 1, volume[..BLOCK]), new("DIRECTORY", 0xC8, 1, 1, new byte[BLOCK]), ..files
        ];

        foreach(EosFile file in all)
        {
            offset += 26;
            WriteName(volume, offset, file.Name);
            volume[offset + 12] = file.Attributes;
            BitConverter.GetBytes(file.Start).CopyTo(volume, offset + 13);
            BitConverter.GetBytes(file.Allocated).CopyTo(volume, offset + 17);

            ushort used = (ushort)((file.Data.Length + BLOCK - 1) / BLOCK);
            ushort last = (ushort)(file.Data.Length - (used - 1) * BLOCK);
            BitConverter.GetBytes(used).CopyTo(volume, offset + 19);
            BitConverter.GetBytes(last).CopyTo(volume, offset + 21);
            file.Date?.CopyTo(volume, offset + 23);

            if(file.Start > 1) file.Data.CopyTo(volume, (int)file.Start * BLOCK);
        }

        offset += 26;
        WriteName(volume, offset, "BLOCKS LEFT");
        volume[offset + 12] = 0x01;
        BitConverter.GetBytes(blocksLeftStart).CopyTo(volume, offset + 13);
        BitConverter.GetBytes((ushort)(blocks - blocksLeftStart)).CopyTo(volume, offset + 17);

        // Past the end of the directory: never listed
        offset += 26;
        WriteName(volume, offset, "GHOST");
        volume[offset + 12] = 0x10;

        return volume;
    }

    static void WriteName(byte[] volume, int offset, string name)
    {
        byte[] bytes = Encoding.ASCII.GetBytes(name);
        Array.Fill(volume, (byte)' ', offset, 12);
        bytes.CopyTo(volume, offset);
        volume[offset + bytes.Length] = 0x03;
    }

    /// <summary>Puts each logical sector where a disk image has it: the drive's 5:1 interleave</summary>
    static byte[] ToDiskImage(byte[] logical)
    {
        byte[] image = new byte[logical.Length];

        for(int sector = 0; sector < logical.Length / 512; sector++)
        {
            int position = sector ^ ((sector & 1) << 2);
            Array.Copy(logical, sector * 512, image, position * 512, 512);
        }

        return image;
    }

    /// <summary>A pattern that differs in every 512 bytes, to catch sectors out of place</summary>
    static byte[] Pattern(int length, int seed)
    {
        byte[] data = new byte[length];

        for(int i = 0; i < length; i++) data[i] = (byte)(i / 512 * 31 + i + seed);

        return data;
    }

    static readonly byte[] _letter  = Pattern(2500, 1);
    static readonly byte[] _program = Pattern(4096, 7);

    static readonly EosFile[] _files =
    [
        new("LETTERH", 0x10, 2, 3, _letter, [0x57, 0x07, 0x11]), new("GAME", 0xC8, 5, 4, _program, [0x87, 0x12, 0x26]),
        new("OLDA", 0x14, 9, 1, Pattern(100, 3)), new("BASICPGM\u0002", 0xD0, 10, 1, Pattern(10, 5), [0x03, 0xDD, 0x21])
    ];

    static (EOS fs, IMediaImage image, Partition partition) Mounted(IMediaImage image)
    {
        EOS fs = new();

        Partition partition = new()
        {
            Start  = 0,
            Length = image.Info.Sectors,
            Size   = image.Info.Sectors * image.Info.SectorSize
        };

        fs.Identify(image, partition).Should().BeTrue();
        fs.Mount(image, partition, null, null, null).Should().Be(ErrorNumber.NoError);

        return (fs, image, partition);
    }

    static List<string> List(EOS fs)
    {
        fs.OpenDir("/", out IDirNode node).Should().Be(ErrorNumber.NoError);

        List<string> names = [];

        while(fs.ReadDir(node, out string name) == ErrorNumber.NoError && name is not null) names.Add(name);

        fs.CloseDir(node);

        return names;
    }

    static byte[] Read(EOS fs, string path)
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

        fs.CloseFile(node);

        return buffer;
    }

    [Test]
    public void A_disk_image_is_identified_and_described()
    {
        byte[] volume = BuildVolume(160, "FIRST DIR", _files, 11, 0x81, [0x54, 0x05, 0x18]);
        IMediaImage image = new MemoryImage(ToDiskImage(volume));

        EOS fs = new();
        Partition partition = new()
        {
            Length = 320,
            Size   = 320 * 512
        };

        fs.Identify(image, partition).Should().BeTrue();
        fs.GetInformation(image, partition, null, out string information, out FileSystem metadata);

        information.Should().Contain("FIRST DIR");
        metadata.Type.Should().Be("eos");
        metadata.VolumeName.Should().Be("FIRST DIR");
        metadata.Clusters.Should().Be(160);
        metadata.ClusterSize.Should().Be(1024);
        metadata.FreeClusters.Should().Be(149);
        metadata.Files.Should().Be(5, "the deleted file is not counted");
        metadata.CreationDate.Should().Be(new DateTime(1984, 5, 24));
    }

    [Test]
    public void Other_disks_are_not_identified()
    {
        EOS fs = new();
        Partition partition = new()
        {
            Length = 320,
            Size   = 320 * 512
        };

        fs.Identify(new MemoryImage(new byte[160 * BLOCK]), partition).Should().BeFalse();

        // The directory check in the wrong block
        byte[] volume = BuildVolume(160, "MOVED", _files, 11);
        byte[] moved  = new byte[volume.Length];
        Array.Copy(volume, BLOCK, moved, 4 * BLOCK, BLOCK);
        fs.Identify(new MemoryImage(ToDiskImage(moved)), partition).Should().BeFalse();

        // Not a directory of 0 blocks
        volume[BLOCK + 12] = 0x80;
        fs.Identify(new MemoryImage(ToDiskImage(volume)), partition).Should().BeFalse();
    }

    [Test]
    public void Files_are_listed_up_to_BLOCKS_LEFT_without_deleted_ones()
    {
        (EOS fs, _, _) = Mounted(new MemoryImage(ToDiskImage(BuildVolume(160, "LIST", _files, 11))));

        List(fs).Should().Equal("BOOT", "DIRECTORY", "LETTERH", "GAME", "BASICPGM␂");

        fs.StatFs(out FileSystemInfo stat).Should().Be(ErrorNumber.NoError);
        stat.Blocks.Should().Be(160);
        stat.FreeBlocks.Should().Be(149);
        stat.Files.Should().Be(5);

        fs.Stat("/OLDA", out _).Should().Be(ErrorNumber.NoSuchFile);
        fs.Stat("/GHOST", out _).Should().Be(ErrorNumber.NoSuchFile);
        fs.OpenDir("/GAME", out _).Should().Be(ErrorNumber.NotDirectory);
        fs.Unmount().Should().Be(ErrorNumber.NoError);
    }

    [Test]
    public void Files_are_read_through_the_interleave()
    {
        (EOS fs, _, _) = Mounted(new MemoryImage(ToDiskImage(BuildVolume(160, "READ", _files, 11))));

        Read(fs, "/LETTERH").Should().Equal(_letter);
        Read(fs, "GAME").Should().Equal(_program);
        Read(fs, "/BOOT").Take(12).Should().Equal(Encoding.ASCII.GetBytes("\0\0\u0003EOS\u0003DISK_"));
    }

    [Test]
    public void Entries_tell_sizes_dates_and_attributes()
    {
        (EOS fs, _, _) = Mounted(new MemoryImage(ToDiskImage(BuildVolume(160, "STAT", _files, 11))));

        fs.Stat("/LETTERH", out FileEntryInfo letter).Should().Be(ErrorNumber.NoError);
        letter.Length.Should().Be(2500);
        letter.Blocks.Should().Be(3);
        letter.BlockSize.Should().Be(1024);
        letter.Inode.Should().Be(2);
        letter.Attributes.Should().Be(FileAttributes.File);
        letter.CreationTime.Should().Be(new DateTime(1987, 7, 17), "binary year, month and day");

        fs.Stat("/GAME", out FileEntryInfo game).Should().Be(ErrorNumber.NoError);
        game.Length.Should().Be(4096);

        game.Attributes.Should()
            .Be(FileAttributes.File      | FileAttributes.Undeletable | FileAttributes.ReadOnly |
                FileAttributes.System    | FileAttributes.Executable);

        game.CreationTime.Should().Be(new DateTime(1987, 12, 26), "BCD year, month and day");

        fs.Stat("/BASICPGM␂", out FileEntryInfo basic).Should().Be(ErrorNumber.NoError);
        basic.CreationTime.Should().BeNull("03 DD 21 is no date");

        fs.Stat("/", out FileEntryInfo root).Should().Be(ErrorNumber.NoError);
        root.Attributes.Should().Be(FileAttributes.Directory);
    }

    [Test]
    public void The_high_bit_of_name_characters_is_not_shown()
    {
        // SmartBASIC 1.2's volume name has it set in every character
        byte[] volume = BuildVolume(160, "1st.DIR-UK", _files, 11);

        for(int i = BLOCK; i < BLOCK + 10; i++) volume[i] |= 0x80;

        (EOS fs, _, _) = Mounted(new MemoryImage(ToDiskImage(volume)));

        fs.Metadata.VolumeName.Should().Be("1st.DIR-UK");
    }

    [Test]
    public void A_Digital_Data_Pack_has_no_interleave()
    {
        (EOS fs, _, _) = Mounted(new MemoryImage(BuildVolume(256, "TAPE", _files, 11)));

        List(fs).Should().Contain("GAME");
        Read(fs, "/GAME").Should().Equal(_program);
    }

    [Test]
    public void A_double_sided_floppy_is_read_by_side_cylinder_and_sector()
    {
        // A file on the second side, which comes after the first
        byte[] far = Pattern(3000, 9);
        EosFile[] files = [.._files, new("FARH", 0x10, 200, 3, far)];
        byte[] logical = BuildVolume(320, "TWO SIDES", files, 203);

        FloppyLayout layout = new();

        layout.AddLinearImage(40, 2, 8, 1, 512, FloppyEncoding.Mfm, 250, address =>
        {
            // The layout's addresses go cylinder by cylinder; the Adam's logical tracks side by side
            int cylinder = (int)(address / 16);
            int head     = (int)(address / 8 % 2);
            int position = (int)(address % 8);
            int index    = position ^ ((position & 1) << 2);
            int sector   = (head * 40 + cylinder) * 8 + index;

            return logical[(sector * 512)..((sector + 1) * 512)];
        });

        layout.Complete();

        (EOS fs, _, _) = Mounted(new LayoutImage(layout));

        Read(fs, "/FARH").Should().Equal(far);
        Read(fs, "/GAME").Should().Equal(_program);
    }

    [Test]
    public void The_filesystem_makes_a_PC_geometry_an_Adam_disk()
    {
        PluginBase.Init();

        byte[] image = ToDiskImage(BuildVolume(160, "HINT", _files, 11));

        FloppyLayout layout = new();
        layout.AddLinearImage(40, 1, 8, 1, 512, FloppyEncoding.Mfm, 250, address =>
                                  image[((int)address * 512)..((int)(address + 1) * 512)]);
        layout.Complete();

        IReadOnlyCollection<FloppyPlatform> platforms = FloppyPlatformHint.Of(layout);

        platforms.Should().Equal(FloppyPlatform.Coleco);
        layout.GuessMediaType(FloppyDriveType.FiveAndQuarterInch, platforms).Should().Be(MediaType.ADAM_525_SS_DD);
    }

#region Nested type: MemoryImage

    /// <summary>A sector by sector image in memory</summary>
    class MemoryImage(byte[] data) : IMediaImage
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
        public virtual ImageInfo Info { get; } = new()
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
        public virtual ErrorNumber ReadSector(ulong sectorAddress, bool negative, out byte[] buffer,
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

#region Nested type: LayoutImage

    /// <summary>
    ///     A floppy image that knows its tracks; its sectors by address are of no use, so that only reading by side,
    ///     cylinder and ID finds the files
    /// </summary>
    sealed class LayoutImage(FloppyLayout layout) : MemoryImage(new byte[layout.UserSectors * 512]), IFloppyImage
    {
        /// <inheritdoc />
        public override ImageInfo Info { get; } = new()
        {
            Sectors           = layout.UserSectors,
            SectorSize        = 512,
            Cylinders         = layout.Geometry.cylinders,
            Heads             = layout.Geometry.heads,
            SectorsPerTrack   = layout.Geometry.sectorsPerTrack,
            MetadataMediaType = MetadataMediaType.BlockMedia
        };

        /// <inheritdoc />
        public IReadOnlyList<FloppyMapping> FloppyMappings => layout.FloppyMappings;

        /// <inheritdoc />
        public IReadOnlyDictionary<byte, ushort[]> FloppySkewTables => layout.FloppySkewTables;

        /// <inheritdoc />
        public IReadOnlyDictionary<byte, FloppyPiece[]> FloppyPieceTables => layout.FloppyPieceTables;

        /// <inheritdoc />
        public IReadOnlyList<FloppyTrackInfo> FloppyTracks => layout.FloppyTracks;

        /// <inheritdoc />
        public ErrorNumber GetFloppyTrackLayout(uint head, ushort track, byte subTrack, out FloppyTrackInfo info,
                                                out FloppySectorInfo[] sectors) =>
            layout.GetFloppyTrackLayout(head, track, subTrack, out info, out sectors);

        /// <inheritdoc />
        public ErrorNumber FindFloppySector(uint head, ushort track, byte subTrack, ushort idSector, uint occurrence,
                                            out uint slot) =>
            layout.FindFloppySector(head, track, subTrack, idSector, occurrence, out slot);

        /// <inheritdoc />
        public ErrorNumber ReadFloppySector(uint head, ushort track, byte subTrack, uint slot, out byte[] buffer,
                                            out FloppySectorInfo info) =>
            layout.ReadFloppySector(head, track, subTrack, slot, out buffer, out info);

        /// <inheritdoc />
        public ErrorNumber ReadFloppySectorLong(uint head, ushort track, byte subTrack, uint slot, out byte[] buffer,
                                                out FloppySectorInfo info) =>
            layout.ReadFloppySectorLong(head, track, subTrack, slot, out buffer, out info);

        /// <inheritdoc />
        public ErrorNumber ReadFloppySectorTag(uint head, ushort track, byte subTrack, uint slot, SectorTagType tag,
                                               out byte[] buffer) =>
            layout.ReadFloppySectorTag(head, track, subTrack, slot, tag, out buffer);

        /// <inheritdoc />
        public ErrorNumber ReadFloppyTrack(uint head, ushort track, byte subTrack, out byte[] buffer,
                                           out FloppySectorInfo[] sectors) =>
            layout.ReadFloppyTrack(head, track, subTrack, out buffer, out sectors);

        /// <inheritdoc />
        public ErrorNumber ReadFloppyTrackLong(uint head, ushort track, byte subTrack, out byte[] buffer,
                                               out FloppySectorInfo[] sectors) =>
            layout.ReadFloppyTrackLong(head, track, subTrack, out buffer, out sectors);

        /// <inheritdoc />
        public ErrorNumber FloppyAddressToSlot(ulong sectorAddress, bool negative, uint twinIndex, out uint head,
                                               out ushort track, out byte subTrack, out uint slot) =>
            layout.FloppyAddressToSlot(sectorAddress, negative, twinIndex, out head, out track, out subTrack, out slot);
    }

#endregion
}