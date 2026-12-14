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
//     Writes PCE floppy disk container images (PFDC).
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
using Aaru.CommonTypes;
using Aaru.CommonTypes.AaruMetadata;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;
using Aaru.Logging;

namespace Aaru.Images;

public sealed partial class PFDC
{
#region IWritableFloppyImage Members

    /// <inheritdoc />
    public bool Create(string path, MediaType mediaType, Dictionary<string, string> options, ulong sectors,
                       uint negativeSectors, uint overflowSectors, uint sectorSize)
    {
        try
        {
            _writingStream = new FileStream(path, FileMode.Create, FileAccess.ReadWrite, FileShare.None);
        }
        catch(IOException ex)
        {
            ErrorMessage = string.Format(Localization.Could_not_create_new_image_file_exception_0, ex.Message);
            AaruLogging.Exception(ex, Localization.Could_not_create_new_image_file_exception_0, ex.Message);

            return false;
        }

        _writer = new PceFloppyWriter([SectorTagType.AppleSonyTag]);
        _writer.Create(mediaType, sectorSize);
        _imageInfo.MediaType = mediaType;
        _imageInfo.Comments  = null;
        IsWriting            = true;
        ErrorMessage         = null;

        return true;
    }

    /// <inheritdoc />
    public bool Close()
    {
        if(!IsWriting)
        {
            ErrorMessage = Localization.Image_is_not_opened_for_writing;

            return false;
        }

        List<PceSector> sectors = _writer.Collect();

        if(sectors is null)
        {
            ErrorMessage = _writer.ErrorMessage;

            return false;
        }

        if(sectors.Count == 0)
        {
            ErrorMessage = Localization.There_are_no_tracks_to_write;

            return false;
        }

        // Version 4, the last one, in two 16-bit words
        _writingStream.Seek(0, SeekOrigin.Begin);
        PceChunks.Write(_writingStream, CHUNK_PFDC, [0, 4, 0, 0]);
        PceChunks.WriteComment(_writingStream, _imageInfo.Comments);

        foreach(PceSector sector in sectors)
        {
            WriteSector(sector, false);

            foreach(PceSector alternate in sector.Alternates) WriteSector(alternate, true);
        }

        PceChunks.Write(_writingStream, PceChunks.END, []);

        _writingStream.SetLength(_writingStream.Position);
        _writingStream.Flush();
        _writingStream.Close();

        IsWriting    = false;
        ErrorMessage = null;

        return true;
    }

    /// <inheritdoc />
    public bool SetImageInfo(ImageInfo imageInfo)
    {
        // The comments are kept as a TEXT chunk
        _imageInfo.Comments = imageInfo.Comments;

        return true;
    }

    /// <inheritdoc />
    public bool SetDumpHardware(List<DumpHardware> dumpHardware) => false;

    /// <inheritdoc />
    public bool SetMetadata(Metadata metadata) => false;

    /// <inheritdoc />
    public bool SetGeometry(uint cylinders, uint heads, uint sectorsPerTrack) =>
        _writer.SetGeometry(cylinders, heads, sectorsPerTrack);

    /// <inheritdoc />
    public bool WriteMediaTag(byte[] data, MediaTagType tag)
    {
        ErrorMessage = Localization.Writing_media_tags_is_not_supported;

        return false;
    }

    /// <inheritdoc />
    public bool WriteSector(byte[] data, ulong sectorAddress, bool negative, SectorStatus sectorStatus) =>
        WriterResult(_writer.WriteSectors(data, sectorAddress, negative, 1, [sectorStatus], false));

    /// <inheritdoc />
    public bool WriteSectorLong(byte[] data, ulong sectorAddress, bool negative, SectorStatus sectorStatus) =>
        WriterResult(_writer.WriteSectors(data, sectorAddress, negative, 1, [sectorStatus], true));

    /// <inheritdoc />
    public bool WriteSectors(byte[] data, ulong sectorAddress, bool negative, uint length,
                             SectorStatus[] sectorStatus) =>
        WriterResult(_writer.WriteSectors(data, sectorAddress, negative, length, sectorStatus, false));

    /// <inheritdoc />
    public bool WriteSectorsLong(byte[] data, ulong sectorAddress, bool negative, uint length,
                                 SectorStatus[] sectorStatus) =>
        WriterResult(_writer.WriteSectors(data, sectorAddress, negative, length, sectorStatus, true));

    /// <inheritdoc />
    public bool WriteSectorTag(byte[] data, ulong sectorAddress, bool negative, SectorTagType tag) =>
        WriterResult(_writer.WriteSectorsTag(data, sectorAddress, negative, 1, tag));

    /// <inheritdoc />
    public bool WriteSectorsTag(byte[] data, ulong sectorAddress, bool negative, uint length, SectorTagType tag) =>
        WriterResult(_writer.WriteSectorsTag(data, sectorAddress, negative, length, tag));

    /// <inheritdoc />
    /// <remarks>PFDC keeps no mappings: they are found again from the sectors when the image is read</remarks>
    public bool SetFloppyMappings(FloppyMapping[] mappings) => true;

    /// <inheritdoc />
    public bool SetFloppySkewTable(byte table, ushort[] entries) => true;

    /// <inheritdoc />
    public bool SetFloppyPieceTable(byte table, FloppyPiece[] pieces) => true;

    /// <inheritdoc />
    public bool WriteFloppyTrack(FloppyTrackInfo info, FloppySectorInfo[] sectors, byte[] data) =>
        WriterResult(_writer.WriteTrack(info, sectors, data, false));

    /// <inheritdoc />
    public bool WriteFloppyTrackLong(FloppyTrackInfo info, FloppySectorInfo[] sectors, byte[] data) =>
        WriterResult(_writer.WriteTrack(info, sectors, data, true));

    /// <inheritdoc />
    public bool WriteFloppySector(uint head, ushort track, byte subTrack, uint slot, FloppySectorInfo info,
                                  byte[] data) =>
        WriterResult(_writer.WriteSector(head, track, subTrack, slot, info, data, false));

    /// <inheritdoc />
    public bool WriteFloppySectorLong(uint head, ushort track, byte subTrack, uint slot, FloppySectorInfo info,
                                      byte[] data) =>
        WriterResult(_writer.WriteSector(head, track, subTrack, slot, info, data, true));

    /// <inheritdoc />
    public bool WriteFloppySectorTag(uint head, ushort track, byte subTrack, uint slot, SectorTagType tag,
                                     byte[] data) =>
        WriterResult(_writer.WriteSectorTag(head, track, subTrack, slot, tag, data));

    /// <inheritdoc />
    public bool SetFloppyTrackInfo(FloppyTrackInfo info) => WriterResult(_writer.SetTrackInfo(info));

    /// <inheritdoc />
    public bool ClearFloppyTrack(uint head, ushort track, byte subTrack) =>
        WriterResult(_writer.ClearTrack(head, track, subTrack));

#endregion

    /// <summary>Takes the writer's error message when a write fails</summary>
    bool WriterResult(bool result)
    {
        if(!IsWriting)
        {
            ErrorMessage = Localization.Image_is_not_opened_for_writing;

            return false;
        }

        ErrorMessage = result ? null : _writer.ErrorMessage;

        return result;
    }

    /// <summary>Writes a version 4 sector's chunks: its header, tags and data</summary>
    void WriteSector(PceSector sector, bool alternate)
    {
        byte[] data       = sector.Data ?? [];
        bool   compressed = data.Length > 0 && data.All(b => b == data[0]);

        ushort flags = 0;

        if(sector.IdCrcError) flags |= V4_ID_CRC;

        if(sector.DataCrcError) flags |= V4_DATA_CRC;

        if(sector.Deleted) flags |= V4_DELETED;

        if(sector.NoDataMark) flags |= V4_NO_DATA;

        if(alternate) flags |= V4_ALTERNATE;

        if(compressed) flags |= V4_COMPRESSED;

        byte[] header = new byte[18];
        BinaryPrimitives.WriteUInt16BigEndian(header,              sector.PhysicalCylinder);
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(2),  sector.PhysicalHead);
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(4),  sector.IdCylinder);
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(6),  sector.IdHead);
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(8),  sector.IdSector);
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(10), (ushort)data.Length);

        // The size code of FM and MFM sectors, the format byte of GCR ones
        header[12] = sector.Encoding == PceSector.ENCODING_GCR ? sector.GcrFormat : sector.EffectiveSizeCode;
        header[13] = compressed ? data[0] : (byte)0;
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(14), flags);
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(16), sector.Encoding);
        PceChunks.Write(_writingStream, CHUNK_SECT, header);

        if(sector.Tags is not null && sector.Tags.Any(static b => b != 0))
            PceChunks.Write(_writingStream, CHUNK_TAGS, sector.Tags.AsSpan(0, Math.Min(sector.Tags.Length, MAX_TAGS)));

        if(!compressed && !sector.NoDataMark && data.Length > 0) PceChunks.Write(_writingStream, PceChunks.DATA, data);
    }
}