// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Helpers.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disc image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Contains helpers for Xbox 360 Secure Virtual Optical Disc (SVOD) images.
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
using System.IO;
using System.Text;
using Aaru.CommonTypes.Interfaces;
using Aaru.Helpers;

namespace Aaru.Images;

public sealed partial class Svod
{
    /// <summary>Reads and validates the package header and its SVOD volume descriptor</summary>
    /// <param name="imageFilter">Filter of the header file</param>
    /// <param name="header">Decoded package header</param>
    /// <param name="descriptor">Decoded SVOD volume descriptor</param>
    /// <returns><c>true</c> if the file is a SVOD package header</returns>
    static bool ReadHeader(IFilter imageFilter, out Package header, out VolumeDescriptor descriptor)
    {
        header     = default(Package);
        descriptor = default(VolumeDescriptor);

        Stream stream = imageFilter.GetDataForkStream();
        int    size   = Marshal.SizeOf<Package>();

        if(stream.Length < size) return false;

        var buffer = new byte[size];
        stream.Seek(0, SeekOrigin.Begin);

        if(stream.EnsureRead(buffer, 0, size) != size) return false;

        header = Marshal.ByteArrayToStructureBigEndian<Package>(buffer);

        if(header.Magic is not (PackageMagic.Console or PackageMagic.Live or PackageMagic.Microsoft)) return false;

        if(header.Metadata.DescriptorType != DESCRIPTOR_TYPE_SVOD) return false;

        descriptor = DecodeVolumeDescriptor(header.Metadata.VolumeDescriptor);

        return descriptor.Length == VOLUME_DESCRIPTOR_LENGTH && header.Metadata.DataFileCount > 0;
    }

    /// <summary>Decodes the SVOD volume descriptor</summary>
    /// <param name="buffer">Volume descriptor bytes from the package metadata</param>
    /// <returns>Decoded volume descriptor</returns>
    static VolumeDescriptor DecodeVolumeDescriptor(byte[] buffer)
    {
        var descriptor = new VolumeDescriptor
        {
            Length                 = buffer[0],
            BlockCacheElementCount = buffer[1],
            WorkerThreadProcessor  = buffer[2],
            WorkerThreadPriority   = buffer[3],
            TopHash                = new byte[HASH_SIZE],
            DeviceFeatures         = buffer[0x18],
            DataBlockCount         = (uint)(buffer[0x19] << 16 | buffer[0x1A] << 8 | buffer[0x1B]),
            DataBlockOffset        = (uint)(buffer[0x1E] << 16 | buffer[0x1D] << 8 | buffer[0x1C])
        };

        Array.Copy(buffer, 4, descriptor.TopHash, 0, HASH_SIZE);

        return descriptor;
    }

    /// <summary>Gets the path of a data file</summary>
    /// <param name="imageFilter">Filter of the header file</param>
    /// <param name="index">Data file number</param>
    /// <returns>Path to the data file</returns>
    static string GetDataFilePath(IFilter imageFilter, int index) =>
        Path.Combine(imageFilter.ParentFolder,
                     imageFilter.Filename + DATA_FOLDER_SUFFIX,
                     string.Format(DATA_FILE_FORMAT, index));

    /// <summary>Maps a GDF sector to the data block holding it</summary>
    /// <param name="sectorAddress">GDF sector</param>
    /// <param name="dataBlock">Data block holding the sector</param>
    /// <returns><c>true</c> if the sector is stored in the image, <c>false</c> if it was left out of it</returns>
    bool SectorToDataBlock(ulong sectorAddress, out uint dataBlock)
    {
        dataBlock = 0;
        ulong gdfBlock = sectorAddress / SECTORS_PER_BLOCK;

        if(_enhancedLayout)
        {
            // The first data block holds the GDF volume descriptor, the rest start at the data block offset
            if(gdfBlock == VD_BLOCK) return true;

            if(gdfBlock < _dataBlockOffset || gdfBlock >= _dataBlockOffset + (ulong)_dataBlockCount) return false;

            dataBlock = (uint)(gdfBlock - _dataBlockOffset + 1);

            return true;
        }

        // Otherwise the data is stored from the data block offset, usually the partition start or the volume descriptor
        if(gdfBlock < _dataBlockOffset || gdfBlock >= _dataBlockOffset + (ulong)_dataBlockCount) return false;

        dataBlock = (uint)(gdfBlock - _dataBlockOffset);

        return true;
    }

    /// <summary>Gets the position of a data block and of the level 0 hash block that hashes it</summary>
    /// <param name="dataBlock">Data block</param>
    /// <param name="fileIndex">Data file holding the block</param>
    /// <param name="blockPosition">Position of the data block in the data file</param>
    /// <param name="hashPosition">Position of the block hash in the data file</param>
    static void GetDataBlockPosition(uint     dataBlock, out int fileIndex, out long blockPosition,
                                     out long hashPosition)
    {
        fileIndex = (int)(dataBlock / BLOCKS_PER_FILE);
        uint local = dataBlock % BLOCKS_PER_FILE;
        uint group = local     / BLOCKS_PER_GROUP;
        uint entry = local     % BLOCKS_PER_GROUP;

        long hashBlock = BLOCK_SIZE + (long)group * GROUP_SIZE;

        hashPosition  = hashBlock + entry             * HASH_SIZE;
        blockPosition = hashBlock + BLOCK_SIZE + (long)entry * BLOCK_SIZE;
    }

    /// <summary>Reads a whole data block</summary>
    /// <param name="dataBlock">Data block</param>
    /// <param name="buffer">Data block contents</param>
    /// <returns><c>true</c> if the block could be read</returns>
    bool ReadDataBlock(uint dataBlock, out byte[] buffer)
    {
        buffer = null;
        GetDataBlockPosition(dataBlock, out int fileIndex, out long blockPosition, out _);

        if(fileIndex >= _dataStreams.Length) return false;

        Stream stream = _dataStreams[fileIndex];

        if(blockPosition + BLOCK_SIZE > stream.Length) return false;

        buffer = new byte[BLOCK_SIZE];
        stream.Seek(blockPosition, SeekOrigin.Begin);

        return stream.EnsureRead(buffer, 0, BLOCK_SIZE) == BLOCK_SIZE;
    }

    /// <summary>Decodes a NUL padded UTF-16 big-endian string</summary>
    /// <param name="buffer">String bytes</param>
    /// <returns>Decoded string</returns>
    static string DecodeString(byte[] buffer)
    {
        if(buffer is null) return null;

        string decoded = Encoding.BigEndianUnicode.GetString(buffer);
        int    nul     = decoded.IndexOf('\0');

        return (nul >= 0 ? decoded[..nul] : decoded).Trim();
    }
}