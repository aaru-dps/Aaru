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
//     Writes PCE sector images (PSI).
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

public sealed partial class PSI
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

        _writer = new PceFloppyWriter([SectorTagType.AppleSonyTag, SectorTagType.FloppyWeakMask]);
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

        // The default format is the first sector's, as PCE takes it
        ushort defaultEncoding = sectors[0].Encoding;

        byte[] header = new byte[4];
        BinaryPrimitives.WriteUInt16BigEndian(header,             VERSION);
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(2), defaultEncoding switch
                                                                  {
                                                                      PceSector.ENCODING_FM_SD  => FORMAT_FM_SD,
                                                                      PceSector.ENCODING_FM_HD  => FORMAT_FM_HD,
                                                                      PceSector.ENCODING_MFM_DD => FORMAT_MFM_DD,
                                                                      PceSector.ENCODING_MFM_HD => FORMAT_MFM_HD,
                                                                      PceSector.ENCODING_MFM_ED => FORMAT_MFM_ED,
                                                                      PceSector.ENCODING_GCR    => FORMAT_GCR,
                                                                      _                         => 0
                                                                  });

        _writingStream.Seek(0, SeekOrigin.Begin);
        PceChunks.Write(_writingStream, CHUNK_PSI, header);
        PceChunks.WriteComment(_writingStream, _imageInfo.Comments);

        foreach(PceSector sector in sectors)
        {
            WriteSector(sector, false, defaultEncoding);

            foreach(PceSector alternate in sector.Alternates) WriteSector(alternate, true, defaultEncoding);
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
    /// <remarks>PSI keeps no mappings: they are found again from the sectors when the image is read</remarks>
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

    /// <summary>Writes a sector's chunks: header, ID field if not the default, position, data and weak bits</summary>
    void WriteSector(PceSector sector, bool alternate, ushort defaultEncoding)
    {
        byte[] data       = sector.Data ?? [];
        bool   compressed = data.Length > 0 && data.All(b => b == data[0]);

        byte flags = 0;

        if(compressed) flags |= SECT_COMPRESSED;

        if(alternate) flags |= SECT_ALTERNATE;

        if(sector.DataCrcError) flags |= SECT_CRC_ERROR;

        byte[] header = new byte[8];
        BinaryPrimitives.WriteUInt16BigEndian(header,             sector.PhysicalCylinder);
        header[2] = (byte)sector.PhysicalHead;
        header[3] = (byte)sector.IdSector;
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(4), (ushort)data.Length);
        header[6] = flags;
        header[7] = compressed ? data[0] : (byte)0;
        PceChunks.Write(_writingStream, CHUNK_SECT, header);

        bool idDiffers = sector.IdCylinder != sector.PhysicalCylinder ||
                         sector.IdHead     != sector.PhysicalHead     ||
                         sector.Encoding   != defaultEncoding         ||
                         sector.IdCrcError                            ||
                         sector.NoDataMark;

        if(sector.Encoding == PceSector.ENCODING_GCR)
        {
            if(idDiffers || sector.GcrFormat != 0 || sector.Tags is not null)
            {
                byte[] macg = new byte[18];
                BinaryPrimitives.WriteUInt16BigEndian(macg, sector.IdCylinder);
                macg[2] = (byte)sector.IdHead;
                macg[3] = (byte)sector.IdSector;
                macg[4] = sector.GcrFormat;
                macg[5] = (byte)((sector.IdCrcError ? ID_CRC_ERROR : 0)        |
                                 (sector.DataCrcError ? ID_DATA_CRC_ERROR : 0) |
                                 (sector.NoDataMark ? MAC_NO_DATA : 0));

                sector.Tags?.AsSpan(0, Math.Min(sector.Tags.Length, PceSector.MAC_TAG_SIZE)).CopyTo(macg.AsSpan(6));

                PceChunks.Write(_writingStream, CHUNK_MACG, macg);
            }
        }
        else if(sector.Encoding != PceSector.ENCODING_UNKNOWN)
        {
            byte sizeCode = sector.EffectiveSizeCode;

            if(idDiffers || sector.Deleted || sizeCode > 8 || 128 << sizeCode != data.Length)
            {
                bool fm = sector.Encoding is PceSector.ENCODING_FM_SD or PceSector.ENCODING_FM_HD;

                byte[] id =
                [
                    (byte)sector.IdCylinder, (byte)sector.IdHead, (byte)sector.IdSector, sizeCode,
                    (byte)((sector.IdCrcError ? ID_CRC_ERROR : 0)        |
                           (sector.DataCrcError ? ID_DATA_CRC_ERROR : 0) |
                           (sector.Deleted ? ID_DELETED : 0)             |
                           (sector.NoDataMark ? ID_NO_DATA : 0)),
                    sector.Encoding switch
                    {
                        PceSector.ENCODING_FM_HD or PceSector.ENCODING_MFM_HD => 1,
                        PceSector.ENCODING_MFM_ED                             => 2,
                        _                                                     => 0
                    }
                ];

                PceChunks.Write(_writingStream, fm ? CHUNK_IBMF : CHUNK_IBMM, id);
            }
        }

        if(sector.Position.HasValue)
        {
            byte[] position = new byte[4];
            BinaryPrimitives.WriteUInt32BigEndian(position, sector.Position.Value);
            PceChunks.Write(_writingStream, CHUNK_OFFS, position);
        }

        if(sector.ReadTime != 0 && sector.ReadTime != 8 * (uint)data.Length)
        {
            byte[] time = new byte[4];
            BinaryPrimitives.WriteUInt32BigEndian(time, sector.ReadTime);
            PceChunks.Write(_writingStream, CHUNK_TIME, time);
        }

        if(!compressed && data.Length > 0) PceChunks.Write(_writingStream, PceChunks.DATA, data);

        if(sector.Weak is not null && data.Length > 0 && sector.Weak.Any(static b => b != 0))
        {
            byte[] weak = new byte[data.Length];
            Array.Copy(sector.Weak, weak, Math.Min(weak.Length, sector.Weak.Length));
            PceChunks.Write(_writingStream, PceChunks.WEAK, weak);
        }
    }
}