// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Verify.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disc image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Verifies Xbox 360 Secure Virtual Optical Disc (SVOD) images.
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

using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Aaru.Helpers;
using Aaru.Logging;

namespace Aaru.Images;

public sealed partial class Svod
{
    /// <summary>Checks a data block against its hash in the level 0 hash table</summary>
    /// <param name="dataBlock">Data block</param>
    /// <returns><c>true</c> if the hash matches, <c>false</c> if not, <c>null</c> if it could not be read</returns>
    bool? VerifyDataBlock(uint dataBlock)
    {
        GetDataBlockPosition(dataBlock, out int fileIndex, out _, out long hashPosition);

        if(!ReadDataBlock(dataBlock, out byte[] block)) return null;

        Stream stream = _dataStreams[fileIndex];
        var    hash   = new byte[HASH_SIZE];
        stream.Seek(hashPosition, SeekOrigin.Begin);

        if(stream.EnsureRead(hash, 0, HASH_SIZE) != HASH_SIZE) return null;

        return SHA1.HashData(block).SequenceEqual(hash);
    }

    /// <summary>Reads a hash block and checks it against an expected hash</summary>
    /// <param name="stream">Data file</param>
    /// <param name="position">Position of the hash block</param>
    /// <param name="expected">Expected hash</param>
    /// <param name="block">Hash block contents</param>
    /// <returns><c>true</c> if the hash matches, <c>false</c> if not, <c>null</c> if it could not be read</returns>
    static bool? VerifyHashBlock(Stream stream, long position, byte[] expected, out byte[] block)
    {
        block = null;

        if(position + BLOCK_SIZE > stream.Length) return null;

        block = new byte[BLOCK_SIZE];
        stream.Seek(position, SeekOrigin.Begin);

        if(stream.EnsureRead(block, 0, BLOCK_SIZE) != BLOCK_SIZE) return null;

        return SHA1.HashData(block).SequenceEqual(expected);
    }

#region IOpticalMediaImage Members

    /// <inheritdoc />
    public bool? VerifySector(ulong sectorAddress)
    {
        if(sectorAddress >= _imageInfo.Sectors) return null;

        return SectorToDataBlock(sectorAddress, out uint dataBlock) ? VerifyDataBlock(dataBlock) : null;
    }

    /// <inheritdoc />
    public bool? VerifySectors(ulong           sectorAddress, uint length, out List<ulong> failingLbas,
                               out List<ulong> unknownLbas)
    {
        failingLbas = [];
        unknownLbas = [];

        uint  lastBlock  = uint.MaxValue;
        bool? lastResult = null;

        for(ulong i = 0; i < length; i++)
        {
            ulong sector = sectorAddress + i;
            bool? result = null;

            if(sector < _imageInfo.Sectors && SectorToDataBlock(sector, out uint dataBlock))
            {
                // Both sectors of a data block share its hash
                if(dataBlock != lastBlock)
                {
                    lastBlock  = dataBlock;
                    lastResult = VerifyDataBlock(dataBlock);
                }

                result = lastResult;
            }

            switch(result)
            {
                case false:
                    failingLbas.Add(sector);

                    break;
                case null:
                    unknownLbas.Add(sector);

                    break;
            }
        }

        if(failingLbas.Count > 0) return false;

        return unknownLbas.Count > 0 ? null : true;
    }

    /// <inheritdoc />
    public bool? VerifySectors(ulong           sectorAddress, uint length, uint track, out List<ulong> failingLbas,
                               out List<ulong> unknownLbas) =>
        VerifySectors(sectorAddress, length, out failingLbas, out unknownLbas);

#endregion

#region IVerifiableImage Members

    /// <inheritdoc />
    public bool? VerifyMediaImage()
    {
        // Each data file master hash block is hashed by the top hash or by the previous master hash block
        byte[] expectedMaster = _topHash;
        ulong  storedBlocks   = _dataBlockCount + (_enhancedLayout ? 1UL : 0UL);

        for(var fileIndex = 0; fileIndex < _dataStreams.Length; fileIndex++)
        {
            Stream stream = _dataStreams[fileIndex];

            bool? masterResult = VerifyHashBlock(stream, 0, expectedMaster, out byte[] master);

            if(masterResult is null) return null;

            if(masterResult == false)
            {
                AaruLogging.Debug(MODULE_NAME, "Master hash block of data file {0} does not match", fileIndex);

                return false;
            }

            ulong firstBlock = (ulong)fileIndex * BLOCKS_PER_FILE;

            if(firstBlock >= storedBlocks) break;

            ulong blocksInFile = storedBlocks - firstBlock;

            if(blocksInFile > BLOCKS_PER_FILE) blocksInFile = BLOCKS_PER_FILE;

            var groups = (int)((blocksInFile + BLOCKS_PER_GROUP - 1) / BLOCKS_PER_GROUP);

            for(var group = 0; group < groups; group++)
            {
                long hashBlockPosition = BLOCK_SIZE + (long)group * GROUP_SIZE;

                bool? groupResult = VerifyHashBlock(stream,
                                                    hashBlockPosition,
                                                    master[(group * HASH_SIZE)..((group + 1) * HASH_SIZE)],
                                                    out byte[] hashBlock);

                if(groupResult is null) return null;

                if(groupResult == false)
                {
                    AaruLogging.Debug(MODULE_NAME, "Hash block {0} of data file {1} does not match", group, fileIndex);

                    return false;
                }

                ulong blocksInGroup = blocksInFile - (ulong)group * BLOCKS_PER_GROUP;

                if(blocksInGroup > BLOCKS_PER_GROUP) blocksInGroup = BLOCKS_PER_GROUP;

                for(var entry = 0; entry < (int)blocksInGroup; entry++)
                {
                    bool? blockResult = VerifyHashBlock(stream,
                                                        hashBlockPosition + BLOCK_SIZE + (long)entry * BLOCK_SIZE,
                                                        hashBlock[(entry * HASH_SIZE)..((entry + 1) * HASH_SIZE)],
                                                        out _);

                    if(blockResult is null) return null;

                    if(blockResult != false) continue;

                    AaruLogging.Debug(MODULE_NAME,
                                      "Data block {0} of data file {1} does not match",
                                      group * BLOCKS_PER_GROUP + entry,
                                      fileIndex);

                    return false;
                }
            }

            // The entry after the last group hashes the master hash block of the next data file
            expectedMaster = master[(GROUPS_PER_FILE * HASH_SIZE)..((GROUPS_PER_FILE + 1) * HASH_SIZE)];
        }

        return true;
    }

#endregion
}