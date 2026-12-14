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
//     Reads David Keil's TRS-80 DMK disk images.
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
using System.Linq;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Flux;
using Aaru.Helpers;
using Aaru.Logging;

namespace Aaru.Images;

public sealed partial class Dmk
{
#region IMediaImage Members

    /// <inheritdoc />
    public ErrorNumber Open(IFilter imageFilter)
    {
        Stream stream = imageFilter.GetDataForkStream();

        if(stream.Length < HEADER_SIZE + TRACK_HEADER_SIZE) return ErrorNumber.InvalidArgument;

        byte[] image = new byte[stream.Length];
        stream.Seek(0, SeekOrigin.Begin);
        stream.EnsureRead(image, 0, image.Length);

        if(!ValidHeader(image, image.Length, out int tracks, out int heads, out int trackLength))
            return ErrorNumber.InvalidArgument;

        byte options = image[4];

        // Single density bytes are stored twice, to keep the timing of double density, unless an option says otherwise
        int fmStride = (options & (OPTION_SINGLE_DENSITY | OPTION_IGNORE_DENSITY)) != 0 ? 1 : 2;

        AaruLogging.Debug(MODULE_NAME, Localization.Dmk_0_tracks_1_sides_2_bytes_per_track_options_3, tracks, heads,
                          trackLength, options);

        if((options & OPTION_RX02) != 0) AaruLogging.Debug(MODULE_NAME, Localization.Dmk_RX02_data_is_not_decoded);

        _layout = new FloppyLayout();

        for(int t = 0; t < tracks; t++)
        {
            for(int h = 0; h < heads; h++)
            {
                int start = HEADER_SIZE + (t * heads + h) * trackLength;

                if(!ValidTrack(image.AsSpan(start, trackLength).ToArray()))
                {
                    AaruLogging.Debug(MODULE_NAME, Localization.Dmk_track_0_head_1_has_an_invalid_table, t, h);

                    return ErrorNumber.InvalidArgument;
                }

                AddTrack(image, start, trackLength, (ushort)t, (byte)h, fmStride);
            }
        }

        _layout.Complete();

        _imageInfo.Sectors         = _layout.UserSectors;
        _imageInfo.OverflowSectors = (uint)_layout.OverflowSectors;
        _imageInfo.SectorSize      = _layout.SectorSize;

        AaruLogging.Debug(MODULE_NAME, Localization.Got_0_sectors, _imageInfo.Sectors);

        // Result of the checksums of the first instance of every address
        _sectorChecksums = new Dictionary<ulong, bool?>();

        foreach(FloppyTrackInfo track in _layout.FloppyTracks)
        {
            if(_layout.GetFloppyTrackLayout(track.Head, track.Track, track.SubTrack, out _,
                                            out FloppySectorInfo[] slots) !=
               ErrorNumber.NoError)
                continue;

            foreach(FloppySectorInfo slot in slots.Where(static s => s.AddressKind != FloppyAddressKind.None &&
                                                                     s.TwinIndex   == 0))
            {
                _sectorChecksums[slot.SectorAddress] = slot.Status == SectorStatus.NotDumped
                                                           ? null
                                                           : (slot.Flags & (FloppySectorFlags.IdCrcError |
                                                                            FloppySectorFlags.DataCrcError)) ==
                                                             0;
            }
        }

        _imageInfo.ImageSize            = (ulong)imageFilter.DataForkLength;
        _imageInfo.CreationTime         = imageFilter.CreationTime;
        _imageInfo.LastModificationTime = imageFilter.LastWriteTime;
        _imageInfo.MediaTitle           = Path.GetFileNameWithoutExtension(imageFilter.Filename);
        _imageInfo.MediaType            = _layout.GuessMediaType();
        _imageInfo.MetadataMediaType    = MetadataMediaType.BlockMedia;
        _imageInfo.ReadableSectorTags.Add(SectorTagType.FloppyAddressMark);
        _imageInfo.ReadableSectorTags.Add(SectorTagType.FloppyDataMark);
        _imageInfo.ReadableSectorTags.Add(SectorTagType.FloppyDataChecksum);

        // The geometry is that of the user sectors, whatever the media type
        (_imageInfo.Cylinders, _imageInfo.Heads, _imageInfo.SectorsPerTrack) = _layout.Geometry;

        return ErrorNumber.NoError;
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
    public ErrorNumber ReadSectorTag(ulong sectorAddress, bool negative, SectorTagType tag, out byte[] buffer) =>
        _layout.ReadSectorTag(sectorAddress, negative, tag, out buffer);

    /// <inheritdoc />
    public ErrorNumber ReadSectorsTag(ulong      sectorAddress, bool negative, uint length, SectorTagType tag,
                                      out byte[] buffer) =>
        _layout.ReadSectorsTag(sectorAddress, negative, length, tag, out buffer);

    /// <inheritdoc />
    public ErrorNumber ReadSectorLong(ulong            sectorAddress, bool negative, out byte[] buffer,
                                      out SectorStatus sectorStatus) =>
        _layout.ReadSectorLong(sectorAddress, negative, out buffer, out sectorStatus);

    /// <inheritdoc />
    public ErrorNumber ReadSectorsLong(ulong              sectorAddress, bool negative, uint length, out byte[] buffer,
                                       out SectorStatus[] sectorStatus) =>
        _layout.ReadSectorsLong(sectorAddress, negative, length, out buffer, out sectorStatus);

#endregion

    /// <summary>Decodes the sectors of a track, in the order of its ID address mark pointers, into the layout</summary>
    /// <param name="image">The whole image</param>
    /// <param name="start">Offset of the track in the image</param>
    /// <param name="trackLength">Bytes of the track, its table of pointers included</param>
    /// <param name="track">Physical track</param>
    /// <param name="head">Physical head</param>
    /// <param name="fmStride">How many times each single density byte is stored</param>
    void AddTrack(byte[] image, int start, int trackLength, ushort track, byte head, int fmStride)
    {
        int body = trackLength - TRACK_HEADER_SIZE;

        // A byte of the track by its offset from the start of the track, wrapping within the track's bytes, never into
        // the table of pointers: a field may run past the end of the track into its start
        byte At(long position) =>
            image[start + TRACK_HEADER_SIZE + (int)(((position - TRACK_HEADER_SIZE) % body + body) % body)];

        List<(int offset, bool mfm)> idams = [];

        for(int i = 0; i < MAX_IDAMS; i++)
        {
            ushort entry = BitConverter.ToUInt16(image, start + i * 2);

            if(entry == 0) break;

            idams.Add((entry & IDAM_OFFSET_MASK, (entry & IDAM_DOUBLE_DENSITY) != 0));
        }

        bool anyMfm = idams.Any(static i => i.mfm);
        bool anyFm  = idams.Any(static i => !i.mfm);

        // The track's length tells the drive: its bytes, in double density bytes, are a revolution
        int  mfmBytes = !anyMfm && fmStride == 1 && idams.Count > 0 ? body * 2 : body;
        bool high     = mfmBytes > 7500;

        ushort mfmRate = (ushort)(high ? 500 : 250);
        ushort rpm     = (ushort)(mfmBytes is > 7500 and <= 11500 ? 360 : 300);

        _layout.AddTrack(new FloppyTrackInfo
        {
            Head  = head,
            Track = track,
            Encoding = idams.Count == 0
                           ? FloppyEncoding.Unknown
                           : anyMfm && anyFm
                               ? FloppyEncoding.Mixed
                               : anyMfm
                                   ? FloppyEncoding.Mfm
                                   : FloppyEncoding.Fm,
            Flags        = idams.Count == 0 ? FloppyTrackFlags.Unformatted : FloppyTrackFlags.Complete,
            DataRateKbps = idams.Count == 0 ? (ushort)0 : anyMfm ? mfmRate : (ushort)(mfmRate / 2),
            Rpm          = idams.Count == 0 ? (ushort)0 : rpm
        });

        for(int i = 0; i < idams.Count; i++)
        {
            (int offset, bool mfm) = idams[i];
            int stride = mfm ? 1 : fmStride;

            // The ID field: mark, cylinder, head, sector, size code and CRC
            byte[] id = new byte[7];

            for(int b = 0; b < id.Length; b++) id[b] = At(offset + b * stride);

            ushort idCrc = mfm
                               ? FloppyCrc.Update(FloppyCrc.Compute(MFM_SYNC, MFM_SYNC, MFM_SYNC), id[..5])
                               : FloppyCrc.Compute(id[..5]);

            bool idValid = idCrc == (id[5] << 8 | id[6]);

            // The data mark follows within the window the controller looks in, and before the next ID
            long limit = i + 1 < idams.Count ? idams[i + 1].offset : idams[0].offset + body;
            long first = offset              + 7 * stride;
            long last  = Math.Min(limit, first + (mfm ? MFM_DATA_MARK_WINDOW : FM_DATA_MARK_WINDOW) * stride);
            long dam   = -1;

            for(long p = first; p < last; p += stride)
            {
                byte value = At(p);

                if(value is < DELETED_DATA_MARK or > DATA_MARK) continue;

                if(mfm && At(p - 1) != MFM_SYNC) continue;

                dam = p;

                break;
            }

            FloppySectorFlags flags = idValid ? FloppySectorFlags.None : FloppySectorFlags.IdCrcError;

            Dictionary<SectorTagType, byte[]> tags = new()
            {
                [SectorTagType.FloppyAddressMark] = id
            };

            byte[]       data   = null;
            SectorStatus status = SectorStatus.NotDumped;

            if(dam < 0)
                flags |= FloppySectorFlags.NoDataField;
            else
            {
                // Western Digital controllers take the two low bits of the size code
                int    size  = 128 << (id[4] <= 3 ? id[4] : id[4] & 3);
                byte   mark  = At(dam);
                byte[] crc   = [At(dam + (size + 1) * stride), At(dam + (size + 2) * stride)];
                data = new byte[size];

                for(int b = 0; b < size; b++) data[b] = At(dam + (b + 1) * stride);

                ushort dataCrc = FloppyCrc.Update(mfm
                                                      ? FloppyCrc.Compute(MFM_SYNC, MFM_SYNC, MFM_SYNC, mark)
                                                      : FloppyCrc.Compute(mark),
                                                  data);

                bool dataValid = dataCrc == (crc[0] << 8 | crc[1]);

                if(!dataValid) flags |= FloppySectorFlags.DataCrcError;

                if(mark == DELETED_DATA_MARK) flags |= FloppySectorFlags.DeletedMark;

                if(dam + (size + 3) * stride > trackLength) flags |= FloppySectorFlags.DataWrapsIndex;

                status = dataValid ? SectorStatus.Dumped : SectorStatus.Errored;

                tags[SectorTagType.FloppyDataMark]     = mfm ? [MFM_SYNC, MFM_SYNC, MFM_SYNC, mark] : [mark];
                tags[SectorTagType.FloppyDataChecksum] = crc;
            }

            _layout.AddSector(head,
                              track,
                              0,
                              new FloppySectorInfo
                              {
                                  IdCylinder = id[1],
                                  IdHead     = id[2],
                                  IdSector   = id[3],
                                  IdSizeCode = id[4],
                                  Flags      = flags,
                                  Encoding   = mfm ? FloppyEncoding.Mfm : FloppyEncoding.Fm,
                                  Status     = status
                              },
                              data,
                              null,
                              tags);
        }
    }
}