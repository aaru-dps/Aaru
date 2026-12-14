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
//     Reads PCE sector images (PSI).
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

public sealed partial class PSI
{
#region IFloppyImage Members

    /// <inheritdoc />
    public ErrorNumber Open(IFilter imageFilter)
    {
        Stream stream = imageFilter.GetDataForkStream();

        if(!PceChunks.ReadHeader(stream, CHUNK_PSI, 4, out byte[] header) ||
           BinaryPrimitives.ReadUInt16BigEndian(header) != VERSION)
            return ErrorNumber.InvalidArgument;

        ushort defaultEncoding = BinaryPrimitives.ReadUInt16BigEndian(header.AsSpan(2)) switch
                                 {
                                     FORMAT_FM_SD  => PceSector.ENCODING_FM_SD,
                                     FORMAT_FM_HD  => PceSector.ENCODING_FM_HD,
                                     FORMAT_MFM_DD => PceSector.ENCODING_MFM_DD,
                                     FORMAT_MFM_HD => PceSector.ENCODING_MFM_HD,
                                     FORMAT_MFM_ED => PceSector.ENCODING_MFM_ED,
                                     FORMAT_GCR    => PceSector.ENCODING_GCR,
                                     _             => PceSector.ENCODING_UNKNOWN
                                 };

        AaruLogging.Debug(MODULE_NAME, "Default encoding 0x{0:X4}", defaultEncoding);

        List<PceSector> sectors  = [];
        StringBuilder   comments = new();
        PceSector       primary  = null;
        PceSector       last     = null;
        bool            ended    = false;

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
                    if(data.Length < 8) return ErrorNumber.InvalidArgument;

                    ushort cylinder = BinaryPrimitives.ReadUInt16BigEndian(data);
                    byte   flags    = data[6];

                    PceSector sector = new()
                    {
                        PhysicalCylinder = cylinder,
                        PhysicalHead     = data[2],
                        IdCylinder       = cylinder,
                        IdHead           = data[2],
                        IdSector         = data[3],
                        Encoding         = defaultEncoding,
                        Data             = new byte[BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(4))],
                        DataCrcError     = (flags & SECT_CRC_ERROR) != 0
                    };

                    if((flags & SECT_COMPRESSED) != 0) Array.Fill(sector.Data, data[7]);

                    if((flags & SECT_ALTERNATE) != 0)
                    {
                        if(primary is null)
                        {
                            AaruLogging.Debug(MODULE_NAME, "Alternate sector at {0} follows no sector", position);

                            return ErrorNumber.InvalidArgument;
                        }

                        primary.Alternates.Add(sector);
                    }
                    else
                    {
                        sectors.Add(sector);
                        primary = sector;
                    }

                    last = sector;

                    break;
                }
                case CHUNK_IBMF:
                case CHUNK_IBMM:
                    if(last is null || data.Length < 6) return ErrorNumber.InvalidArgument;

                    last.IdCylinder   =  data[0];
                    last.IdHead       =  data[1];
                    last.IdSector     =  data[2];
                    last.SizeCode     =  data[3];
                    last.IdCrcError   |= (data[4] & ID_CRC_ERROR)      != 0;
                    last.DataCrcError |= (data[4] & ID_DATA_CRC_ERROR) != 0;
                    last.Deleted      |= (data[4] & ID_DELETED)        != 0;
                    last.NoDataMark   |= (data[4] & ID_NO_DATA)        != 0;

                    last.Encoding = id == CHUNK_IBMF
                                        ? data[5] == 1 ? PceSector.ENCODING_FM_HD : PceSector.ENCODING_FM_SD
                                        : data[5] switch
                                          {
                                              1 => PceSector.ENCODING_MFM_HD,
                                              2 => PceSector.ENCODING_MFM_ED,
                                              _ => PceSector.ENCODING_MFM_DD
                                          };

                    break;
                case CHUNK_MACG:
                    if(last is null || data.Length < 18) return ErrorNumber.InvalidArgument;

                    last.IdCylinder   =  BinaryPrimitives.ReadUInt16BigEndian(data);
                    last.IdHead       =  data[2];
                    last.IdSector     =  data[3];
                    last.GcrFormat    =  data[4];
                    last.IdCrcError   |= (data[5] & ID_CRC_ERROR)      != 0;
                    last.DataCrcError |= (data[5] & ID_DATA_CRC_ERROR) != 0;
                    last.NoDataMark   |= (data[5] & MAC_NO_DATA)       != 0;
                    last.Encoding     =  PceSector.ENCODING_GCR;
                    last.Tags         =  data[6..18];

                    // A tag of zeros is how the format says it has none
                    if(last.Tags.All(static b => b == 0)) last.Tags = null;

                    break;
                case CHUNK_OFFS:
                {
                    if(last is null || data.Length < 4) return ErrorNumber.InvalidArgument;

                    uint offset = BinaryPrimitives.ReadUInt32BigEndian(data);
                    last.Position = offset == NO_POSITION ? null : offset;

                    break;
                }
                case CHUNK_TIME:
                    if(last is null || data.Length < 4) return ErrorNumber.InvalidArgument;

                    last.ReadTime = BinaryPrimitives.ReadUInt32BigEndian(data);

                    break;
                case PceChunks.DATA:
                    if(last is null) return ErrorNumber.InvalidArgument;

                    // The data sets the size of the sector
                    last.Data = data;

                    break;
                case PceChunks.WEAK:
                    if(last is null) return ErrorNumber.InvalidArgument;

                    // The mask sets the size of the sector too
                    if(data.Length != last.Data.Length)
                    {
                        byte[] resized = new byte[data.Length];
                        Array.Copy(last.Data, resized, Math.Min(data.Length, last.Data.Length));
                        last.Data = resized;
                    }

                    last.Weak = data;

                    break;
                default:
                    AaruLogging.Debug(MODULE_NAME, "Skipping unknown chunk 0x{0:X8} at {1}", id, position);

                    break;
            }
        }

        if(sectors.Count == 0) return ErrorNumber.InvalidArgument;

        _layout = PceSector.BuildLayout(sectors);

        List<PceSector> all = sectors.Concat(sectors.SelectMany(static s => s.Alternates)).ToList();
        List<SectorTagType> tags = [];

        if(all.Any(static s => s.Tags is not null)) tags.Add(SectorTagType.AppleSonyTag);

        if(all.Any(static s => s.Weak is not null)) tags.Add(SectorTagType.FloppyWeakMask);

        (ushort cylinders, byte heads, ushort sectorsPerTrack) = _layout.Geometry;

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
}