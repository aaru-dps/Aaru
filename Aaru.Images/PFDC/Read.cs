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
//     Reads PCE floppy disk container images (PFDC).
//
// --[ License ] --------------------------------------------------------------
//
//     Permission is hereby granted, free of charge, to any person obtaining a
//     copy of this software and associated documentation files (the
//     "Software"), to deal in the Software without restriction, including
//     without limitation the rights to use, copy, modify, merge, publish,
//     distribute, sublicense, and/or sell copies of the Software, and to
//     permit persons to whom the Software is furnished to do so, subject to
//     the following conditions:
//
//     The above copyright notice and this permission notice shall be included
//     in all copies or substantial portions of the Software.
//
//     THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS
//     OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF
//     MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT.
//     IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY
//     CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT,
//     TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE
//     SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.Logging;

namespace Aaru.Images;

public sealed partial class PFDC
{
#region IFloppyImage Members

    /// <inheritdoc />
    public ErrorNumber Open(IFilter imageFilter)
    {
        Stream stream  = imageFilter.GetDataForkStream();
        int    version = DetectVersion(stream);

        if(version < 0) return ErrorNumber.InvalidArgument;

        AaruLogging.Debug(MODULE_NAME, "Version {0}", version);

        List<PceSector> sectors  = [];
        StringBuilder   comments = new();

        ErrorNumber errno = version switch
                            {
                                0 => ReadVersion0(stream, sectors),
                                1 => ReadVersion1(stream, sectors),
                                2 => ReadVersion2(stream, sectors, comments),
                                _ => ReadVersion4(stream, sectors, comments)
                            };

        if(errno != ErrorNumber.NoError) return errno;

        if(sectors.Count == 0) return ErrorNumber.InvalidArgument;

        _layout = PceSector.BuildLayout(sectors);

        List<PceSector>     all  = sectors.Concat(sectors.SelectMany(static s => s.Alternates)).ToList();
        List<SectorTagType> tags = [];

        if(all.Any(static s => s.Tags is not null)) tags.Add(SectorTagType.AppleSonyTag);

        (ushort cylinders, byte heads, ushort sectorsPerTrack) = _layout.Geometry;

        _imageInfo.Version              = version.ToString();
        _imageInfo.ReadableSectorTags   = tags;
        _imageInfo.Sectors              = _layout.UserSectors;
        _imageInfo.OverflowSectors      = (uint)_layout.OverflowSectors;
        _imageInfo.SectorSize           = _layout.SectorSize;
        _imageInfo.Cylinders            = cylinders;
        _imageInfo.Heads                = heads;
        _imageInfo.SectorsPerTrack      = sectorsPerTrack;
        _imageInfo.MediaType            = _layout.GuessMediaType();
        _imageInfo.MetadataMediaType    = MetadataMediaType.BlockMedia;
        _imageInfo.ImageSize            = (ulong)all.Sum(static s => s.Data?.Length ?? 0);
        _imageInfo.CreationTime         = imageFilter.CreationTime;
        _imageInfo.LastModificationTime = imageFilter.LastWriteTime;
        _imageInfo.MediaTitle           = Path.GetFileNameWithoutExtension(imageFilter.Filename);
        _imageInfo.Comments             = comments.Length > 0 ? comments.ToString() : null;

        AaruLogging.Debug(MODULE_NAME,
                          "{0} sectors, {1} alternates, {2} user sectors, media type {3}",
                          sectors.Count,
                          all.Count - sectors.Count,
                          _imageInfo.Sectors,
                          _imageInfo.MediaType);

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadMediaTag(MediaTagType tag, out byte[] buffer)
    {
        buffer = null;

        return ErrorNumber.NotSupported;
    }

    /// <inheritdoc />
    public ErrorNumber ReadSector(ulong            sectorAddress, bool negative, out byte[] buffer,
                                  out SectorStatus sectorStatus) =>
        _layout.ReadSector(sectorAddress, negative, out buffer, out sectorStatus);

    /// <inheritdoc />
    public ErrorNumber ReadSectors(ulong              sectorAddress, bool negative, uint length, out byte[] buffer,
                                   out SectorStatus[] sectorStatus) =>
        _layout.ReadSectors(sectorAddress, negative, length, out buffer, out sectorStatus);

    /// <inheritdoc />
    public ErrorNumber ReadSectorLong(ulong            sectorAddress, bool negative, out byte[] buffer,
                                      out SectorStatus sectorStatus) =>
        _layout.ReadSectorLong(sectorAddress, negative, out buffer, out sectorStatus);

    /// <inheritdoc />
    public ErrorNumber ReadSectorsLong(ulong              sectorAddress, bool negative, uint length, out byte[] buffer,
                                       out SectorStatus[] sectorStatus) =>
        _layout.ReadSectorsLong(sectorAddress, negative, length, out buffer, out sectorStatus);

    /// <inheritdoc />
    public ErrorNumber ReadSectorTag(ulong sectorAddress, bool negative, SectorTagType tag, out byte[] buffer) =>
        _layout.ReadSectorTag(sectorAddress, negative, tag, out buffer);

    /// <inheritdoc />
    public ErrorNumber ReadSectorsTag(ulong      sectorAddress, bool negative, uint length, SectorTagType tag,
                                      out byte[] buffer) =>
        _layout.ReadSectorsTag(sectorAddress, negative, length, tag, out buffer);

#endregion

    /// <summary>The PCE encoding of an encoding of the older versions at a data rate in bit/s</summary>
    static ushort OldEncoding(byte encoding, uint rate) => encoding switch
    {
        OLD_ENCODING_FM => rate >= 187500 ? PceSector.ENCODING_FM_HD : PceSector.ENCODING_FM_SD,
        OLD_ENCODING_MFM => rate switch
                            {
                                >= 750000 => PceSector.ENCODING_MFM_ED,
                                >= 375000 => PceSector.ENCODING_MFM_HD,
                                _         => PceSector.ENCODING_MFM_DD
                            },
        OLD_ENCODING_GCR => PceSector.ENCODING_GCR,
        _                => PceSector.ENCODING_UNKNOWN
    };

    /// <summary>Reads a sector's data: one byte repeated if compressed, else its bytes</summary>
    /// <returns><c>false</c> if the file ends first</returns>
    static bool ReadData(Stream stream, PceSector sector, int size, bool compressed)
    {
        sector.Data = new byte[size];

        if(compressed)
        {
            int fill = stream.ReadByte();

            if(fill < 0) return false;

            Array.Fill(sector.Data, (byte)fill);

            return true;
        }

        if(stream.Length - stream.Position < size) return false;

        stream.ReadExactly(sector.Data);

        return true;
    }

    /// <summary>Adds a sector to the list, or as an alternate of the last sector of it</summary>
    /// <returns><c>false</c> if it is an alternate with no sector before</returns>
    static bool AddSector(List<PceSector> sectors, PceSector sector, bool alternate)
    {
        if(!alternate)
        {
            sectors.Add(sector);

            return true;
        }

        if(sectors.Count == 0) return false;

        sectors[^1].Alternates.Add(sector);

        return true;
    }

    /// <summary>Reads the sectors of a version 0 file: 12-byte headers with the encoding in the flags</summary>
    static ErrorNumber ReadVersion0(Stream stream, List<PceSector> sectors)
    {
        byte[] header = new byte[OLD_HEADER_SIZE];
        stream.Seek(0, SeekOrigin.Begin);
        stream.ReadExactly(header);

        uint count = BinaryPrimitives.ReadUInt32BigEndian(header.AsSpan(8));
        stream.Seek(BinaryPrimitives.ReadUInt32BigEndian(header.AsSpan(12)), SeekOrigin.Begin);

        byte[] entry = new byte[12];

        for(uint i = 0; i < count; i++)
        {
            if(stream.Length - stream.Position < entry.Length) return ErrorNumber.InvalidArgument;

            stream.ReadExactly(entry);

            byte flags = entry[5];
            uint rate  = BinaryPrimitives.ReadUInt32BigEndian(entry.AsSpan(8));

            PceSector sector = new()
            {
                PhysicalCylinder = entry[0],
                PhysicalHead     = entry[1],
                IdCylinder       = entry[2],
                IdHead           = entry[3],
                IdSector         = entry[4],
                IdCrcError       = (flags & V0_ID_CRC)   != 0,
                DataCrcError     = (flags & V0_DATA_CRC) != 0,
                Deleted          = (flags & V0_DELETED)  != 0,
                Encoding = (flags & V0_FM) != 0
                               ? OldEncoding(OLD_ENCODING_FM, rate)
                               : (flags & V0_MFM) != 0
                                   ? OldEncoding(OLD_ENCODING_MFM, rate)
                                   : PceSector.ENCODING_UNKNOWN
            };

            if(!ReadData(stream, sector, BinaryPrimitives.ReadUInt16BigEndian(entry.AsSpan(6)),
                         (flags & V0_COMPRESSED) != 0))
                return ErrorNumber.InvalidArgument;

            sectors.Add(sector);
        }

        return ErrorNumber.NoError;
    }

    /// <summary>Reads the sectors of a version 1 file: 16-byte headers starting with 'S'</summary>
    static ErrorNumber ReadVersion1(Stream stream, List<PceSector> sectors)
    {
        byte[] header = new byte[OLD_HEADER_SIZE];
        stream.Seek(0, SeekOrigin.Begin);
        stream.ReadExactly(header);

        uint count = BinaryPrimitives.ReadUInt32BigEndian(header.AsSpan(8));
        stream.Seek(BinaryPrimitives.ReadUInt32BigEndian(header.AsSpan(12)), SeekOrigin.Begin);

        byte[] entry = new byte[16];

        for(uint i = 0; i < count; i++)
        {
            if(stream.Length - stream.Position < entry.Length) return ErrorNumber.InvalidArgument;

            stream.ReadExactly(entry);

            if(entry[0] != 'S') return ErrorNumber.InvalidArgument;

            uint flags = BinaryPrimitives.ReadUInt32BigEndian(entry.AsSpan(12));
            uint rate  = BinaryPrimitives.ReadUInt32BigEndian(entry.AsSpan(8)) & 0xFFFFFF;

            PceSector sector = new()
            {
                PhysicalCylinder = entry[1],
                PhysicalHead     = entry[2],
                IdCylinder       = entry[3],
                IdHead           = entry[4],
                IdSector         = entry[5],
                IdCrcError       = (flags & V1_ID_CRC)   != 0,
                DataCrcError     = (flags & V1_DATA_CRC) != 0,
                Deleted          = (flags & V1_DELETED)  != 0,
                Encoding         = OldEncoding(entry[8], rate)
            };

            if(!ReadData(stream, sector, BinaryPrimitives.ReadUInt16BigEndian(entry.AsSpan(6)),
                         (flags & V1_COMPRESSED) != 0) ||
               !AddSector(sectors, sector, (flags & V1_ALTERNATE) != 0))
                return ErrorNumber.InvalidArgument;
        }

        return ErrorNumber.NoError;
    }

    /// <summary>Continues a CRC of version 2</summary>
    static uint Version2Crc(uint crc, ReadOnlySpan<byte> data)
    {
        foreach(byte b in data)
        {
            crc ^= (uint)b << 24;

            for(int bit = 0; bit < 8; bit++) crc = (crc & 0x80000000) != 0 ? crc << 1 ^ V2_CRC_POLY : crc << 1;
        }

        return crc;
    }

    /// <summary>Reads the sectors of a version 2 file: chunks with 16-bit IDs and sizes, and the file's CRC</summary>
    static ErrorNumber ReadVersion2(Stream stream, List<PceSector> sectors, StringBuilder comments)
    {
        byte[] header = new byte[OLD_HEADER_SIZE];
        stream.Seek(0, SeekOrigin.Begin);
        stream.ReadExactly(header);

        uint   offset  = BinaryPrimitives.ReadUInt32BigEndian(header.AsSpan(12));
        uint   fileCrc = Version2Crc(0xFFFFFFFF, header);
        byte[] gap     = new byte[offset - OLD_HEADER_SIZE];
        stream.ReadExactly(gap);
        fileCrc = Version2Crc(fileCrc, gap);

        PceSector last  = null;
        bool      ended = false;

        while(!ended)
        {
            if(stream.Length - stream.Position < 8) return ErrorNumber.InvalidArgument;

            byte[] chunkHeader = new byte[4];
            stream.ReadExactly(chunkHeader);

            ushort id   = BinaryPrimitives.ReadUInt16BigEndian(chunkHeader);
            ushort size = BinaryPrimitives.ReadUInt16BigEndian(chunkHeader.AsSpan(2));

            if(stream.Length - stream.Position < size + 4) return ErrorNumber.InvalidArgument;

            byte[] data = new byte[size];
            byte[] crc  = new byte[4];
            stream.ReadExactly(data);
            stream.ReadExactly(crc);

            if(Version2Crc(Version2Crc(0, chunkHeader), data) != BinaryPrimitives.ReadUInt32BigEndian(crc))
                AaruLogging.Debug(MODULE_NAME, "Chunk 0x{0:X4} at {1} has a wrong CRC", id, stream.Position - size - 8);

            fileCrc = Version2Crc(Version2Crc(Version2Crc(fileCrc, chunkHeader), data), crc);

            switch(id)
            {
                case V2_END:
                    ended = true;

                    break;
                case V2_COMMENT:
                    if(comments.Length > 0) comments.Append('\n');

                    comments.Append(PceChunks.Comment(data));

                    break;
                case V2_TAGS:
                    if(last is null) return ErrorNumber.InvalidArgument;

                    last.Tags = data.Length > MAX_TAGS ? data[..MAX_TAGS] : data;

                    break;
                case V2_SECTOR:
                {
                    if(data.Length < 12) return ErrorNumber.InvalidArgument;

                    byte flags = data[0];
                    int  bytes = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(6));
                    uint rate  = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(8)) & 0xFFFFFF;

                    PceSector sector = new()
                    {
                        PhysicalCylinder = data[1],
                        PhysicalHead     = data[2],
                        IdCylinder       = data[3],
                        IdHead           = data[4],
                        IdSector         = data[5],
                        IdCrcError       = (flags & V2_ID_CRC)   != 0,
                        DataCrcError     = (flags & V2_DATA_CRC) != 0,
                        Deleted          = (flags & V2_DELETED)  != 0,
                        NoDataMark       = (flags & V2_NO_DATA)  != 0,
                        Encoding         = OldEncoding(data[8], rate),
                        Data             = new byte[bytes]
                    };

                    if((flags & V2_COMPRESSED) != 0)
                    {
                        if(data.Length < 13) return ErrorNumber.InvalidArgument;

                        Array.Fill(sector.Data, data[12]);
                    }
                    else
                    {
                        if(data.Length < 12 + bytes) return ErrorNumber.InvalidArgument;

                        Array.Copy(data, 12, sector.Data, 0, bytes);
                    }

                    if(!AddSector(sectors, sector, (flags & V2_ALTERNATE) != 0)) return ErrorNumber.InvalidArgument;

                    last = sector;

                    break;
                }
            }
        }

        if(stream.Length - stream.Position >= 4)
        {
            byte[] stored = new byte[4];
            stream.ReadExactly(stored);

            if(BinaryPrimitives.ReadUInt32BigEndian(stored) != fileCrc)
                AaruLogging.Debug(MODULE_NAME, "The file's CRC is wrong");
        }

        return ErrorNumber.NoError;
    }

    /// <summary>Reads the sectors of a version 4 file: chunks as PSI's</summary>
    static ErrorNumber ReadVersion4(Stream stream, List<PceSector> sectors, StringBuilder comments)
    {
        PceChunks.ReadHeader(stream, CHUNK_PFDC, 4, out _);

        PceSector last  = null;
        bool      ended = false;

        while(!ended)
        {
            long position = stream.Position;

            if(!PceChunks.Read(stream, out uint id, out byte[] data, out bool crcOk))
            {
                AaruLogging.Debug(MODULE_NAME, "Image ends at {0} with no end chunk", position);

                break;
            }

            if(!crcOk) AaruLogging.Debug(MODULE_NAME, "Chunk 0x{0:X8} at {1} has a wrong CRC", id, position);

            switch(id)
            {
                case PceChunks.END:
                    ended = true;

                    break;
                case PceChunks.TEXT:
                    if(comments.Length > 0) comments.Append('\n');

                    comments.Append(PceChunks.Comment(data));

                    break;
                case CHUNK_SECT:
                {
                    if(data.Length < 18) return ErrorNumber.InvalidArgument;

                    ushort flags    = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(14));
                    ushort encoding = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(16));

                    PceSector sector = new()
                    {
                        PhysicalCylinder = BinaryPrimitives.ReadUInt16BigEndian(data),
                        PhysicalHead     = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(2)),
                        IdCylinder       = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(4)),
                        IdHead           = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(6)),
                        IdSector         = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(8)),
                        IdCrcError       = (flags & V4_ID_CRC)   != 0,
                        DataCrcError     = (flags & V4_DATA_CRC) != 0,
                        Deleted          = (flags & V4_DELETED)  != 0,
                        NoDataMark       = (flags & V4_NO_DATA)  != 0,
                        Encoding         = encoding,
                        Data             = new byte[BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(10))]
                    };

                    // The extra byte is the size code of FM and MFM sectors, the format byte of GCR ones
                    if(encoding == PceSector.ENCODING_GCR)
                        sector.GcrFormat = data[12];
                    else if(encoding != PceSector.ENCODING_UNKNOWN) sector.SizeCode = data[12];

                    if((flags & V4_COMPRESSED) != 0) Array.Fill(sector.Data, data[13]);

                    if(!AddSector(sectors, sector, (flags & V4_ALTERNATE) != 0)) return ErrorNumber.InvalidArgument;

                    last = sector;

                    break;
                }
                case PceChunks.DATA:
                    if(last is null) return ErrorNumber.InvalidArgument;

                    // Up to the sector's size
                    Array.Copy(data, last.Data, Math.Min(data.Length, last.Data.Length));

                    break;
                case CHUNK_TAGS:
                    if(last is null) return ErrorNumber.InvalidArgument;

                    last.Tags = data.Length > MAX_TAGS ? data[..MAX_TAGS] : data;

                    break;
                default:
                    AaruLogging.Debug(MODULE_NAME, "Skipping unknown chunk 0x{0:X8} at {1}", id, position);

                    break;
            }
        }

        return ErrorNumber.NoError;
    }
}