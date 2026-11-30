// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Write.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Writes Microsoft Hyper-V disk images.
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
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using Aaru.CommonTypes;
using Aaru.CommonTypes.AaruMetadata;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;
using Aaru.Helpers;
using Aaru.Logging;

namespace Aaru.Images;

public sealed partial class Vhdx
{
    /// <summary>Writes the cached block of a dynamic image, if it was modified</summary>
    void FlushCachedBlock()
    {
        if(!_writingCacheDirty) return;

        _writingStream.Position = (long)(_writingBat[_writingCachedBlock] & BAT_FILE_OFFSET_MASK);
        _writingStream.Write(_writingCache, 0, _writingCache.Length);
        _writingCacheDirty = false;
    }

    /// <summary>Writes a structure with its CRC-32C at offset 4, as headers and region tables have</summary>
    void WriteWithChecksum(long offset, byte[] structure)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(structure.AsSpan(4), Crc32C(structure, 4));
        _writingStream.Position = offset;
        _writingStream.Write(structure, 0, structure.Length);
    }

#region IWritableImage Members

    /// <inheritdoc />
    public bool Create(string path,            MediaType mediaType, Dictionary<string, string> options, ulong sectors,
                       uint   negativeSectors, uint      overflowSectors, uint sectorSize)
    {
        uint blockSize = 0;
        bool dynamic   = true;

        if(options != null)
        {
            if(options.TryGetValue("block_size", out string tmpValue) && !uint.TryParse(tmpValue, out blockSize))
            {
                ErrorMessage = Localization.Invalid_block_size;

                return false;
            }

            if(options.TryGetValue("dynamic", out tmpValue) && !bool.TryParse(tmpValue, out dynamic))
            {
                ErrorMessage = Localization.Invalid_value_for_dynamic_option;

                return false;
            }
        }

        // Both logical sector sizes the specification allows
        if(sectorSize is not (512 or 4096))
        {
            ErrorMessage = Localization.Unsupported_sector_size;

            return false;
        }

        if(negativeSectors != 0)
        {
            ErrorMessage = Localization.Negative_sectors_are_not_supported;

            return false;
        }

        if(overflowSectors != 0)
        {
            ErrorMessage = Localization.Overflow_sectors_are_not_supported;

            return false;
        }

        if(!SupportedMediaTypes.Contains(mediaType))
        {
            ErrorMessage = string.Format(Localization.Unsupported_media_format_0, mediaType);

            return false;
        }

        if(sectors == 0 || sectors > MAX_VIRTUAL_DISK_SIZE / sectorSize)
        {
            ErrorMessage = Localization.Too_many_sectors;

            return false;
        }

        ulong size = sectors * sectorSize;

        // Same defaults as QEMU
        if(blockSize == 0)
        {
            const ulong GIB = 1073741824;

            blockSize = size switch
                        {
                            > 32 * 1024 * GIB => 64 * 1048576,
                            > 100       * GIB => 32 * 1048576,
                            > GIB             => 16 * 1048576,
                            _                 => 8  * 1048576
                        };
        }

        if(blockSize < 1048576 || blockSize > 268435456 || !BitOperations.IsPow2(blockSize))
        {
            ErrorMessage = Localization.Invalid_block_size;

            return false;
        }

        long chunkRatio = (1L << 23) * sectorSize / blockSize;
        long dataBlocks = (long)((size + blockSize - 1) / blockSize);
        long batEntries = dataBlocks + (dataBlocks - 1) / chunkRatio;

        // Same layout as QEMU: header section and log in the first 2 MiB, then the BAT, the metadata and the blocks
        _writingBatOffset      = 2 * 1048576;
        _writingBatLength      = (batEntries * 8 + 1048575) / 1048576 * 1048576;
        _writingMetadataOffset = _writingBatOffset + _writingBatLength;
        _writingNextOffset     = _writingMetadataOffset + 1048576;
        _writingBat            = new ulong[dataBlocks];
        _writingDynamic        = dynamic;
        _writingCachedBlock    = -1;
        _writingCacheDirty     = false;
        _writingCache          = null;

        // Fixed images have every block in order, dynamic images start with every block reading as zeros
        for(long i = 0; i < dataBlocks; i++)
        {
            if(dynamic)
                _writingBat[i] = PAYLOAD_BLOCK_ZERO;
            else
            {
                _writingBat[i]     =  PAYLOAD_BLOCK_FULLY_PRESENT | (ulong)_writingNextOffset;
                _writingNextOffset += blockSize;
            }
        }

        try
        {
            _writingStream = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
        }
        catch(IOException ex)
        {
            ErrorMessage = string.Format(Localization.Could_not_create_new_image_file_exception_0, ex.Message);
            AaruLogging.Exception(ex, Localization.Could_not_create_new_image_file_exception_0, ex.Message);

            return false;
        }

        _vFileParms = new FileParameters
        {
            blockSize = blockSize,
            flags     = 0
        };

        _logicalSectorSize  = sectorSize;
        _physicalSectorSize = 4096;
        _virtualDiskSize    = size;

        _imageInfo = new ImageInfo
        {
            MediaType  = mediaType,
            SectorSize = sectorSize,
            Sectors    = sectors,
            ImageSize  = size
        };

        IsWriting    = true;
        ErrorMessage = null;

        return true;
    }

    /// <inheritdoc />
    public bool WriteMediaTag(byte[] data, MediaTagType tag)
    {
        ErrorMessage = Localization.Writing_media_tags_is_not_supported;

        return false;
    }

    /// <inheritdoc />
    public bool WriteSector(byte[] data, ulong sectorAddress, bool negative, SectorStatus sectorStatus) =>
        WriteSectors(data, sectorAddress, negative, 1, [sectorStatus]);

    /// <inheritdoc />
    public bool WriteSectors(byte[] data, ulong sectorAddress, bool negative, uint length, SectorStatus[] sectorStatus)
    {
        if(!IsWriting)
        {
            ErrorMessage = Localization.Tried_to_write_on_a_non_writable_image;

            return false;
        }

        if(negative)
        {
            ErrorMessage = Localization.Unsupported_feature;

            return false;
        }

        if(data.LongLength != (long)length * _logicalSectorSize)
        {
            ErrorMessage = Localization.Incorrect_data_size;

            return false;
        }

        if(sectorAddress + length > _imageInfo.Sectors)
        {
            ErrorMessage = Localization.Tried_to_write_past_image_size;

            return false;
        }

        ulong blockSize = _vFileParms.blockSize;
        ulong position  = sectorAddress * _logicalSectorSize;
        int   written   = 0;

        // Runs that stay inside one block
        while(written < data.Length)
        {
            long  block   = (long)(position / blockSize);
            int   inBlock = (int)(position  % blockSize);
            int   chunk   = (int)Math.Min((ulong)(data.Length - written), blockSize - (ulong)inBlock);
            ulong entry   = _writingBat[block];

            if(!_writingDynamic)
            {
                _writingStream.Position = (long)(entry & BAT_FILE_OFFSET_MASK) + inBlock;
                _writingStream.Write(data, written, chunk);
            }
            else
            {
                if(block != _writingCachedBlock)
                {
                    // Zeros on a block never written leave it reading as zeros, without allocating it
                    if((entry & BAT_FLAGS_MASK)                           != PAYLOAD_BLOCK_FULLY_PRESENT &&
                       data.AsSpan(written, chunk).IndexOfAnyExcept((byte)0) < 0)
                    {
                        written  += chunk;
                        position += (ulong)chunk;

                        continue;
                    }

                    FlushCachedBlock();

                    _writingCache = new byte[blockSize];

                    if((entry & BAT_FLAGS_MASK) == PAYLOAD_BLOCK_FULLY_PRESENT)
                    {
                        // Rewriting a block that left the cache
                        _writingStream.Position = (long)(entry & BAT_FILE_OFFSET_MASK);
                        _writingStream.EnsureRead(_writingCache, 0, _writingCache.Length);
                    }
                    else
                    {
                        _writingBat[block] =  PAYLOAD_BLOCK_FULLY_PRESENT | (ulong)_writingNextOffset;
                        _writingNextOffset += (long)blockSize;
                    }

                    _writingCachedBlock = block;
                }

                Array.Copy(data, written, _writingCache, inBlock, chunk);
                _writingCacheDirty = true;
            }

            written  += chunk;
            position += (ulong)chunk;
        }

        ErrorMessage = null;

        return true;
    }

    /// <inheritdoc />
    public bool WriteSectorLong(byte[] data, ulong sectorAddress, bool negative, SectorStatus sectorStatus)
    {
        ErrorMessage = Localization.Writing_sectors_with_tags_is_not_supported;

        return false;
    }

    /// <inheritdoc />
    public bool WriteSectorsLong(byte[]         data, ulong sectorAddress, bool negative, uint length,
                                 SectorStatus[] sectorStatus)
    {
        ErrorMessage = Localization.Writing_sectors_with_tags_is_not_supported;

        return false;
    }

    /// <inheritdoc />
    public bool Close()
    {
        if(!IsWriting)
        {
            ErrorMessage = Localization.Image_is_not_opened_for_writing;

            return false;
        }

        FlushCachedBlock();

        // Up to the end of the last block, every region before it included
        _writingStream.SetLength(Math.Max(_writingStream.Length, _writingNextOffset));

        // File type identifier
        Version version    = GetType().Assembly.GetName().Version ?? new Version();
        byte[]  identifier = new byte[65536];
        BinaryPrimitives.WriteUInt64LittleEndian(identifier, VHDX_SIGNATURE);
        Encoding.Unicode.GetBytes($"Aaru {version}").CopyTo(identifier, 8);
        _writingStream.Position = 0;
        _writingStream.Write(identifier, 0, identifier.Length);

        // BAT, with every chunk's sector bitmap entry not present
        long   chunkRatio = (1L << 23) * _logicalSectorSize / _vFileParms.blockSize;
        byte[] bat        = new byte[_writingBatLength];

        for(long block = 0; block < _writingBat.LongLength; block++)
        {
            BinaryPrimitives.WriteUInt64LittleEndian(bat.AsSpan((int)((block + block / chunkRatio) * 8)),
                                                     _writingBat[block]);
        }

        _writingStream.Position = _writingBatOffset;
        _writingStream.Write(bat, 0, bat.Length);

        // Metadata, same items, order and flags as QEMU
        byte[] metadata = new byte[1048576];
        BinaryPrimitives.WriteUInt64LittleEndian(metadata, VHDX_METADATA_SIG);

        byte[] fileParameters = new byte[8];
        BinaryPrimitives.WriteUInt32LittleEndian(fileParameters,           _vFileParms.blockSize);
        BinaryPrimitives.WriteUInt32LittleEndian(fileParameters.AsSpan(4), _vFileParms.flags);

        (Guid id, byte[] value, uint flags)[] items =
        [
            (_fileParametersGuid, fileParameters, METADATA_FLAGS_REQUIRED),
            (_virtualDiskSizeGuid, BitConverter.GetBytes(_virtualDiskSize),
             METADATA_FLAGS_REQUIRED | METADATA_FLAGS_VIRTUAL),
            (_page83DataGuid, Guid.NewGuid().ToByteArray(), METADATA_FLAGS_REQUIRED | METADATA_FLAGS_VIRTUAL),
            (_logicalSectorSizeGuid, BitConverter.GetBytes(_logicalSectorSize),
             METADATA_FLAGS_REQUIRED | METADATA_FLAGS_VIRTUAL),
            (_physicalSectorSizeGuid, BitConverter.GetBytes(_physicalSectorSize),
             METADATA_FLAGS_REQUIRED | METADATA_FLAGS_VIRTUAL)
        ];

        BinaryPrimitives.WriteUInt16LittleEndian(metadata.AsSpan(10), (ushort)items.Length);
        int itemOffset = 65536;

        for(int i = 0; i < items.Length; i++)
        {
            Span<byte> entry = metadata.AsSpan(32 + i * 32, 32);
            items[i].id.TryWriteBytes(entry);
            BinaryPrimitives.WriteUInt32LittleEndian(entry[16..], (uint)itemOffset);
            BinaryPrimitives.WriteUInt32LittleEndian(entry[20..], (uint)items[i].value.Length);
            BinaryPrimitives.WriteUInt32LittleEndian(entry[24..], items[i].flags);
            items[i].value.CopyTo(metadata, itemOffset);
            itemOffset += items[i].value.Length;
        }

        _writingStream.Position = _writingMetadataOffset;
        _writingStream.Write(metadata, 0, metadata.Length);

        // Both region tables are the same
        byte[] regionTable = new byte[REGION_TABLE_SIZE];
        BinaryPrimitives.WriteUInt32LittleEndian(regionTable,            VHDX_REGION_SIG);
        BinaryPrimitives.WriteUInt32LittleEndian(regionTable.AsSpan(8), 2);
        _batGuid.TryWriteBytes(regionTable.AsSpan(16));
        BinaryPrimitives.WriteUInt64LittleEndian(regionTable.AsSpan(32), (ulong)_writingBatOffset);
        BinaryPrimitives.WriteUInt32LittleEndian(regionTable.AsSpan(40), (uint)_writingBatLength);
        BinaryPrimitives.WriteUInt32LittleEndian(regionTable.AsSpan(44), REGION_FLAGS_REQUIRED);
        _metadataGuid.TryWriteBytes(regionTable.AsSpan(48));
        BinaryPrimitives.WriteUInt64LittleEndian(regionTable.AsSpan(64), (ulong)_writingMetadataOffset);
        BinaryPrimitives.WriteUInt32LittleEndian(regionTable.AsSpan(72), 1048576);
        BinaryPrimitives.WriteUInt32LittleEndian(regionTable.AsSpan(76), REGION_FLAGS_REQUIRED);
        WriteWithChecksum(192 * 1024, regionTable);
        WriteWithChecksum(256 * 1024, (byte[])regionTable.Clone());

        // Both headers, with an empty log, as the file is complete
        Guid fileWriteGuid = Guid.NewGuid();
        Guid dataWriteGuid = Guid.NewGuid();

        for(int i = 0; i < 2; i++)
        {
            byte[] header = new byte[HEADER_SIZE];
            BinaryPrimitives.WriteUInt32LittleEndian(header,            VHDX_HEADER_SIG);
            BinaryPrimitives.WriteUInt64LittleEndian(header.AsSpan(8), (ulong)i + 1);
            fileWriteGuid.TryWriteBytes(header.AsSpan(16));
            dataWriteGuid.TryWriteBytes(header.AsSpan(32));
            BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(64), 0);
            BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(66), 1);
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(68), 1048576);
            BinaryPrimitives.WriteUInt64LittleEndian(header.AsSpan(72), 1048576);
            WriteWithChecksum((i + 1) * 65536, header);
        }

        _writingStream.Flush();
        _writingStream.Close();

        IsWriting    = false;
        ErrorMessage = null;

        return true;
    }

    /// <inheritdoc />
    public bool SetImageInfo(ImageInfo imageInfo) => true;

    /// <inheritdoc />

    // VHDX has no geometry
    public bool SetGeometry(uint cylinders, uint heads, uint sectorsPerTrack) => true;

    /// <inheritdoc />
    public bool WriteSectorTag(byte[] data, ulong sectorAddress, bool negative, SectorTagType tag)
    {
        ErrorMessage = Localization.Unsupported_feature;

        return false;
    }

    /// <inheritdoc />
    public bool WriteSectorsTag(byte[] data, ulong sectorAddress, bool negative, uint length, SectorTagType tag)
    {
        ErrorMessage = Localization.Unsupported_feature;

        return false;
    }

    /// <inheritdoc />
    public bool SetDumpHardware(List<DumpHardware> dumpHardware) => false;

    /// <inheritdoc />
    public bool SetMetadata(Metadata metadata) => false;

#endregion
}