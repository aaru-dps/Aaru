// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Read.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Reads XPACK compressed diskette images.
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
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.Compression;
using Aaru.Helpers;
using Aaru.Logging;

namespace Aaru.Images;

public sealed partial class Xpack
{
#region IMediaImage Members

    /// <inheritdoc />
    public ErrorNumber Open(IFilter imageFilter)
    {
        Stream stream = imageFilter.GetDataForkStream();
        stream.Seek(0, SeekOrigin.Begin);

        byte[] buffer = new byte[HEADER_SIZE];
        stream.EnsureRead(buffer, 0, HEADER_SIZE);
        Header header = Marshal.ByteArrayToStructureLittleEndian<Header>(buffer);

        if(header.magic != MAGIC || header.type != DISKETTE_IMAGE) return ErrorNumber.InvalidArgument;

        AaruLogging.Debug(MODULE_NAME, "header.type = {0}",    header.type);
        AaruLogging.Debug(MODULE_NAME, "header.unknown = {0}", header.unknown);
        AaruLogging.Debug(MODULE_NAME, "header.sectors = {0}", header.sectors);

        // The first block is the system area: boot sector, FATs and root directory
        ErrorNumber errno = ReadBlock(stream, out byte[] systemArea);

        if(errno != ErrorNumber.NoError) return errno;

        if(systemArea is null || systemArea.Length < SECTOR_SIZE || systemArea.Length % SECTOR_SIZE != 0)
        {
            AaruLogging.Error(Localization.Xpack_invalid_system_area);

            return ErrorNumber.InvalidArgument;
        }

        byte[] disk = new byte[header.sectors * SECTOR_SIZE];
        ArrayHelpers.ArrayFill(disk, FORMAT_FILLER);
        Array.Copy(systemArea, 0, disk, 0, Math.Min(systemArea.Length, disk.Length));

        // XPACK reads all of this from the BIOS parameter block, and assumes one reserved sector and two FATs
        byte   sectorsPerCluster = systemArea[0x0D];
        ushort rootEntries       = BitConverter.ToUInt16(systemArea, 0x11);
        ushort totalSectors      = BitConverter.ToUInt16(systemArea, 0x13);
        ushort sectorsPerFat     = BitConverter.ToUInt16(systemArea, 0x16);
        ushort sectorsPerTrack   = BitConverter.ToUInt16(systemArea, 0x18);
        ushort heads             = BitConverter.ToUInt16(systemArea, 0x1A);
        int    firstDataSector   = (rootEntries * 32 >> 9) + sectorsPerFat * 2 + 1;

        AaruLogging.Debug(MODULE_NAME, "sectorsPerCluster = {0}", sectorsPerCluster);
        AaruLogging.Debug(MODULE_NAME, "rootEntries = {0}",       rootEntries);
        AaruLogging.Debug(MODULE_NAME, "totalSectors = {0}",      totalSectors);
        AaruLogging.Debug(MODULE_NAME, "sectorsPerFat = {0}",     sectorsPerFat);
        AaruLogging.Debug(MODULE_NAME, "firstDataSector = {0}",   firstDataSector);

        // XPACK copies 1, 2 or 4 sectors per cluster, but only advances 2 sectors per cluster for anything but 1
        int clusterSectors = sectorsPerCluster switch
                             {
                                 1 => 1,
                                 2 => 2,
                                 _ => 4
                             };

        int clusterStep = sectorsPerCluster == 1 ? 1 : 2;
        int lastCluster = (totalSectors - firstDataSector >> (sectorsPerCluster >> 1)) + 1;

        // The FAT XPACK walks is the first one, as stored in the system area
        int fatLength = Math.Min(sectorsPerFat * SECTOR_SIZE, systemArea.Length - SECTOR_SIZE);

        if(firstDataSector > header.sectors || fatLength < 0)
        {
            AaruLogging.Error(Localization.Xpack_invalid_system_area);

            return ErrorNumber.InvalidArgument;
        }

        // Then come the contents of the used clusters, one after the other, in blocks of up to 124 sectors
        byte[] block       = [];
        int    blockOffset = 0;
        bool   ended       = false;

        for(int cluster = 2; cluster <= lastCluster && !ended; cluster++)
        {
            int fatOffset = cluster * 3 / 2;

            if(fatOffset + 1 >= fatLength) break;

            int entry = BitConverter.ToUInt16(systemArea, SECTOR_SIZE + fatOffset);
            entry = (cluster & 1) == 1 ? entry >> 4 : entry & 0xFFF;

            if(entry is 0 or BAD_CLUSTER) continue;

            int sector = firstDataSector + (cluster - 2) * clusterStep;

            for(int i = 0; i < clusterSectors; i++)
            {
                if(blockOffset >= block.Length)
                {
                    errno = ReadBlock(stream, out block);

                    if(errno != ErrorNumber.NoError) return errno;

                    // The image ended before all the used clusters, as XPACK would leave the rest of the diskette
                    if(block is null)
                    {
                        AaruLogging.Debug(MODULE_NAME, Localization.Xpack_image_ends_at_cluster_0, cluster);
                        ended = true;

                        break;
                    }

                    blockOffset = 0;
                }

                if(blockOffset + SECTOR_SIZE > block.Length)
                {
                    AaruLogging.Error(Localization.Xpack_block_is_not_whole_sectors);

                    return ErrorNumber.InvalidArgument;
                }

                if((sector + i) * SECTOR_SIZE + SECTOR_SIZE <= disk.Length)
                    Array.Copy(block, blockOffset, disk, (sector + i) * SECTOR_SIZE, SECTOR_SIZE);

                blockOffset += SECTOR_SIZE;
            }
        }

        _decodedDisk = disk;

        _imageInfo.Application          = "XPACK";
        _imageInfo.CreationTime         = imageFilter.CreationTime;
        _imageInfo.LastModificationTime = imageFilter.LastWriteTime;
        _imageInfo.MediaTitle           = imageFilter.Filename;
        _imageInfo.ImageSize            = (ulong)(stream.Length - HEADER_SIZE);
        _imageInfo.Sectors              = header.sectors;
        _imageInfo.SectorSize           = SECTOR_SIZE;
        _imageInfo.MetadataMediaType    = MetadataMediaType.BlockMedia;

        if(sectorsPerTrack > 0 && heads > 0 && header.sectors % (sectorsPerTrack * heads) == 0)
        {
            _imageInfo.SectorsPerTrack = sectorsPerTrack;
            _imageInfo.Heads           = heads;
            _imageInfo.Cylinders       = (uint)(header.sectors / (sectorsPerTrack * heads));

            _imageInfo.MediaType = Geometry.GetMediaType(((ushort)_imageInfo.Cylinders, (byte)_imageInfo.Heads,
                                                          (ushort)_imageInfo.SectorsPerTrack, SECTOR_SIZE,
                                                          MediaEncoding.MFM, false));
        }
        else
            _imageInfo.MediaType = MediaType.Unknown;

        AaruLogging.Verbose(Localization.Xpack_image_contains_a_disk_of_type_0, _imageInfo.MediaType);

        return ErrorNumber.NoError;
    }

    /// <summary>Reads the next block, decompressing it if needed</summary>
    /// <param name="stream">Image stream, positioned at the block header</param>
    /// <param name="data">Contents of the block, <c>null</c> if it is the terminating block or the file ended</param>
    /// <returns>Error number</returns>
    static ErrorNumber ReadBlock(Stream stream, out byte[] data)
    {
        data = null;

        if(stream.Position + BLOCK_HEADER_SIZE > stream.Length) return ErrorNumber.NoError;

        byte[] buffer = new byte[BLOCK_HEADER_SIZE];
        stream.EnsureRead(buffer, 0, BLOCK_HEADER_SIZE);
        BlockHeader blockHeader = Marshal.ByteArrayToStructureLittleEndian<BlockHeader>(buffer);

        if(blockHeader.uncompressedLength == 0) return ErrorNumber.NoError;

        if(stream.Position + blockHeader.compressedLength > stream.Length)
        {
            AaruLogging.Error(Localization.Xpack_block_goes_beyond_end_of_file);

            return ErrorNumber.InvalidArgument;
        }

        byte[] compressed = new byte[blockHeader.compressedLength];
        stream.EnsureRead(compressed, 0, compressed.Length);

        ushort sum = 0;

        foreach(byte b in compressed) sum += b;

        if(sum != blockHeader.checksum)
        {
            AaruLogging.Error(Localization.Xpack_data_integrity_error);

            return ErrorNumber.InvalidArgument;
        }

        if(blockHeader.compressedLength == blockHeader.uncompressedLength)
        {
            data = compressed;

            return ErrorNumber.NoError;
        }

        // Compressed blocks start with their decompressed size, then the SIXPACK stream
        if(compressed.Length < 2 || BitConverter.ToUInt16(compressed, 0) != blockHeader.uncompressedLength)
        {
            AaruLogging.Error(Localization.Xpack_block_could_not_be_decompressed);

            return ErrorNumber.InvalidArgument;
        }

        data = new byte[blockHeader.uncompressedLength];
        byte[] sixpackData = new byte[compressed.Length - 2];
        Array.Copy(compressed, 2, sixpackData, 0, sixpackData.Length);

        if(Sixpack.DecodeBuffer(sixpackData, sixpackData.Length, data) == data.Length) return ErrorNumber.NoError;

        AaruLogging.Error(Localization.Xpack_block_could_not_be_decompressed);
        data = null;

        return ErrorNumber.InvalidArgument;
    }

    /// <inheritdoc />
    public ErrorNumber ReadSector(ulong sectorAddress, bool negative, out byte[] buffer, out SectorStatus sectorStatus)
    {
        sectorStatus = SectorStatus.Dumped;

        return ReadSectors(sectorAddress, negative, 1, out buffer, out _);
    }

    /// <inheritdoc />
    public ErrorNumber ReadSectors(ulong              sectorAddress, bool negative, uint length, out byte[] buffer,
                                   out SectorStatus[] sectorStatus)
    {
        buffer       = null;
        sectorStatus = null;

        if(negative) return ErrorNumber.NotSupported;

        if(sectorAddress > _imageInfo.Sectors - 1) return ErrorNumber.OutOfRange;

        if(sectorAddress + length > _imageInfo.Sectors) return ErrorNumber.OutOfRange;

        buffer       = new byte[length * _imageInfo.SectorSize];
        sectorStatus = new SectorStatus[length];

        for(uint i = 0; i < length; i++) sectorStatus[i] = SectorStatus.Dumped;

        Array.Copy(_decodedDisk, (int)sectorAddress * _imageInfo.SectorSize, buffer, 0, length * _imageInfo.SectorSize);

        return ErrorNumber.NoError;
    }

#endregion
}