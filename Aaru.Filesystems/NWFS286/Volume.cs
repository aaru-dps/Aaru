// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Volume.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : NetWare 286 file system plugin.
//
// --[ Description ] ----------------------------------------------------------
//
//     The on-disk structures were reverse engineered from VREPAIR and the kernel
//     of NetWare 2.2.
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
//     MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU
//     Lesser General Public License for more details.
//
//     You should have received a copy of the GNU Lesser General Public
//     License along with this library; if not, see <http://www.gnu.org/licenses/>.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/

using System;
using System.Collections.Generic;
using System.Text;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Partition = Aaru.CommonTypes.Partition;

namespace Aaru.Filesystems;

/// <inheritdoc />
public sealed partial class NWFS286
{
    /// <summary>Reads NetWare sectors, numbered from the NetWare base of the disk</summary>
    /// <param name="imagePlugin">Image to read from</param>
    /// <param name="diskBase">Image sector that is NetWare sector 0</param>
    /// <param name="sector">First NetWare sector</param>
    /// <param name="count">Sectors to read</param>
    /// <param name="data">The sectors contents</param>
    /// <returns>Error number</returns>
    static ErrorNumber ReadSectors(IMediaImage imagePlugin, ulong diskBase, ulong sector, uint count, out byte[] data)
    {
        data = null;

        if(count == 0 || diskBase + sector + count > imagePlugin.Info.Sectors) return ErrorNumber.InvalidArgument;

        ErrorNumber errno = imagePlugin.ReadSectors(diskBase + sector, false, count, out data, out _);

        if(errno != ErrorNumber.NoError) return errno;

        return data.Length < count * SECTOR_SIZE ? ErrorNumber.InvalidArgument : ErrorNumber.NoError;
    }

    /// <summary>Gets a string padded with NULs from a buffer</summary>
    /// <param name="buffer">Buffer</param>
    /// <param name="offset">Offset of the string</param>
    /// <param name="length">Bytes the string takes</param>
    /// <param name="encoding">Encoding of the string</param>
    /// <returns>The string, up to the first NUL</returns>
    static string GetString(byte[] buffer, int offset, int length, Encoding encoding)
    {
        int end = Array.IndexOf(buffer, (byte)0, offset, length);

        return encoding.GetString(buffer, offset, (end < 0 ? offset + length : end) - offset);
    }

    /// <summary>Reads the structures that describe the disk a partition is on</summary>
    /// <param name="imagePlugin">Image to read from</param>
    /// <param name="partition">The NetWare partition</param>
    /// <param name="encoding">Encoding of the volume names</param>
    /// <param name="disk">The disk</param>
    /// <returns>Error number</returns>
    static ErrorNumber ReadDisk(IMediaImage imagePlugin, Partition partition, Encoding encoding, out DiskInfo disk)
    {
        disk = null;

        if(imagePlugin.Info.SectorSize != SECTOR_SIZE || partition.Start > partition.End)
            return ErrorNumber.InvalidArgument;

        // The partition boot record clears the low bits of the start of the partition to find NetWare sector 0
        ulong diskBase = partition.Start & ~BASE_ALIGNMENT_MASK;

        ErrorNumber errno = ReadSectors(imagePlugin, diskBase, CONTROL_SECTOR, 1, out byte[] control);

        if(errno != ErrorNumber.NoError) return errno;

        bool stamped = BitConverter.ToUInt16(control, DRIVE_STAMP_OFFSET)     == DRIVE_STAMP1 &&
                       BitConverter.ToUInt16(control, DRIVE_STAMP_OFFSET + 2) == DRIVE_STAMP2;

        errno = ReadSectors(imagePlugin, diskBase, VIT_SECTOR, VIT_PART_SECTORS, out byte[] vit);

        if(errno != ErrorNumber.NoError) return errno;

        bool newVit = BitConverter.ToUInt16(vit, 0) == 0 && BitConverter.ToUInt16(vit, 2) == VIT_NEW_SIGNATURE;

        // Disks the server has not mounted yet lack the stamp, but the new table has its own signature
        if(!newVit && !stamped) return ErrorNumber.InvalidArgument;

        if(newVit)
        {
            byte[] whole = new byte[VIT_NEW_PARTS * VIT_PART_SECTORS * SECTOR_SIZE];

            Array.Copy(vit, 0, whole, 0, vit.Length);

            for(uint part = 1; part < VIT_NEW_PARTS; part++)
            {
                errno = ReadSectors(imagePlugin,
                                    diskBase,
                                    VIT_SECOND_SECTOR + (part - 1) * VIT_PART_SECTORS,
                                    VIT_PART_SECTORS,
                                    out byte[] more);

                if(errno != ErrorNumber.NoError) return errno;

                Array.Copy(more, 0, whole, part * VIT_PART_SECTORS * SECTOR_SIZE, more.Length);
            }

            vit = whole;
        }

        errno = ParseVolumes(vit, newVit, encoding, out List<VolumeInfo> volumes);

        if(errno != ErrorNumber.NoError) return errno;

        ulong diskBlocks = (partition.End + 1 - diskBase) / SECTORS_PER_BLOCK;

        foreach(VolumeInfo volume in volumes)
            if(volume.Start + volume.Blocks > diskBlocks)
                return ErrorNumber.InvalidArgument;

        errno = ReadRedirections(imagePlugin,
                                 diskBase,
                                 out uint hotFixStart,
                                 out ushort hotFixBlocks,
                                 out Dictionary<uint, uint> redirections);

        if(errno != ErrorNumber.NoError) return errno;

        disk = new DiskInfo
        {
            Base         = diskBase,
            Stamped      = stamped,
            NewVit       = newVit,
            HotFixStart  = hotFixStart,
            HotFixBlocks = hotFixBlocks,
            Redirections = redirections,
            Volumes      = volumes
        };

        return ErrorNumber.NoError;
    }

    /// <summary>Gets the volumes in the volume information table</summary>
    /// <param name="vit">The volume information table</param>
    /// <param name="newVit">Whether it is in the new format</param>
    /// <param name="encoding">Encoding of the volume names</param>
    /// <param name="volumes">The volumes</param>
    /// <returns>Error number</returns>
    static ErrorNumber ParseVolumes(byte[] vit, bool newVit, Encoding encoding, out List<VolumeInfo> volumes)
    {
        volumes = [];

        int    position = newVit ? 4 : 0;
        ushort count    = BitConverter.ToUInt16(vit, position);

        if(count is 0 or > MAX_VOLUMES) return ErrorNumber.InvalidArgument;

        position += 2;

        // The new format packs the volumes one after the other from block 4, the old one gives their start
        uint start = FIRST_VOLUME_BLOCK;

        for(int i = 0; i < count; i++)
        {
            if(position + VOLUME_NAME_LENGTH + 6 > vit.Length) return ErrorNumber.InvalidArgument;

            string name = GetString(vit, position, VOLUME_NAME_LENGTH, encoding);

            position += VOLUME_NAME_LENGTH;

            if(!newVit)
            {
                start    =  BitConverter.ToUInt16(vit, position);
                position += 2;
            }

            ushort blocks          = BitConverter.ToUInt16(vit, position);
            byte   directoryBlocks = vit[position + 2];

            position += 4;

            if(string.IsNullOrWhiteSpace(name) || blocks is 0 or > MAX_VOLUME_BLOCKS || directoryBlocks == 0)
                return ErrorNumber.InvalidArgument;

            int fatBlocks = (blocks + FAT_ENTRIES_PER_BLOCK - 1) / FAT_ENTRIES_PER_BLOCK;

            if(position + (directoryBlocks + fatBlocks) * 4 > vit.Length) return ErrorNumber.InvalidArgument;

            ushort[] ReadList(int length)
            {
                ushort[] list = new ushort[length];

                for(int j = 0; j < length; j++, position += 2)
                {
                    list[j] = BitConverter.ToUInt16(vit, position);

                    if(list[j] >= blocks) return null;
                }

                return list;
            }

            ushort[] directory     = ReadList(directoryBlocks);
            ushort[] directoryCopy = ReadList(directoryBlocks);
            ushort[] fat           = ReadList(fatBlocks);
            ushort[] fatCopy       = ReadList(fatBlocks);

            if(directory is null || directoryCopy is null || fat is null || fatCopy is null)
                return ErrorNumber.InvalidArgument;

            volumes.Add(new VolumeInfo
            {
                Name          = name,
                Start         = start,
                Blocks        = blocks,
                Directory     = directory,
                DirectoryCopy = directoryCopy,
                Fat           = fat,
                FatCopy       = fatCopy
            });

            start += blocks;
        }

        return ErrorNumber.NoError;
    }

    /// <summary>Reads the table of blocks moved to the hot fix area</summary>
    /// <param name="imagePlugin">Image to read from</param>
    /// <param name="diskBase">Image sector that is NetWare sector 0</param>
    /// <param name="hotFixStart">First block of the hot fix area, 0 if there is no hot fix header</param>
    /// <param name="hotFixBlocks">Blocks in the hot fix area</param>
    /// <param name="redirections">Blocks moved to the hot fix area, by the physical block they replace</param>
    /// <returns>Error number</returns>
    static ErrorNumber ReadRedirections(IMediaImage imagePlugin,  ulong diskBase, out uint hotFixStart,
                                        out ushort  hotFixBlocks, out Dictionary<uint, uint> redirections)
    {
        hotFixStart  = 0;
        hotFixBlocks = 0;
        redirections = [];

        ErrorNumber errno = ReadSectors(imagePlugin, diskBase, REDIRECT_SECTOR, 1, out byte[] header);

        if(errno != ErrorNumber.NoError) return errno;

        if(BitConverter.ToUInt64(header, 0) != REDIRECT_SIGNATURE) return ErrorNumber.NoError;

        uint lowTable  = BitConverter.ToUInt32(header, 0x08);
        uint highTable = BitConverter.ToUInt32(header, 0x0C);

        hotFixStart  = BitConverter.ToUInt32(header, 0x20);
        hotFixBlocks = BitConverter.ToUInt16(header, 0x24);

        // Each entry has its low half in one block and its high half in another
        errno = ReadSectors(imagePlugin,
                            diskBase,
                            (ulong)lowTable * SECTORS_PER_BLOCK,
                            SECTORS_PER_BLOCK,
                            out byte[] low);

        if(errno != ErrorNumber.NoError) return errno;

        errno = ReadSectors(imagePlugin,
                            diskBase,
                            (ulong)highTable * SECTORS_PER_BLOCK,
                            SECTORS_PER_BLOCK,
                            out byte[] high);

        if(errno != ErrorNumber.NoError) return errno;

        int entries = Math.Min((int)hotFixBlocks, MAX_REDIRECTIONS);

        for(int i = 0; i < entries; i++)
        {
            uint moved = (uint)(BitConverter.ToUInt16(low, i * 2) | BitConverter.ToUInt16(high, i * 2) << 16);

            // 0 is free, 0xFFFFFFFF the blocks of the tables themselves
            if(moved == 0 || moved >= hotFixStart) continue;

            redirections[moved] = hotFixStart + (uint)i;
        }

        return ErrorNumber.NoError;
    }

    /// <summary>Reads a block of the mounted volume</summary>
    /// <param name="block">Volume block</param>
    /// <param name="data">The block contents</param>
    /// <returns>Error number</returns>
    ErrorNumber ReadBlock(ushort block, out byte[] data)
    {
        data = null;

        if(block >= _volume.Blocks) return ErrorNumber.InvalidArgument;

        uint physical = _volume.Start + block;

        if(_disk.Redirections.TryGetValue(physical, out uint moved)) physical = moved;

        return ReadSectors(_imagePlugin, _disk.Base, (ulong)physical * SECTORS_PER_BLOCK, SECTORS_PER_BLOCK, out data);
    }

    /// <summary>Reads blocks of the mounted volume, one after the other</summary>
    /// <param name="blocks">Volume blocks</param>
    /// <param name="data">Their contents</param>
    /// <returns>Error number</returns>
    ErrorNumber ReadBlocks(ushort[] blocks, out byte[] data)
    {
        data = new byte[blocks.Length * BLOCK_SIZE];

        for(int i = 0; i < blocks.Length; i++)
        {
            ErrorNumber errno = ReadBlock(blocks[i], out byte[] block);

            if(errno != ErrorNumber.NoError) return errno;

            Array.Copy(block, 0, data, i * BLOCK_SIZE, BLOCK_SIZE);
        }

        return ErrorNumber.NoError;
    }
}