// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Read.cs
// Author(s)      : Ricardo Escobar <348416+REscobar@users.noreply.github.com>
//
// Component      : Disc image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Reads Cso and Zso compressed disc images.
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

using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Helpers;
using Humanizer;
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using Session = Aaru.CommonTypes.Structs.Session;
using Track = Aaru.CommonTypes.Structs.Track;
using TrackType = Aaru.CommonTypes.Enums.TrackType;
using Partition = Aaru.CommonTypes.Partition;
using System.IO.Compression;
using Aaru.Compression;

namespace Aaru.Images;

public partial class Cso
{
    #region IOpticalMediaImage Members

    /// <inheritdoc />
    public ErrorNumber Open(IFilter imageFilter)
    {
        Stream stream = imageFilter.GetDataForkStream();

        if(stream.Length < HEADER_LENGTH) return ErrorNumber.InvalidArgument;

        stream.Seek(0, SeekOrigin.Begin);

        byte[] headerBytes = new byte[HEADER_LENGTH];
        stream.EnsureRead(headerBytes, 0, HEADER_LENGTH);

        CsoHeader header = Marshal.SpanToStructureLittleEndian<CsoHeader>(headerBytes);

        if((header.Magic != CSO_MAGIC && header.Magic != ZSO_MAGIC) ||
            header.Version > 1 ||
            header.HeaderSize > HEADER_LENGTH ||
            header.Align > 31 ||
            header.TotalBytes > long.MaxValue ||
            header.TotalBytes % ISO_LOGICAL_SECTOR_SIZE != 0 ||
            header.BlockSize == 0 ||
            header.BlockSize > MAX_BLOCK_SIZE ||
            header.BlockSize % ISO_LOGICAL_SECTOR_SIZE != 0) return ErrorNumber.InvalidArgument;

        _sectorCount = (uint)(header.TotalBytes / ISO_LOGICAL_SECTOR_SIZE);
        _blockCount = (long)((header.TotalBytes + header.BlockSize - 1) / header.BlockSize);
        _blockSize = header.BlockSize;
        _align = header.Align;
        _length = (long)header.TotalBytes;
        _cachedBlock = new int[BLOCK_CACHE_SIZE];
        _cacheStamp = new long[BLOCK_CACHE_SIZE];
        _cacheData = new byte[BLOCK_CACHE_SIZE][];
        Array.Fill(_cachedBlock, -1);

        if(header.Magic == CSO_MAGIC)
        {
            _format = Localization.CSO_Format;
            _name = Localization.CSO_Name;
        }
        else
        {
            _format = Localization.ZSO_Format;
            _name = Localization.ZSO_Name;
            _isLz4 = true;
        }

        if(_blockCount >= stream.Length / 4 || _blockCount > int.MaxValue - 1) return ErrorNumber.InvalidArgument;

        int indexBytesSize = checked((int)(_blockCount + 1) * 4);
        if(header.HeaderSize + indexBytesSize > stream.Length) return ErrorNumber.InvalidArgument;

        var indexBytes = new byte[indexBytesSize];

        _scratch = new byte[header.BlockSize * 2];

        if(stream.EnsureRead(indexBytes, 0, indexBytes.Length) != indexBytes.Length) return ErrorNumber.InvalidArgument;

        uint[] index = new uint[_blockCount + 1];
        for(int i = 0; i < index.Length; i++)
            index[i] = BinaryPrimitives.ReadUInt32LittleEndian(indexBytes.AsSpan(i * 4));

        _blockIndex = index;
        _dataOffset = (ulong)stream.Position;

        _imageFilter = imageFilter;

        _imageInfo.SectorSize = ISO_LOGICAL_SECTOR_SIZE;
        _imageInfo.Sectors = _sectorCount;
        _imageInfo.ImageSize = header.TotalBytes;
        _imageInfo.CreationTime = imageFilter.CreationTime;
        _imageInfo.LastModificationTime = imageFilter.LastWriteTime;
        _imageInfo.MediaTitle = Path.GetFileNameWithoutExtension(imageFilter.Filename);
        _imageInfo.MetadataMediaType = MetadataMediaType.OpticalDisc;
        _imageInfo.HasPartitions = true;
        _imageInfo.HasSessions = true;

        ErrorNumber mediaTypeResult = GetMediaType(out MediaType mediaType);

        if(mediaTypeResult != ErrorNumber.NoError) return mediaTypeResult;

        _imageInfo.MediaType = mediaType;

        _mediaTags = new Dictionary<MediaTagType, byte[]>();
        _imageInfo.ReadableMediaTags = [.. _mediaTags.Keys];

        Tracks =
        [
            new Track
            {
                Sequence    = 1,
                Session     = 1,
                Type        = TrackType.Data,
                StartSector = 0,
                EndSector   = _imageInfo.Sectors - 1,
                Pregap      = 0,
                FileType    = "BINARY",
                BytesPerSector = (int)ISO_LOGICAL_SECTOR_SIZE,
                RawBytesPerSector = (int)ISO_LOGICAL_SECTOR_SIZE,
                File = _imageFilter?.Filename,
            }
        ];

        Sessions =
        [
            new Session
            {
                Sequence    = 1,
                StartSector = 0,
                EndSector   = _imageInfo.Sectors - 1,
                StartTrack  = 1,
                EndTrack    = 1
            }
        ];

        Partitions =
        [
            new Partition
            {
                Start    = 0,
                Length   = _imageInfo.Sectors,
                Offset   = 0,
                Sequence = 0,
                Name     = string.Format(Localization.Track_0, 1),
                Type     = Tracks[0].Type.Humanize(),
                Size     = _imageInfo.Sectors * _imageInfo.SectorSize,
                Scheme   = Localization.Optical_disc_track
            }
        ];

        return ErrorNumber.NoError;
    }

    private ErrorNumber GetMediaType(out MediaType mediaType)
    {
        const uint pvdOffset = 16;
        mediaType = MediaType.Unknown;

        ErrorNumber readResult = ReadSector(pvdOffset, false, out byte[] buffer, out SectorStatus sectorStatus);

        if(readResult != ErrorNumber.NoError || sectorStatus == SectorStatus.NotDumped) return readResult;

        Span<byte> primaryVolumeDescriptor = buffer.AsSpan();

        if(!primaryVolumeDescriptor.StartsWith(ISO9660_HEADER)) return ErrorNumber.NoError;

        mediaType = MediaType.CDROM;

        if(primaryVolumeDescriptor[0x08..].StartsWith(PSP_GAME_SYSTEM_ID))
        {
            mediaType = MediaType.UMD;
            return ErrorNumber.NoError;
        }

        if(!primaryVolumeDescriptor[0x08..].StartsWith(PLAYSTATION)) return ErrorNumber.NoError;

        mediaType = MediaType.PS2CD;

        const int maxSectorsToScan = 16;
        bool hasBea = false;
        bool hasNsr = false;
        bool hasTea = false;

        for(uint i = 0; i < maxSectorsToScan; i++)
        {
            readResult = ReadSector(pvdOffset + i, false, out buffer, out sectorStatus);

            if(readResult != ErrorNumber.NoError || sectorStatus == SectorStatus.NotDumped) return readResult;

            primaryVolumeDescriptor = buffer.AsSpan();
            Span<byte> descriptorSlice = primaryVolumeDescriptor.Slice(1, 5);
            if(descriptorSlice.StartsWith(BeginExtendedArea)) hasBea = true;
            if(descriptorSlice.StartsWith(Nsr02)) hasNsr = true;
            if(descriptorSlice.StartsWith(Nsr03)) hasNsr = true;
            if(descriptorSlice.StartsWith(TerminatingExtendedArea)) hasTea = true;

            if(hasBea && hasNsr && hasTea)
            {
                mediaType = MediaType.PS2DVD;
                return ErrorNumber.NoError;
            }
        }

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadMediaTag(MediaTagType tag, out byte[] buffer)
    {
        buffer = null;

        if(!_mediaTags.TryGetValue(tag, out byte[] data)) return ErrorNumber.NoData;

        buffer = new byte[data.Length];
        Array.Copy(data, buffer, data.Length);

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadDpm(out DataPositionMeasurement dpm)
    {
        dpm = default(DataPositionMeasurement);

        return ErrorNumber.NotSupported;
    }

    /// <inheritdoc />
    public ErrorNumber ReadSector(ulong sectorAddress, bool negative, out byte[] buffer, out SectorStatus sectorStatus)
    {
        buffer = null;
        sectorStatus = SectorStatus.NotDumped;

        if(negative) return ErrorNumber.InvalidArgument;

        if(sectorAddress >= _imageInfo.Sectors) return ErrorNumber.OutOfRange;

        int block = (int)(sectorAddress * ISO_LOGICAL_SECTOR_SIZE / _blockSize);
        int offset = (int)((sectorAddress * ISO_LOGICAL_SECTOR_SIZE % _blockSize));

        byte[] data = GetBlock(block);
        buffer = new byte[ISO_LOGICAL_SECTOR_SIZE];

        data.AsSpan(offset, buffer.Length).CopyTo(buffer);

        sectorStatus = SectorStatus.Dumped;

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadSectorLong(ulong sectorAddress, bool negative, out byte[] buffer,
                                      out SectorStatus sectorStatus) =>
        ReadSector(sectorAddress, negative, out buffer, out sectorStatus);

    /// <inheritdoc />
    public ErrorNumber ReadSectors(ulong sectorAddress, bool negative, uint length, out byte[] buffer,
                                   out SectorStatus[] sectorStatus)
    {
        buffer = null;
        sectorStatus = null;

        if(negative) return ErrorNumber.InvalidArgument;

        if(sectorAddress + length > _imageInfo.Sectors) return ErrorNumber.OutOfRange;

        var totalBytes = (int)(length * ISO_LOGICAL_SECTOR_SIZE);
        buffer = new byte[totalBytes];
        sectorStatus = new SectorStatus[length];

        if(_blockSize == ISO_LOGICAL_SECTOR_SIZE)
        {
            for(uint i = 0; i < length; i++)
            {
                ErrorNumber errno = ReadSector(sectorAddress + i, false, out byte[] sector, out SectorStatus status);

                if(errno != ErrorNumber.NoError) return errno;

                Array.Copy(sector, 0, buffer, i * ISO_LOGICAL_SECTOR_SIZE, ISO_LOGICAL_SECTOR_SIZE);
                sectorStatus[i] = status;
            }

            return ErrorNumber.NoError;
        }

        if(length == 0) return ErrorNumber.NoError;

        ulong blockSize = _blockSize;
        int isoSectorSize = (int)ISO_LOGICAL_SECTOR_SIZE;
        ulong byteStart = sectorAddress * ISO_LOGICAL_SECTOR_SIZE;
        ulong firstBlock = byteStart / blockSize;
        ulong lastBlock = (byteStart + (ulong)totalBytes - 1) / blockSize;
        int offset = (int)(byteStart % blockSize);
        int written = 0;

        for(ulong block = firstBlock; block <= lastBlock; block++)
        {
            byte[] data = GetBlock((int)block);

            int toCopy = Math.Min((int)blockSize - offset, totalBytes - written);

            Buffer.BlockCopy(data, offset, buffer, written, toCopy);

            Array.Fill(sectorStatus, SectorStatus.Dumped, written / isoSectorSize, toCopy / isoSectorSize);

            written += toCopy;
            offset = 0;
        }

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadSectorsLong(ulong sectorAddress, bool negative, uint length, out byte[] buffer,
                                       out SectorStatus[] sectorStatus) =>
        ReadSectors(sectorAddress, negative, length, out buffer, out sectorStatus);

    /// <inheritdoc />
    public ErrorNumber ReadSectorTag(ulong sectorAddress, bool negative, SectorTagType tag, out byte[] buffer)
    {
        buffer = null;

        return ErrorNumber.NotSupported;
    }

    /// <inheritdoc />
    public ErrorNumber ReadSectorsTag(ulong sectorAddress, bool negative, uint length, SectorTagType tag,
                                      out byte[] buffer)
    {
        buffer = null;

        return ErrorNumber.NotSupported;
    }

    /// <inheritdoc />
    public ErrorNumber ReadSector(ulong sectorAddress, uint track, out byte[] buffer, out SectorStatus sectorStatus) =>
        ReadSector(sectorAddress, false, out buffer, out sectorStatus);

    /// <inheritdoc />
    public ErrorNumber ReadSectorLong(ulong sectorAddress, uint track, out byte[] buffer,
                                      out SectorStatus sectorStatus) =>
        ReadSector(sectorAddress, false, out buffer, out sectorStatus);

    /// <inheritdoc />
    public ErrorNumber ReadSectors(ulong sectorAddress, uint length, uint track, out byte[] buffer,
                                   out SectorStatus[] sectorStatus) =>
        ReadSectors(sectorAddress, false, length, out buffer, out sectorStatus);

    /// <inheritdoc />
    public ErrorNumber ReadSectorsLong(ulong sectorAddress, uint length, uint track, out byte[] buffer,
                                       out SectorStatus[] sectorStatus) =>
        ReadSectors(sectorAddress, false, length, out buffer, out sectorStatus);

    /// <inheritdoc />
    public ErrorNumber ReadSectorTag(ulong sectorAddress, uint track, SectorTagType tag, out byte[] buffer)
    {
        buffer = null;

        return ErrorNumber.NotSupported;
    }

    /// <inheritdoc />
    public ErrorNumber ReadSectorsTag(ulong sectorAddress, uint length, uint track, SectorTagType tag,
                                      out byte[] buffer)
    {
        buffer = null;

        return ErrorNumber.NotSupported;
    }

    /// <inheritdoc />
    public List<Track> GetSessionTracks(Session session) => Tracks;

    /// <inheritdoc />
    public List<Track> GetSessionTracks(ushort session) => Tracks;

    #endregion

    private static void FillSpan(Stream stream, Span<byte> buffer)
    {
        while(!buffer.IsEmpty)
        {
            int n = stream.Read(buffer);
            if(n <= 0) throw new InvalidDataException("Unexpected end of compressed data.");
            buffer = buffer.Slice(n);
        }
    }

    private void DecodeBlock(int block, byte[] destination)
    {
        uint entry = _blockIndex[block];
        long start = (long)(entry & ~PLAIN_FLAG) << _align;
        long end = (long)(_blockIndex[block + 1] & ~PLAIN_FLAG) << _align;
        long storedLength = end - start;
        int expected = BlockLength(block);

        if(storedLength <= 0 || storedLength > _scratch.Length)
            throw new InvalidDataException($"Compressed block {block} has an invalid stored size.");

        Stream stream = _imageFilter.GetDataForkStream();

        stream.Position = start;
        Span<byte> stored = _scratch.AsSpan(0, (int)storedLength);
        FillSpan(stream, stored);

        if((entry & PLAIN_FLAG) != 0)
        {
            if(storedLength < expected)
                throw new InvalidDataException($"Compressed block {block} is shorter than expected.");

            stored.Slice(0, expected).CopyTo(destination);
            return;
        }

        if(_isLz4)
        {
            // Forced array copy since DecodeBuffer has no Span api.
            int decordBytes = LZ4.DecodeBuffer(stored.ToArray(), destination);
        }
        else
        {
            using MemoryStream input = new MemoryStream(_scratch, 0, (int)storedLength, writable: false);
            using DeflateStream deflate = new DeflateStream(input, CompressionMode.Decompress);
            FillSpan(deflate, destination.AsSpan(0, expected));
        }
    }

    private byte[] GetBlock(int block)
    {
        // Hit?
        for(int i = 0; i < BLOCK_CACHE_SIZE; i++)
        {
            if(_cachedBlock[i] == block)
            {
                _cacheStamp[i] = ++_tick;
                return _cacheData[i];
            }
        }

        // Miss: pick the least recently used slot (empty slots have stamp 0, so they go first).
        int victim = 0;
        for(int i = 1; i < BLOCK_CACHE_SIZE; i++)
        {
            if(_cacheStamp[i] < _cacheStamp[victim])
                victim = i;
        }

        _cachedBlock[victim] = -1;
        byte[] buffer = _cacheData[victim] ??= new byte[_blockSize];

        DecodeBlock(block, buffer);

        _cachedBlock[victim] = block;
        _cacheStamp[victim] = ++_tick;
        return buffer;
    }

    private int BlockLength(int block) => (int)Math.Min(_blockSize, _length - block * _blockSize);
}