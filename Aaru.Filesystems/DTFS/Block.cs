// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Block.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : SCO DeskTop File System plugin.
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
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.Logging;
using Partition = Aaru.CommonTypes.Partition;

namespace Aaru.Filesystems;

/// <inheritdoc />
public sealed partial class DTFS
{
    /// <summary>Reads consecutive 512 byte blocks of a volume</summary>
    /// <param name="imagePlugin">Image to read from</param>
    /// <param name="partition">Partition that holds the volume</param>
    /// <param name="block">First block, relative to the partition</param>
    /// <param name="count">Blocks to read</param>
    /// <param name="data">The blocks contents</param>
    /// <returns>Error number</returns>
    static ErrorNumber ReadBlocks(IMediaImage imagePlugin, Partition partition, ulong block, uint count,
                                  out byte[] data)
    {
        data = null;

        if(count == 0) return ErrorNumber.InvalidArgument;

        uint  sectorSize = imagePlugin.Info.SectorSize;
        ulong byteOffset = block * BLOCK_SIZE;
        uint  length     = count * BLOCK_SIZE;
        ulong sector     = byteOffset / sectorSize;
        int   inSector   = (int)(byteOffset % sectorSize);
        uint  sectors    = (uint)((inSector + length + sectorSize - 1) / sectorSize);

        if(partition.Start + sector + sectors - 1 > partition.End) return ErrorNumber.InvalidArgument;

        ErrorNumber errno = imagePlugin.ReadSectors(partition.Start + sector, false, sectors, out byte[] buffer, out _);

        if(errno != ErrorNumber.NoError) return errno;

        if(buffer.Length < inSector + length) return ErrorNumber.InvalidArgument;

        if(inSector == 0 && buffer.Length == length)
        {
            data = buffer;

            return ErrorNumber.NoError;
        }

        data = new byte[length];
        Array.Copy(buffer, inSector, data, 0, length);

        return ErrorNumber.NoError;
    }

    /// <summary>Reads consecutive blocks of the mounted volume</summary>
    /// <param name="block">First block</param>
    /// <param name="count">Blocks to read</param>
    /// <param name="data">The blocks contents</param>
    /// <returns>Error number</returns>
    ErrorNumber ReadBlocks(ulong block, uint count, out byte[] data)
    {
        data = null;

        if(block + count > _superBlock.s_nblock) return ErrorNumber.InvalidArgument;

        return ReadBlocks(_imagePlugin, _partition, block, count, out data);
    }

    /// <summary>Reads the current copy of a tree node or leaf</summary>
    /// <param name="block">Tree block</param>
    /// <param name="vts">Version time stamp of the dnode that owns the tree</param>
    /// <param name="node">The node or leaf</param>
    /// <returns>Error number</returns>
    ErrorNumber ReadTreeNode(uint block, uint vts, out byte[] node)
    {
        node = null;

        ErrorNumber errno = ReadBlocks(block, 1, out byte[] data);

        if(errno != ErrorNumber.NoError) return errno;

        // Each tree block keeps two copies of the node, the current one is the newest that is not newer than the dnode
        uint first  = BitConverter.ToUInt32(data, 0);
        uint second = BitConverter.ToUInt32(data, TREE_NODE_SIZE);
        int  offset;

        if(vts < first)
        {
            if(vts < second)
            {
                AaruLogging.Debug(MODULE_NAME, "Tree block {0} has no copy for version {1}", block, vts);

                return ErrorNumber.InvalidArgument;
            }

            offset = TREE_NODE_SIZE;
        }
        else
            offset = vts < second || second <= first ? 0 : TREE_NODE_SIZE;

        node = new byte[TREE_NODE_SIZE];
        Array.Copy(data, offset, node, 0, TREE_NODE_SIZE);

        return ErrorNumber.NoError;
    }

    /// <summary>Reads a block descriptor</summary>
    /// <param name="data">Buffer holding the descriptor</param>
    /// <param name="offset">Offset of the descriptor</param>
    /// <returns>The segment it describes</returns>
    static Segment ReadSegment(byte[] data, int offset)
    {
        return new Segment
        {
            Offset       = BitConverter.ToInt32(data, offset),
            Address      = BitConverter.ToUInt32(data, offset + 4),
            Uncompressed = BitConverter.ToUInt32(data, offset + 8),
            Stored       = BitConverter.ToUInt16(data, offset + 12),
            Blocks       = data[offset + 14],
            Flags        = data[offset + 15]
        };
    }

    /// <summary>Gets the segments of a file walking its tree</summary>
    /// <param name="dnode">Dnode of the file</param>
    /// <param name="segments">Current segments, sorted by offset</param>
    /// <returns>Error number</returns>
    ErrorNumber GetSegments(Dnode dnode, out List<Segment> segments)
    {
        segments = [];

        int levels = dnode.od_leaflev;
        int count  = dnode.od_end & DNODE_END_MASK;

        if(levels > MAX_LEVELS) return ErrorNumber.InvalidArgument;

        if(levels <= 1)
        {
            if(count > ROOT_LEAF_DESCRIPTORS) return ErrorNumber.InvalidArgument;

            for(int i = 0; i < count; i++) segments.Add(ReadSegment(dnode.od_data, i * DESCRIPTOR_SIZE));
        }
        else
        {
            if(count > ROOT_NODE_ELEMENTS) return ErrorNumber.InvalidArgument;

            for(int i = 0; i < count; i++)
            {
                uint child = BitConverter.ToUInt32(dnode.od_data, i * ELEMENT_SIZE + 4);

                ErrorNumber errno = WalkTree(child, levels - 1, dnode.od_vts, segments);

                if(errno != ErrorNumber.NoError) return errno;
            }
        }

        // Older versions of the data are left in the tree until they are freed
        segments.RemoveAll(s => (s.Flags & DESCRIPTOR_LEFTOVER) != 0);
        segments.Sort((a, b) => a.Offset.CompareTo(b.Offset));

        return ErrorNumber.NoError;
    }

    /// <summary>Walks a tree block, adding the segments of its leaves</summary>
    /// <param name="block">Tree block</param>
    /// <param name="level">Level of the block, 1 for a leaf</param>
    /// <param name="vts">Version time stamp of the dnode that owns the tree</param>
    /// <param name="segments">Segments found</param>
    /// <returns>Error number</returns>
    ErrorNumber WalkTree(uint block, int level, uint vts, List<Segment> segments)
    {
        ErrorNumber errno = ReadTreeNode(block, vts, out byte[] node);

        if(errno != ErrorNumber.NoError)
        {
            AaruLogging.Debug(MODULE_NAME, "Error reading tree block {0}: {1}", block, errno);

            return errno;
        }

        int count = node[TREE_COUNT_OFFSET];

        if(level == 1)
        {
            if(count > LEAF_DESCRIPTORS) return ErrorNumber.InvalidArgument;

            for(int i = 0; i < count; i++)
                segments.Add(ReadSegment(node, TREE_ENTRIES_OFFSET + i * DESCRIPTOR_SIZE));

            return ErrorNumber.NoError;
        }

        if(count > NODE_ELEMENTS) return ErrorNumber.InvalidArgument;

        for(int i = 0; i < count; i++)
        {
            uint child = BitConverter.ToUInt32(node, TREE_ENTRIES_OFFSET + i * ELEMENT_SIZE + 4);

            errno = WalkTree(child, level - 1, vts, segments);

            if(errno != ErrorNumber.NoError) return errno;
        }

        return ErrorNumber.NoError;
    }
}