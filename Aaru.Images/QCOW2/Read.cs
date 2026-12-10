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
//     Reads QEMU Copy-On-Write v2 disk images.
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
using System.IO;
using System.Runtime.InteropServices;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.Compression;
using Aaru.Helpers;
using Aaru.Logging;
using SharpCompress.Compressors;
using SharpCompress.Compressors.Deflate;
using Marshal = Aaru.Helpers.Marshal;

namespace Aaru.Images;

public sealed partial class Qcow2
{
#region IWritableImage Members

    /// <inheritdoc />
    public ErrorNumber Open(IFilter imageFilter)
    {
        Stream stream = imageFilter.GetDataForkStream();
        stream.Seek(0, SeekOrigin.Begin);

        if(stream.Length < 512) return ErrorNumber.InvalidArgument;

        var qHdrB = new byte[Marshal.SizeOf<Header>()];
        stream.EnsureRead(qHdrB, 0, Marshal.SizeOf<Header>());
        _qHdr = Marshal.SpanToStructureBigEndian<Header>(qHdrB);

        AaruLogging.Debug(MODULE_NAME, "qHdr.magic = 0x{0:X8}",            _qHdr.magic);
        AaruLogging.Debug(MODULE_NAME, "qHdr.version = {0}",               _qHdr.version);
        AaruLogging.Debug(MODULE_NAME, "qHdr.backing_file_offset = {0}",   _qHdr.backing_file_offset);
        AaruLogging.Debug(MODULE_NAME, "qHdr.backing_file_size = {0}",     _qHdr.backing_file_size);
        AaruLogging.Debug(MODULE_NAME, "qHdr.cluster_bits = {0}",          _qHdr.cluster_bits);
        AaruLogging.Debug(MODULE_NAME, "qHdr.size = {0}",                  _qHdr.size);
        AaruLogging.Debug(MODULE_NAME, "qHdr.crypt_method = {0}",          _qHdr.crypt_method);
        AaruLogging.Debug(MODULE_NAME, "qHdr.l1_size = {0}",               _qHdr.l1_size);
        AaruLogging.Debug(MODULE_NAME, "qHdr.l1_table_offset = {0}",       _qHdr.l1_table_offset);
        AaruLogging.Debug(MODULE_NAME, "qHdr.refcount_table_offset = {0}", _qHdr.refcount_table_offset);

        AaruLogging.Debug(MODULE_NAME, "qHdr.refcount_table_clusters = {0}", _qHdr.refcount_table_clusters);

        AaruLogging.Debug(MODULE_NAME, "qHdr.nb_snapshots = {0}",     _qHdr.nb_snapshots);
        AaruLogging.Debug(MODULE_NAME, "qHdr.snapshots_offset = {0}", _qHdr.snapshots_offset);

        if(_qHdr.version >= QCOW_VERSION3)
        {
            AaruLogging.Debug(MODULE_NAME, "qHdr.features = {0:X}",           _qHdr.features);
            AaruLogging.Debug(MODULE_NAME, "qHdr.compat_features = {0:X}",    _qHdr.compat_features);
            AaruLogging.Debug(MODULE_NAME, "qHdr.autoclear_features = {0:X}", _qHdr.autoclear_features);
            AaruLogging.Debug(MODULE_NAME, "qHdr.refcount_order = {0}",       _qHdr.refcount_order);
            AaruLogging.Debug(MODULE_NAME, "qHdr.header_length = {0}",        _qHdr.header_length);

            if((_qHdr.features & QCOW_FEATURE_MASK) != 0)
            {
                AaruLogging.Error(string.Format(Localization.Unknown_incompatible_features_0_enabled_not_proceeding,
                                                _qHdr.features & QCOW_FEATURE_MASK));

                return ErrorNumber.InvalidArgument;
            }
        }

        _compressionType = QCOW_COMPRESSION_ZLIB;

        // As QEMU, the compression type is only honoured when its incompatible feature bit is set
        if(_qHdr.version >= QCOW_VERSION3 && (_qHdr.features & QCOW_FEATURE_COMPRESSION_TYPE) != 0)
        {
            if(_qHdr.header_length <= QCOW_COMPRESSION_TYPE_OFFSET)
            {
                AaruLogging.Error(string.Format(Localization.Unknown_incompatible_features_0_enabled_not_proceeding,
                                                QCOW_FEATURE_COMPRESSION_TYPE));

                return ErrorNumber.InvalidArgument;
            }

            stream.Seek(QCOW_COMPRESSION_TYPE_OFFSET, SeekOrigin.Begin);
            _compressionType = (byte)stream.ReadByte();

            AaruLogging.Debug(MODULE_NAME, "qHdr.compression_type = {0}", _compressionType);

            if(_compressionType is not (QCOW_COMPRESSION_ZLIB or QCOW_COMPRESSION_ZSTD))
            {
                AaruLogging.Error(string.Format(Localization.Found_unsupported_compression_algorithm_0,
                                                _compressionType));

                return ErrorNumber.NotImplemented;
            }
        }

        if(_qHdr.size <= 1)
        {
            AaruLogging.Error(Localization.Image_size_is_too_small);

            return ErrorNumber.InvalidArgument;
        }

        if(_qHdr.cluster_bits is < 9 or > 16)
        {
            AaruLogging.Error(Localization.Cluster_size_must_be_between_512_bytes_and_64_Kbytes);

            return ErrorNumber.InvalidArgument;
        }

        switch(_qHdr.crypt_method)
        {
            case > QCOW_ENCRYPTION_AES:
                AaruLogging.Error(Localization.Invalid_encryption_method);

                return ErrorNumber.InvalidArgument;
            case > QCOW_ENCRYPTION_NONE:
                AaruLogging.Error(Localization.AES_encrypted_images_not_yet_supported);

                return ErrorNumber.NotImplemented;
        }

        _clusterSize    = 1 << (int)_qHdr.cluster_bits;
        _clusterSectors = 1 << (int)_qHdr.cluster_bits - 9;
        _l2Bits         = (int)(_qHdr.cluster_bits - 3);
        _l2Size         = 1 << _l2Bits;

        _backing = null;

        if(_qHdr.backing_file_offset != 0)
        {
            ErrorNumber errno = OpenBackingFile(imageFilter, stream);

            if(errno != ErrorNumber.NoError) return errno;
        }

        AaruLogging.Debug(MODULE_NAME, "qHdr.clusterSize = {0}",    _clusterSize);
        AaruLogging.Debug(MODULE_NAME, "qHdr.clusterSectors = {0}", _clusterSectors);
        AaruLogging.Debug(MODULE_NAME, "qHdr.qHdr.l1_size = {0}",   _qHdr.l1_size);
        AaruLogging.Debug(MODULE_NAME, "qHdr.l2Size = {0}",         _l2Size);
        AaruLogging.Debug(MODULE_NAME, "qHdr.sectors = {0}",        _imageInfo.Sectors);

        var l1TableB = new byte[_qHdr.l1_size * 8];
        stream.Seek((long)_qHdr.l1_table_offset, SeekOrigin.Begin);
        stream.EnsureRead(l1TableB, 0, (int)_qHdr.l1_size * 8);
        _l1Table = MemoryMarshal.Cast<byte, ulong>(l1TableB).ToArray();
        AaruLogging.Debug(MODULE_NAME, Localization.Reading_L1_table);

        for(long i = 0; i < _l1Table.LongLength; i++) _l1Table[i] = Swapping.Swap(_l1Table[i]);

        _l1Mask = 0;
        var c = 0;
        _l1Shift = (int)(_l2Bits + _qHdr.cluster_bits);

        for(var i = 0; i < 64; i++)
        {
            _l1Mask <<= 1;

            if(c >= 64 - _l1Shift) continue;

            _l1Mask += 1;
            c++;
        }

        _l2Mask = 0;

        for(var i = 0; i < _l2Bits; i++) _l2Mask = (_l2Mask << 1) + 1;

        _l2Mask <<= (int)_qHdr.cluster_bits;

        _sectorMask = 0;

        for(var i = 0; i < _qHdr.cluster_bits; i++) _sectorMask = (_sectorMask << 1) + 1;

        AaruLogging.Debug(MODULE_NAME, "qHdr.l1Mask = {0:X}",     _l1Mask);
        AaruLogging.Debug(MODULE_NAME, "qHdr.l1Shift = {0}",      _l1Shift);
        AaruLogging.Debug(MODULE_NAME, "qHdr.l2Mask = {0:X}",     _l2Mask);
        AaruLogging.Debug(MODULE_NAME, "qHdr.sectorMask = {0:X}", _sectorMask);

        _maxL2TableCache = MAX_CACHE_SIZE / (_l2Size * 8);
        _maxClusterCache = MAX_CACHE_SIZE / _clusterSize;

        _imageStream = stream;

        _sectorCache  = new Dictionary<ulong, byte[]>();
        _l2TableCache = new Dictionary<ulong, ulong[]>();
        _clusterCache = new Dictionary<ulong, byte[]>();

        _imageInfo.CreationTime         = imageFilter.CreationTime;
        _imageInfo.LastModificationTime = imageFilter.LastWriteTime;
        _imageInfo.MediaTitle           = Path.GetFileNameWithoutExtension(imageFilter.Filename);
        _imageInfo.Sectors              = _qHdr.size / 512;
        _imageInfo.SectorSize           = 512;
        _imageInfo.MetadataMediaType    = MetadataMediaType.BlockMedia;
        _imageInfo.MediaType            = MediaType.GENERIC_HDD;
        _imageInfo.ImageSize            = _qHdr.size;
        _imageInfo.Version              = $"{_qHdr.version}";

        _imageInfo.Cylinders       = (uint)(_imageInfo.Sectors / 16 / 63);
        _imageInfo.Heads           = 16;
        _imageInfo.SectorsPerTrack = 63;

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadSector(ulong sectorAddress, bool negative, out byte[] buffer, out SectorStatus sectorStatus)
    {
        buffer       = null;
        sectorStatus = SectorStatus.NotDumped;

        if(sectorAddress > _imageInfo.Sectors - 1) return ErrorNumber.OutOfRange;

        sectorStatus = SectorStatus.Dumped;

        // Check cache
        if(_sectorCache.TryGetValue(sectorAddress, out buffer)) return ErrorNumber.NoError;

        ulong byteAddress = sectorAddress * 512;

        ulong l1Off = (byteAddress & _l1Mask) >> _l1Shift;

        if((long)l1Off >= _l1Table.LongLength)
        {
            AaruLogging.Debug(MODULE_NAME,
                              string.Format(Localization.Trying_to_read_past_L1_table_position_0_of_a_max_1,
                                            l1Off,
                                            _l1Table.LongLength));

            return ErrorNumber.InvalidArgument;
        }

        buffer = new byte[512];
        ErrorNumber backingErrno;

        // As QEMU, an L1 entry without an L2 table offset is unallocated, and read from the backing file
        if((_l1Table[l1Off] & QCOW_OFFSET_MASK) == 0)
        {
            backingErrno = _backing?.Read(byteAddress, buffer) ?? ErrorNumber.NoError;

            if(backingErrno != ErrorNumber.NoError) return backingErrno;

            CacheSector(sectorAddress, buffer);

            return ErrorNumber.NoError;
        }

        if(!_l2TableCache.TryGetValue(l1Off, out ulong[] l2Table))
        {
            _imageStream.Seek((long)(_l1Table[l1Off] & QCOW_OFFSET_MASK), SeekOrigin.Begin);
            var l2TableB = new byte[_l2Size * 8];
            _imageStream.EnsureRead(l2TableB, 0, _l2Size * 8);
            AaruLogging.Debug(MODULE_NAME, Localization.Reading_L2_table_0, l1Off);
            l2Table = MemoryMarshal.Cast<byte, ulong>(l2TableB).ToArray();

            for(long i = 0; i < l2Table.LongLength; i++) l2Table[i] = Swapping.Swap(l2Table[i]);

            if(_l2TableCache.Count >= _maxL2TableCache) _l2TableCache.Clear();

            _l2TableCache.Add(l1Off, l2Table);
        }

        ulong l2Off = (byteAddress & _l2Mask) >> (int)_qHdr.cluster_bits;

        ulong offset = l2Table[l2Off];

        // Same cluster types as QEMU's qcow2_get_cluster_type
        bool compressed  = (offset & QCOW_COMPRESSED) == QCOW_COMPRESSED;
        bool zeroCluster = !compressed && (offset & QCOW_ALL_ZEROS) != 0;
        bool unallocated = !compressed && !zeroCluster && (offset & QCOW_OFFSET_MASK) == 0;

        if(unallocated)
        {
            backingErrno = _backing?.Read(byteAddress, buffer) ?? ErrorNumber.NoError;

            if(backingErrno != ErrorNumber.NoError) return backingErrno;
        }
        else if(!zeroCluster)
        {
            if(!_clusterCache.TryGetValue(offset, out byte[] cluster))
            {
                if((offset & QCOW_COMPRESSED) == QCOW_COMPRESSED)
                {
                    ulong compSizeMask = (ulong)(1 << (int)(_qHdr.cluster_bits - 8)) - 1;
                    var   countbits    = (byte)(_qHdr.cluster_bits - 8);
                    compSizeMask <<= 62 - countbits;
                    ulong offMask = ~compSizeMask & QCOW_FLAGS_MASK;

                    ulong realOff  = offset & offMask;
                    ulong compSize = (((offset & compSizeMask) >> 62 - countbits) + 1) * 512;

                    var zCluster = new byte[compSize];
                    _imageStream.Seek((long)realOff, SeekOrigin.Begin);
                    _imageStream.EnsureRead(zCluster, 0, (int)compSize);

                    cluster = new byte[_clusterSize];
                    int read;

                    if(_compressionType == QCOW_COMPRESSION_ZSTD)
                    {
                        // QEMU packs compressed clusters, so the frame is followed by the next cluster's data
                        int frameSize = ZstdFrameSize(zCluster);

                        if(frameSize < 0) return ErrorNumber.InOutError;

                        read = ZSTD.DecodeBuffer(zCluster[..frameSize], cluster);
                    }
                    else
                    {
                        using DeflateStream zStream = new(new MemoryStream(zCluster), CompressionMode.Decompress);
                        read = zStream.EnsureRead(cluster, 0, _clusterSize);
                    }

                    if(read != _clusterSize) return ErrorNumber.InOutError;
                }
                else
                {
                    cluster = new byte[_clusterSize];
                    _imageStream.Seek((long)(offset & QCOW_OFFSET_MASK), SeekOrigin.Begin);
                    _imageStream.EnsureRead(cluster, 0, _clusterSize);
                }

                if(_clusterCache.Count >= _maxClusterCache) _clusterCache.Clear();

                _clusterCache.Add(offset, cluster);
            }

            Array.Copy(cluster, (int)(byteAddress & _sectorMask), buffer, 0, 512);
        }

        CacheSector(sectorAddress, buffer);

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadSectors(ulong              sectorAddress, bool negative, uint length, out byte[] buffer,
                                   out SectorStatus[] sectorStatus)
    {
        buffer       = null;
        sectorStatus = null;

        if(sectorAddress > _imageInfo.Sectors - 1) return ErrorNumber.OutOfRange;

        if(sectorAddress + length > _imageInfo.Sectors) return ErrorNumber.OutOfRange;

        var ms = new MemoryStream();
        sectorStatus = new SectorStatus[length];

        for(uint i = 0; i < length; i++)
        {
            ErrorNumber errno = ReadSector(sectorAddress + i, false, out byte[] sector, out SectorStatus status);

            if(errno != ErrorNumber.NoError) return errno;

            ms.Write(sector, 0, sector.Length);
            sectorStatus[i] = status;
        }

        buffer = ms.ToArray();

        return ErrorNumber.NoError;
    }

#endregion

    /// <summary>Gets the size of the zstd frame at the start of a buffer, walking its header and blocks</summary>
    /// <param name="data">Buffer starting with a zstd frame</param>
    /// <returns>Size of the frame in bytes, or -1 if it is not a valid frame or does not fit in the buffer</returns>
    static int ZstdFrameSize(byte[] data)
    {
        if(data.Length < 6 || BitConverter.ToUInt32(data, 0) != ZSTD_FRAME_MAGIC) return -1;

        byte descriptor    = data[4];
        int  fcsFlag       = descriptor >> 6;
        bool singleSegment = (descriptor & 0x20) != 0;
        bool checksum      = (descriptor & 0x04) != 0;
        int  dictIdFlag    = descriptor & 0x03;

        int pos = 5;

        if(!singleSegment) pos++;

        pos += dictIdFlag switch
               {
                   0 => 0,
                   1 => 1,
                   2 => 2,
                   _ => 4
               };

        pos += fcsFlag switch
               {
                   0 => singleSegment ? 1 : 0,
                   1 => 2,
                   2 => 4,
                   _ => 8
               };

        bool lastBlock;

        do
        {
            if(pos + 3 > data.Length) return -1;

            int blockHeader = data[pos] | data[pos + 1] << 8 | data[pos + 2] << 16;
            lastBlock = (blockHeader & 1) != 0;
            int blockType = blockHeader >> 1 & 3;
            int blockSize = blockHeader >> 3;

            // Reserved block type
            if(blockType == 3) return -1;

            // RLE blocks store a single byte
            pos += 3 + (blockType == 1 ? 1 : blockSize);
        } while(!lastBlock);

        if(checksum) pos += 4;

        return pos <= data.Length ? pos : -1;
    }

    /// <summary>Caches a read sector, emptying the cache when full</summary>
    void CacheSector(ulong sectorAddress, byte[] buffer)
    {
        if(_sectorCache.Count >= MAX_CACHED_SECTORS) _sectorCache.Clear();

        _sectorCache.Add(sectorAddress, buffer);
    }
}