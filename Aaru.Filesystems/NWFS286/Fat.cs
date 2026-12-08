// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Fat.cs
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
using Aaru.CommonTypes.Enums;
using Aaru.Logging;

namespace Aaru.Filesystems;

/// <inheritdoc />
public sealed partial class NWFS286
{
    /// <summary>Loads the FAT of the mounted volume, falling back to its copy</summary>
    /// <returns>Error number</returns>
    ErrorNumber LoadFat()
    {
        ErrorNumber errno = ReadBlocks(_volume.Fat, out byte[] fat);

        if(errno != ErrorNumber.NoError)
        {
            AaruLogging.Debug(MODULE_NAME, "Error reading the FAT, trying its copy: {0}", errno);

            errno = ReadBlocks(_volume.FatCopy, out fat);

            if(errno != ErrorNumber.NoError) return errno;
        }

        _fatSequence = new ushort[_volume.Blocks];
        _fatNext     = new ushort[_volume.Blocks];

        // Each entry has the position of the block in its file, then the next block
        for(int i = 0; i < _volume.Blocks; i++)
        {
            _fatSequence[i] = BitConverter.ToUInt16(fat, i * 4);
            _fatNext[i]     = BitConverter.ToUInt16(fat, i * 4 + 2);
        }

        return ErrorNumber.NoError;
    }

    /// <summary>Gets the blocks of a file</summary>
    /// <param name="first">First block, <see cref="END_OF_CHAIN" /> for an empty file</param>
    /// <param name="length">Size of the file</param>
    /// <param name="stream">The blocks</param>
    /// <returns>Error number</returns>
    ErrorNumber GetStream(ushort first, long length, out DataStream stream)
    {
        Dictionary<uint, ushort> blocks = [];

        ushort block = first;

        while(block != END_OF_CHAIN)
        {
            if(block >= _volume.Blocks || blocks.Count >= _volume.Blocks)
            {
                AaruLogging.Debug(MODULE_NAME, "Broken chain starting at {0}", first);

                stream = null;

                return ErrorNumber.InvalidArgument;
            }

            // Blocks go where their position says, so a hole in the chain reads as zeroes
            blocks[_fatSequence[block]] = block;
            block                       = _fatNext[block];
        }

        stream = new DataStream
        {
            Length = length,
            Blocks = blocks
        };

        return ErrorNumber.NoError;
    }

    /// <summary>Reads a block of a file</summary>
    /// <param name="stream">The blocks of the file</param>
    /// <param name="index">Position of the block in the file</param>
    /// <param name="data">The block, zeroes if the file has none there</param>
    /// <returns>Error number</returns>
    ErrorNumber ReadStreamBlock(DataStream stream, uint index, out byte[] data)
    {
        if(stream.Blocks.TryGetValue(index, out ushort block)) return ReadBlock(block, out data);

        data = new byte[BLOCK_SIZE];

        return ErrorNumber.NoError;
    }

    /// <summary>Reads a whole file</summary>
    /// <param name="stream">The blocks of the file</param>
    /// <param name="data">The file contents</param>
    /// <returns>Error number</returns>
    ErrorNumber ReadStream(DataStream stream, out byte[] data)
    {
        data = null;

        if(stream.Length is < 0 or > int.MaxValue) return ErrorNumber.InvalidArgument;

        data = new byte[stream.Length];

        for(long offset = 0; offset < data.Length; offset += BLOCK_SIZE)
        {
            ErrorNumber errno = ReadStreamBlock(stream, (uint)(offset / BLOCK_SIZE), out byte[] block);

            if(errno != ErrorNumber.NoError) return errno;

            Array.Copy(block, 0, data, offset, Math.Min(BLOCK_SIZE, data.Length - offset));
        }

        return ErrorNumber.NoError;
    }

    /// <summary>Counts the free blocks of the mounted volume</summary>
    /// <returns>Free blocks</returns>
    ulong CountFreeBlocks()
    {
        ulong free = 0;

        for(int i = 0; i < _volume.Blocks; i++)
            if(_fatSequence[i] == 0 && _fatNext[i] == 0)
                free++;

        return free;
    }
}