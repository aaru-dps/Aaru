// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Volume.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : NetWare 386 file system plugin.
//
// --[ Description ] ----------------------------------------------------------
//
//     The on-disk structures follow the NetWare file system reference written
//     by Jeff V. Merkey (Copyright © 1997-2022 Jeff V. Merkey, LGPL 2.1+).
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
using System.Linq;
using System.Text;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.Helpers;
using Partition = Aaru.CommonTypes.Partition;

namespace Aaru.Filesystems;

/// <inheritdoc />
public sealed partial class NWFS386
{
    /// <summary>"NetWare Volumes", signature of the volume table</summary>
    static readonly byte[] _volumeTableSignature = "NetWare Volumes\0"u8.ToArray();

    /// <summary>"\0Nw_PaRtItIoN", signature NetWare 4.x and later write at the start of the partition</summary>
    static readonly byte[] _partitionSignature = "\0Nw_PaRtItIoN\0\0\0"u8.ToArray();

    /// <summary>Sectors that hold a copy of the hotfix sector and of the volume table</summary>
    static readonly uint[] _copySectors = [0x20, 0x40, 0x60, 0x80];

    /// <summary>Hotfix sector of the mounted partition</summary>
    HotFixSector _hotFix;

    /// <summary>Blocks of the data area moved to the hotfix area, by data area block</summary>
    Dictionary<ulong, ulong> _redirections;

    /// <summary>Reads 512 byte sectors of a partition</summary>
    /// <param name="imagePlugin">Image to read from</param>
    /// <param name="partition">Partition</param>
    /// <param name="sector">First sector, relative to the partition</param>
    /// <param name="count">Sectors to read</param>
    /// <param name="data">The sectors contents</param>
    /// <returns>Error number</returns>
    static ErrorNumber ReadSectors(IMediaImage imagePlugin, Partition partition, ulong sector, uint count,
                                   out byte[]  data)
    {
        data = null;

        if(count == 0) return ErrorNumber.InvalidArgument;

        uint  sectorSize = imagePlugin.Info.SectorSize;
        ulong byteOffset = sector     * SECTOR_SIZE;
        ulong length     = count      * SECTOR_SIZE;
        ulong first      = byteOffset / sectorSize;
        int   inSector   = (int)(byteOffset % sectorSize);
        uint  imageCount = (uint)((ulong)inSector + length + sectorSize - 1) / sectorSize;

        if(partition.Start + first + imageCount - 1 > partition.End) return ErrorNumber.InvalidArgument;

        ErrorNumber errno =
            imagePlugin.ReadSectors(partition.Start + first, false, imageCount, out byte[] buffer, out _);

        if(errno != ErrorNumber.NoError) return errno;

        if((ulong)buffer.Length < (ulong)inSector + length) return ErrorNumber.InvalidArgument;

        if(inSector == 0 && (ulong)buffer.Length == length)
        {
            data = buffer;

            return ErrorNumber.NoError;
        }

        data = new byte[length];
        Array.Copy(buffer, inSector, data, 0, (long)length);

        return ErrorNumber.NoError;
    }

    /// <summary>Reads and checks the hotfix sector and the volume table of a partition</summary>
    /// <param name="imagePlugin">Image to read from</param>
    /// <param name="partition">Partition</param>
    /// <param name="hotFix">The hotfix sector</param>
    /// <param name="entries">The volume table entries</param>
    /// <returns>Error number</returns>
    static ErrorNumber ReadVolumeTable(IMediaImage imagePlugin, Partition partition, out HotFixSector hotFix,
                                       out List<VolumeTableEntry> entries)
    {
        hotFix  = default(HotFixSector);
        entries = null;

        if(partition.Start >= partition.End || imagePlugin.Info.SectorSize < SECTOR_SIZE)
            return ErrorNumber.InvalidArgument;

        ulong partitionSectors = (partition.End - partition.Start + 1) * imagePlugin.Info.SectorSize / SECTOR_SIZE;

        if(partitionSectors <= _copySectors[^1] + 1) return ErrorNumber.InvalidArgument;

        bool found = false;

        // The hotfix sector is followed by the mirror sector, the first good copy is used
        foreach(uint copy in _copySectors)
        {
            if(ReadSectors(imagePlugin, partition, copy, 2, out byte[] sectors) != ErrorNumber.NoError) continue;

            if(BitConverter.ToUInt64(sectors, 0)                != HOTFIX_SIGNATURE ||
               BitConverter.ToUInt64(sectors, (int)SECTOR_SIZE) != MIRROR_SIGNATURE)
                continue;

            hotFix = Marshal.ByteArrayToStructureLittleEndian<HotFixSector>(sectors, 0, (int)SECTOR_SIZE);

            if(hotFix.HotFixSize == 0 || (ulong)hotFix.HotFixSize + hotFix.TotalSectors > partitionSectors) continue;

            found = true;

            break;
        }

        if(!found) return ErrorNumber.InvalidArgument;

        // The volume table is in the data area, after the hotfix area
        foreach(uint copy in _copySectors)
        {
            if(ReadSectors(imagePlugin, partition, hotFix.HotFixSize + copy, 1, out byte[] table) !=
               ErrorNumber.NoError)
                continue;

            if(!table.AsSpan(0, _volumeTableSignature.Length).SequenceEqual(_volumeTableSignature)) continue;

            uint count = BitConverter.ToUInt32(table, _volumeTableSignature.Length);

            if(count is 0 or > MAX_VOLUME_ENTRIES) continue;

            entries = [];

            for(int i = 0; i < count; i++)
            {
                entries.Add(Marshal.ByteArrayToStructureLittleEndian<VolumeTableEntry>(table,
                                VOLUME_ENTRIES_OFFSET + i * VOLUME_ENTRY_SIZE,
                                VOLUME_ENTRY_SIZE));
            }

            return ErrorNumber.NoError;
        }

        return ErrorNumber.InvalidArgument;
    }

    /// <summary>Checks if a partition starts with the signature NetWare 4.x and later write</summary>
    /// <param name="imagePlugin">Image to read from</param>
    /// <param name="partition">Partition</param>
    /// <returns><c>true</c> if the signature is there</returns>
    static bool HasPartitionSignature(IMediaImage imagePlugin, Partition partition)
    {
        return ReadSectors(imagePlugin, partition, 0, 1, out byte[] sector) == ErrorNumber.NoError &&
               sector.AsSpan(0, _partitionSignature.Length).SequenceEqual(_partitionSignature);
    }

    /// <summary>Gets the name of a volume table entry</summary>
    /// <param name="entry">Volume table entry</param>
    /// <param name="encoding">Encoding of the name</param>
    /// <returns>The name</returns>
    static string GetVolumeName(VolumeTableEntry entry, Encoding encoding)
    {
        return StringHandlers.PascalToString(entry.VolumeName, encoding);
    }

    /// <summary>Groups the segments in a volume table by volume</summary>
    /// <param name="entries">Volume table entries</param>
    /// <param name="encoding">Encoding of the names</param>
    /// <returns>The volumes, in the order their first segment appears in the table</returns>
    static List<VolumeInfo> GetVolumes(List<VolumeTableEntry> entries, Encoding encoding)
    {
        List<VolumeInfo> volumes = [];

        foreach(IGrouping<string, VolumeTableEntry> group in entries.GroupBy(e => GetVolumeName(e, encoding)))
        {
            VolumeTableEntry first = group.First();
            uint             code  = first.VolumeSignature      & 0xFF;
            uint             count = first.VolumeSignature >> 8 & 0xFF;

            // Clusters from 4 KiB to 64 KiB
            if(code is < 3 or > 7 || count == 0) continue;

            uint blocksPerCluster = 1u << (int)(code - 3);

            Segment?[]       segments = new Segment?[count];
            VolumeTableEntry main     = first;

            foreach(VolumeTableEntry entry in group)
            {
                uint index = entry.VolumeSignature >> 16 & 0xFF;

                if(index >= count) continue;

                if(index == 0) main = entry;

                segments[index] = new Segment
                {
                    FirstBlock = (ulong)entry.SegmentClusterStart                              * blocksPerCluster,
                    Blocks     = entry.SegmentSectors / (SECTORS_PER_BLOCK * blocksPerCluster) * blocksPerCluster,
                    DataBlock  = entry.VolumeRoot                                              / SECTORS_PER_BLOCK
                };
            }

            volumes.Add(new VolumeInfo
            {
                Name             = group.Key,
                Entry            = main,
                Segments         = segments,
                ClusterSize      = blocksPerCluster * BLOCK_SIZE,
                BlocksPerCluster = blocksPerCluster,
                Complete         = segments.All(s => s.HasValue)
            });
        }

        return volumes;
    }

    /// <summary>Loads the tables of the blocks moved to the hotfix area</summary>
    /// <returns>Error number</returns>
    ErrorNumber LoadRedirections()
    {
        _redirections = [];

        uint hotFixBlocks = _hotFix.HotFixSize                            / SECTORS_PER_BLOCK;
        uint tables       = (hotFixBlocks + HOTFIX_ENTRIES_PER_BLOCK - 1) / HOTFIX_ENTRIES_PER_BLOCK;

        for(uint table = 0; table < tables && table < HOTFIX_TABLE_ENTRIES; table++)
        {
            // Redirection table, its copy, bad block bitmap, its copy
            uint sector = _hotFix.HotFixTable[table * 4];

            if(sector == 0) sector = _hotFix.HotFixTable[table * 4 + 2];

            if(sector == 0) continue;

            ErrorNumber errno = ReadSectors(_imagePlugin, _partition, sector, SECTORS_PER_BLOCK, out byte[] data);

            if(errno != ErrorNumber.NoError) return errno;

            for(uint i = 0; i < HOTFIX_ENTRIES_PER_BLOCK; i++)
            {
                uint hotFixBlock = table * HOTFIX_ENTRIES_PER_BLOCK + i;

                if(hotFixBlock >= hotFixBlocks) break;

                // The sector, in the data area, of the block moved here
                uint moved = BitConverter.ToUInt32(data, (int)(i * 4));

                if(moved is 0 or END_OF_CHAIN) continue;

                _redirections[moved / SECTORS_PER_BLOCK] = hotFixBlock;
            }
        }

        return ErrorNumber.NoError;
    }

    /// <summary>Gets the sector of a volume block</summary>
    /// <param name="block">Volume block</param>
    /// <param name="sector">Sector, relative to the partition</param>
    /// <returns>Error number</returns>
    ErrorNumber GetBlockSector(ulong block, out ulong sector)
    {
        sector = 0;

        foreach(Segment? segment in _volume.Segments)
        {
            // Segments in other partitions are not read
            if(segment is null) continue;

            if(block < segment.Value.FirstBlock || block >= segment.Value.FirstBlock + segment.Value.Blocks) continue;

            ulong dataBlock = segment.Value.DataBlock + block - segment.Value.FirstBlock;

            sector = _redirections.TryGetValue(dataBlock, out ulong moved)
                         ? moved * SECTORS_PER_BLOCK
                         : _hotFix.HotFixSize + dataBlock * SECTORS_PER_BLOCK;

            return ErrorNumber.NoError;
        }

        return _volume.Complete ? ErrorNumber.InvalidArgument : ErrorNumber.NotSupported;
    }

    /// <summary>Reads a cluster</summary>
    /// <param name="cluster">Cluster</param>
    /// <param name="data">The cluster contents</param>
    /// <returns>Error number</returns>
    ErrorNumber ReadCluster(uint cluster, out byte[] data)
    {
        data = null;

        if(cluster >= _volume.Entry.VolumeClusters) return ErrorNumber.InvalidArgument;

        ulong block = (ulong)cluster * _volume.BlocksPerCluster;

        data = new byte[_volume.ClusterSize];

        uint i = 0;

        // Reads the blocks that follow each other on the disk at once
        while(i < _volume.BlocksPerCluster)
        {
            ErrorNumber errno = GetBlockSector(block + i, out ulong start);

            if(errno != ErrorNumber.NoError) return errno;

            uint run = 1;

            while(i + run < _volume.BlocksPerCluster)
            {
                errno = GetBlockSector(block + i + run, out ulong next);

                if(errno != ErrorNumber.NoError) return errno;

                if(next != start + run * SECTORS_PER_BLOCK) break;

                run++;
            }

            errno = ReadSectors(_imagePlugin, _partition, start, run * SECTORS_PER_BLOCK, out byte[] blocks);

            if(errno != ErrorNumber.NoError) return errno;

            Array.Copy(blocks, 0, data, i * BLOCK_SIZE, run * BLOCK_SIZE);

            i += run;
        }

        return ErrorNumber.NoError;
    }
}