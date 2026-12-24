// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Internal.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Coleco Adam Elementary Operating System filesystem plugin.
//
// --[ Description ] ----------------------------------------------------------
//
//     Reads blocks and the directory of the Coleco Adam EOS filesystem.
//
// --[ License ] --------------------------------------------------------------
//
//     This library is free software; you can redistribute it and/or modify
//     it under the terms of the GNU Lesser General Public License as
//     published by the Free Software Foundation; either version 2.1 of the
//     License, or (at your option) any later version.
//
//     This library is distributed in the hope that it will be useful, but
//     WITHOUT ANY WARRANTY; without even the implied warranty of
//     MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the GNU
//     Lesser General Public License for more details.
//
//     You should have received a copy of the GNU Lesser General Public
//     License along with this library; if not, see <http://www.gnu.org/licenses/>.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/


using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Text;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.Logging;
using Partition = Aaru.CommonTypes.Partition;

namespace Aaru.Filesystems;

public sealed partial class EOS
{
    /// <summary>How the halves of the blocks of a volume are found in its image</summary>
    /// <param name="imagePlugin">Image</param>
    /// <param name="partition">Partition holding the volume</param>
    /// <returns>The mapping</returns>
    static BlockMapping GetMapping(IMediaImage imagePlugin, Partition partition)
    {
        ulong bytes = partition.Length * imagePlugin.Info.SectorSize;

        if(bytes is >= TAPE_MINIMUM_BYTES and < TAPE_MAXIMUM_BYTES) return BlockMapping.Linear;

        if(partition.Start                    == 0 &&
           imagePlugin is IFloppyImage { FloppyMappings.Count: > 0 } &&
           imagePlugin.Info.Cylinders         > 0  &&
           imagePlugin.Info.Heads is 1 or 2 &&
           imagePlugin.Info.SectorsPerTrack is 8 or 9 or 18)
            return BlockMapping.Physical;

        return BlockMapping.Interleaved;
    }

    /// <summary>Reads a logical sector, a half of a block</summary>
    /// <param name="imagePlugin">Image</param>
    /// <param name="partition">Partition holding the volume</param>
    /// <param name="mapping">How the sectors are found in the image</param>
    /// <param name="logical">Logical sector, twice the block plus the half</param>
    /// <param name="buffer">The sector</param>
    /// <returns>Error number</returns>
    static ErrorNumber ReadLogicalSector(IMediaImage imagePlugin, Partition partition, BlockMapping mapping,
                                         ulong       logical,     out byte[] buffer)
    {
        buffer = null;

        switch(mapping)
        {
            case BlockMapping.Linear:
                if(logical >= partition.Length) return ErrorNumber.OutOfRange;

                return imagePlugin.ReadSector(partition.Start + logical, false, out buffer, out _);
            case BlockMapping.Interleaved:
                // Swaps the second and sixth, and the fourth and eighth, of each eight sectors
                ulong sector = logical ^ ((logical & 1) << 2);

                if(sector >= partition.Length) return ErrorNumber.OutOfRange;

                return imagePlugin.ReadSector(partition.Start + sector, false, out buffer, out _);
        }

        if(imagePlugin is not IFloppyImage floppy) return ErrorNumber.InvalidArgument;

        uint   sectorsPerTrack = imagePlugin.Info.SectorsPerTrack;
        uint   heads           = imagePlugin.Info.Heads;
        uint   cylinders       = imagePlugin.Info.Cylinders;
        ulong  track           = logical / sectorsPerTrack;
        int    index           = (int)(logical % sectorsPerTrack);
        uint   head;
        ulong  cylinder;
        ushort id;

        if(sectorsPerTrack == 8)
        {
            // 5.25" disks: 5:1 interleave, the second side after the first
            id       = (ushort)((index ^ ((index & 1) << 2)) + 1);
            head     = (uint)(track / cylinders);
            cylinder = track % cylinders;
        }
        else
        {
            // 3.5" disks: 4:1 interleave, both sides of a cylinder before the next
            id       = (ushort)((sectorsPerTrack == 9 ? _interleave9[index] : _interleave18[index]) + 1);
            head     = (uint)(track % heads);
            cylinder = track / heads;
        }

        if(head >= heads || cylinder >= cylinders) return ErrorNumber.OutOfRange;

        ErrorNumber errno = floppy.FindFloppySector(head, (ushort)cylinder, 0, id, 0, out uint slot);

        if(errno != ErrorNumber.NoError) return errno;

        return floppy.ReadFloppySector(head, (ushort)cylinder, 0, slot, out buffer, out _);
    }

    /// <summary>Reads a block</summary>
    /// <param name="imagePlugin">Image</param>
    /// <param name="partition">Partition holding the volume</param>
    /// <param name="mapping">How the sectors are found in the image</param>
    /// <param name="block">Block number</param>
    /// <param name="buffer">The block, 1024 bytes</param>
    /// <returns>Error number</returns>
    static ErrorNumber ReadBlock(IMediaImage imagePlugin, Partition partition, BlockMapping mapping, uint block,
                                 out byte[]  buffer)
    {
        buffer = new byte[BLOCK_SIZE];

        for(uint half = 0; half < 2; half++)
        {
            ErrorNumber errno = ReadLogicalSector(imagePlugin,
                                                  partition,
                                                  mapping,
                                                  (ulong)block * 2 + half,
                                                  out byte[] sector);

            if(errno != ErrorNumber.NoError)
            {
                buffer = null;

                return errno;
            }

            Array.Copy(sector, 0, buffer, half * SECTOR_SIZE, Math.Min(sector.Length, SECTOR_SIZE));
        }

        return ErrorNumber.NoError;
    }

    /// <summary>Gets the volume record from the first block of the directory</summary>
    /// <param name="block">First block of the directory</param>
    /// <returns>The volume record</returns>
    static VolumeRecord ParseVolumeRecord(byte[] block)
    {
        return new VolumeRecord
        {
            Name           = block[..NAME_LENGTH],
            DirectorySize  = block[12],
            DirectoryCheck = BinaryPrimitives.ReadUInt32LittleEndian(block.AsSpan(13)),
            VolumeSize     = BinaryPrimitives.ReadUInt32LittleEndian(block.AsSpan(17)),
            Reserved       = BinaryPrimitives.ReadUInt16LittleEndian(block.AsSpan(21)),
            Year           = block[23],
            Month          = block[24],
            Day            = block[25]
        };
    }

    /// <summary>Gets a directory entry</summary>
    /// <param name="block">Directory block</param>
    /// <param name="offset">Offset of the entry in the block</param>
    /// <returns>The directory entry</returns>
    static DirectoryEntry ParseDirectoryEntry(byte[] block, int offset)
    {
        return new DirectoryEntry
        {
            Name            = block[offset..(offset + NAME_LENGTH)],
            Attributes      = (EntryAttributes)block[offset + 12],
            StartBlock      = BinaryPrimitives.ReadUInt32LittleEndian(block.AsSpan(offset + 13)),
            AllocatedBlocks = BinaryPrimitives.ReadUInt16LittleEndian(block.AsSpan(offset + 17)),
            UsedBlocks      = BinaryPrimitives.ReadUInt16LittleEndian(block.AsSpan(offset + 19)),
            LastCount       = BinaryPrimitives.ReadUInt16LittleEndian(block.AsSpan(offset + 21)),
            Year            = block[offset + 23],
            Month           = block[offset + 24],
            Day             = block[offset + 25]
        };
    }

    /// <summary>Reads the volume record of the directory, if it has the directory check</summary>
    /// <param name="imagePlugin">Image</param>
    /// <param name="partition">Partition holding the volume</param>
    /// <param name="mapping">How the sectors are found in the image</param>
    /// <param name="volume">The volume record</param>
    /// <param name="firstBlock">The first block of the directory</param>
    /// <returns>Error number</returns>
    static ErrorNumber ReadVolumeRecord(IMediaImage      imagePlugin, Partition partition, BlockMapping mapping,
                                        out VolumeRecord volume, out byte[] firstBlock)
    {
        volume = default(VolumeRecord);

        if(imagePlugin.Info.SectorSize != SECTOR_SIZE || partition.Length < (DIRECTORY_BLOCK + 1) * 2)
        {
            firstBlock = null;

            return ErrorNumber.InvalidArgument;
        }

        ErrorNumber errno = ReadBlock(imagePlugin, partition, mapping, DIRECTORY_BLOCK, out firstBlock);

        if(errno != ErrorNumber.NoError) return errno;

        volume = ParseVolumeRecord(firstBlock);

        AaruLogging.Debug(MODULE_NAME,
                          "Directory check {0:X8}, directory size {1:X2}, volume size {2}",
                          volume.DirectoryCheck,
                          volume.DirectorySize,
                          volume.VolumeSize);

        if(volume.DirectoryCheck != DIRECTORY_CHECK || (volume.DirectorySize & DIRECTORY_SIZE_MASK) == 0)
            return ErrorNumber.InvalidArgument;

        return ErrorNumber.NoError;
    }

    /// <summary>Reads the entries of the directory, up to the BLOCKS LEFT entry that ends it</summary>
    /// <param name="imagePlugin">Image</param>
    /// <param name="partition">Partition holding the volume</param>
    /// <param name="mapping">How the sectors are found in the image</param>
    /// <param name="volume">The volume record</param>
    /// <param name="firstBlock">The first block of the directory</param>
    /// <param name="entries">The entries, deleted ones included, but not the BLOCKS LEFT entry</param>
    /// <param name="blocksLeft">The BLOCKS LEFT entry, if found</param>
    /// <returns>Error number</returns>
    static ErrorNumber ReadDirectory(IMediaImage imagePlugin, Partition partition, BlockMapping mapping,
                                     VolumeRecord volume, byte[] firstBlock, out List<DirectoryEntry> entries,
                                     out DirectoryEntry? blocksLeft)
    {
        entries    = [];
        blocksLeft = null;

        int directorySize = volume.DirectorySize & DIRECTORY_SIZE_MASK;

        for(int blockIndex = 0; blockIndex < directorySize; blockIndex++)
        {
            byte[] block = firstBlock;

            if(blockIndex > 0)
            {
                ErrorNumber errno = ReadBlock(imagePlugin,
                                              partition,
                                              mapping,
                                              DIRECTORY_BLOCK + (uint)blockIndex,
                                              out block);

                if(errno != ErrorNumber.NoError) return errno;
            }

            // The volume record takes the first place of the first block
            for(int index = blockIndex == 0 ? 1 : 0; index < ENTRIES_PER_BLOCK; index++)
            {
                DirectoryEntry entry = ParseDirectoryEntry(block, index * ENTRY_SIZE);

                if(entry.Attributes.HasFlag(EntryAttributes.NotAFile))
                {
                    blocksLeft = entry;

                    return ErrorNumber.NoError;
                }

                entries.Add(entry);
            }
        }

        return ErrorNumber.NoError;
    }

    /// <summary>
    ///     Gets the name a file or volume is shown with: up to the terminator, the file type of user files included,
    ///     with control characters (some system files have 02h as their type) shown as their Unicode control pictures
    ///     and slashes as division slashes. Some names have the high bit of their characters set (SmartBASIC 1.2's
    ///     volume): it is not part of the character.
    /// </summary>
    /// <param name="name">Name as in the directory</param>
    /// <param name="encoding">Encoding</param>
    /// <returns>The name</returns>
    static string DecodeName(byte[] name, Encoding encoding)
    {
        int length = Array.IndexOf(name, NAME_TERMINATOR);

        if(length < 0) length = name.Length;

        byte[] characters = new byte[length];

        for(int i = 0; i < length; i++) characters[i] = (byte)(name[i] & 0x7F);

        StringBuilder sb = new();

        foreach(char c in encoding.GetString(characters))
        {
            sb.Append(c switch
                      {
                          < ' '  => (char)(0x2400 + c),
                          '\x7F' => '␡',
                          '/'    => '∕',
                          _      => c
                      });
        }

        return sb.ToString();
    }

    /// <summary>
    ///     Gets a date of the directory: year, month and day, in binary or in BCD, as programs wrote either;
    ///     <c>null</c> if none or not valid
    /// </summary>
    /// <param name="year">Year, of the 20th century</param>
    /// <param name="month">Month</param>
    /// <param name="day">Day</param>
    /// <returns>The date</returns>
    static DateTime? DecodeDate(byte year, byte month, byte day)
    {
        if(year == 0 && month == 0 && day == 0) return null;

        if(ToDate(year, month, day) is { } binary) return binary;

        if(FromBcd(year) is not { } bcdYear || FromBcd(month) is not { } bcdMonth || FromBcd(day) is not { } bcdDay)
            return null;

        return ToDate(bcdYear, bcdMonth, bcdDay);
    }

    /// <summary>A date of the 20th century, if valid</summary>
    static DateTime? ToDate(int year, int month, int day)
    {
        if(year > 99 || month is < 1 or > 12 || day < 1) return null;

        if(day > DateTime.DaysInMonth(1900 + year, month)) return null;

        return new DateTime(1900 + year, month, day);
    }

    /// <summary>A BCD byte as a number, if both its digits are decimal</summary>
    static int? FromBcd(byte value)
    {
        int high = value >> 4;
        int low  = value & 0x0F;

        if(high > 9 || low > 9) return null;

        return high * 10 + low;
    }

    /// <summary>Length in bytes of a file</summary>
    /// <param name="entry">Directory entry</param>
    /// <returns>The length</returns>
    static long FileLength(DirectoryEntry entry)
    {
        if(entry.UsedBlocks == 0) return 0;

        // A last count of 0 is taken for a full block, as EOS writes 400h for one
        int last = entry.LastCount is 0 or > BLOCK_SIZE ? BLOCK_SIZE : entry.LastCount;

        return (long)(entry.UsedBlocks - 1) * BLOCK_SIZE + last;
    }

#region Nested type: EosDirNode

    sealed class EosDirNode : IDirNode
    {
        internal string[] Contents;
        internal int      Position;

        /// <inheritdoc />
        public string Path { get; init; }
    }

#endregion

#region Nested type: EosFileNode

    sealed class EosFileNode : IFileNode
    {
        /// <summary>First block of the file</summary>
        internal uint StartBlock;

        /// <inheritdoc />
        public string Path { get; init; }

        /// <inheritdoc />
        public long Length { get; init; }

        /// <inheritdoc />
        public long Offset { get; set; }
    }

#endregion
}