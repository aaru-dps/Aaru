// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Block.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : SCO High Throughput File System plugin.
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
public sealed partial class HTFS
{
    /// <summary>Reads bytes of a volume</summary>
    /// <param name="imagePlugin">Image to read from</param>
    /// <param name="partition">Partition that holds the volume</param>
    /// <param name="byteOffset">Offset in bytes, relative to the partition</param>
    /// <param name="length">Bytes to read</param>
    /// <param name="data">The bytes read</param>
    /// <returns>Error number</returns>
    static ErrorNumber ReadBytes(IMediaImage imagePlugin, Partition partition, ulong byteOffset, uint length,
                                 out byte[] data)
    {
        data = null;

        if(length == 0) return ErrorNumber.InvalidArgument;

        uint  sectorSize = imagePlugin.Info.SectorSize;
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
    ErrorNumber ReadBlocks(uint block, uint count, out byte[] data)
    {
        data = null;

        if(count == 0 || (ulong)block + count > _superBlock.s_fsize) return ErrorNumber.InvalidArgument;

        return ReadBytes(_imagePlugin, _partition, (ulong)block * _blockSize, count * _blockSize, out data);
    }

    /// <summary>Decodes a block address, the kernel keeps the type of a pending change in its upper bits</summary>
    /// <param name="address">Block address</param>
    /// <returns>Block number, 0 for a hole</returns>
    static uint DecodeAddress(uint address)
    {
        if(address == ADDRESS_UNINITIALIZED || address >> ADDRESS_TYPE_SHIFT == ADDRESS_TYPE_REMOVED) return 0;

        return address & ADDRESS_MASK;
    }

    /// <summary>Gets the blocks holding the data of a file</summary>
    /// <param name="inode">Inode of the file</param>
    /// <param name="blocks">Block of each block of the file, 0 for a hole</param>
    /// <returns>Error number</returns>
    ErrorNumber GetBlocks(Inode inode, out uint[] blocks)
    {
        ulong count = (inode.di_size + (ulong)_blockSize - 1) / _blockSize;

        blocks = new uint[count];

        if(count == 0) return ErrorNumber.NoError;

        int position = 0;

        for(int i = 0; i < DIRECT_ADDRESSES && position < blocks.Length; i++)
            blocks[position++] = DecodeAddress(inode.di_addr[i]);

        // Single, double and triple indirect blocks
        for(int level = 1; level <= 3 && position < blocks.Length; level++)
        {
            ErrorNumber errno = WalkIndirect(DecodeAddress(inode.di_addr[SINGLE_INDIRECT + level - 1]), level, blocks,
                                             ref position);

            if(errno != ErrorNumber.NoError) return errno;
        }

        if(position < blocks.Length)
            AaruLogging.Debug(MODULE_NAME, "File needs {0} blocks but only {1} can be mapped", blocks.Length, position);

        return ErrorNumber.NoError;
    }

    /// <summary>Adds the blocks mapped by an indirect block</summary>
    /// <param name="block">Indirect block, 0 for a hole</param>
    /// <param name="level">Indirection level, 1 when it holds data block addresses</param>
    /// <param name="blocks">Blocks of the file</param>
    /// <param name="position">Next block of the file to map</param>
    /// <returns>Error number</returns>
    ErrorNumber WalkIndirect(uint block, int level, uint[] blocks, ref int position)
    {
        uint perBlock = _blockSize / 4;

        if(block == 0)
        {
            // A hole covers everything this block would have mapped
            ulong covered = 1;

            for(int i = 0; i < level; i++) covered *= perBlock;

            position = (int)Math.Min((ulong)blocks.Length, (ulong)position + covered);

            return ErrorNumber.NoError;
        }

        ErrorNumber errno = ReadBlocks(block, 1, out byte[] data);

        if(errno != ErrorNumber.NoError)
        {
            AaruLogging.Debug(MODULE_NAME, "Error reading indirect block {0}: {1}", block, errno);

            return errno;
        }

        for(int i = 0; i < perBlock && position < blocks.Length; i++)
        {
            uint address = DecodeAddress(BitConverter.ToUInt32(data, i * 4));

            if(level == 1)
            {
                blocks[position++] = address;

                continue;
            }

            errno = WalkIndirect(address, level - 1, blocks, ref position);

            if(errno != ErrorNumber.NoError) return errno;
        }

        return ErrorNumber.NoError;
    }

    /// <summary>Reads part of a file</summary>
    /// <param name="blocks">Blocks of the file</param>
    /// <param name="offset">Offset in the file</param>
    /// <param name="length">Bytes to read, must be inside the file</param>
    /// <param name="buffer">Buffer to read into</param>
    /// <param name="bufferOffset">Offset in the buffer</param>
    /// <returns>Error number</returns>
    ErrorNumber ReadData(IReadOnlyList<uint> blocks, long offset, long length, byte[] buffer, long bufferOffset)
    {
        while(length > 0)
        {
            int  first   = (int)(offset / _blockSize);
            int  inBlock = (int)(offset % _blockSize);
            uint start   = blocks[first];
            int  run     = 1;

            // Read runs of consecutive blocks at once
            long wanted = (inBlock + length + _blockSize - 1) / _blockSize;

            while(run < wanted && run < 256 && first + run < blocks.Count)
            {
                uint next = blocks[first + run];

                if(start == 0 ? next != 0 : next != start + run) break;

                run++;
            }

            int toCopy = (int)Math.Min(run * _blockSize - inBlock, length);

            if(start == 0)
                Array.Clear(buffer, (int)bufferOffset, toCopy);
            else
            {
                ErrorNumber errno = ReadBlocks(start, (uint)run, out byte[] data);

                if(errno != ErrorNumber.NoError)
                {
                    AaruLogging.Debug(MODULE_NAME, "Error reading {0} blocks at {1}: {2}", run, start, errno);

                    return errno;
                }

                Array.Copy(data, inBlock, buffer, bufferOffset, toCopy);
            }

            offset       += toCopy;
            bufferOffset += toCopy;
            length       -= toCopy;
        }

        return ErrorNumber.NoError;
    }

    /// <summary>Reads all the data of a file</summary>
    /// <param name="inode">Inode of the file</param>
    /// <param name="data">File contents</param>
    /// <returns>Error number</returns>
    ErrorNumber ReadWholeFile(Inode inode, out byte[] data)
    {
        data = null;

        if(inode.di_size > int.MaxValue) return ErrorNumber.InvalidArgument;

        ErrorNumber errno = GetBlocks(inode, out uint[] blocks);

        if(errno != ErrorNumber.NoError) return errno;

        data = new byte[inode.di_size];

        return ReadData(blocks, 0, data.Length, data, 0);
    }
}