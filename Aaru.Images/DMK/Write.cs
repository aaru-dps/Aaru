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
//     Writes David Keil's TRS-80 DMK disk images.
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
using Aaru.CommonTypes.AaruMetadata;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;
using Aaru.Flux;
using Aaru.Logging;
using File = System.IO.File;

namespace Aaru.Images;

public sealed partial class Dmk
{
    /// <summary>Path the image is written to</summary>
    string _writingPath;

    /// <summary>Tracks to write, by head and track</summary>
    SortedDictionary<(uint head, ushort track), TrackToWrite> _tracksToWrite;

    /// <summary>A track to write: its encoding and rate, and its sectors in physical order</summary>
    sealed class TrackToWrite
    {
        public FloppyTrackInfo                                                       Info;
        public List<(FloppySectorInfo info, byte[] data, Dictionary<SectorTagType, byte[]> tags)> Sectors = [];
    }

#region IWritableImage Members

    /// <inheritdoc />
    public IEnumerable<MediaTagType> SupportedMediaTags => [];

    /// <inheritdoc />
    public IEnumerable<SectorTagType> SupportedSectorTags =>
        [SectorTagType.FloppyAddressMark, SectorTagType.FloppyDataMark, SectorTagType.FloppyDataChecksum];

    /// <inheritdoc />
    public IEnumerable<MediaType> SupportedMediaTypes =>
    [
        MediaType.TRS80_525_SS_SD_35, MediaType.TRS80_525_SS_SD_40, MediaType.TRS80_525_SS_DD,
        MediaType.DOS_525_SS_DD_8, MediaType.DOS_525_SS_DD_9, MediaType.DOS_525_DS_DD_8, MediaType.DOS_525_DS_DD_9,
        MediaType.DOS_525_HD, MediaType.DOS_35_SS_DD_9, MediaType.DOS_35_DS_DD_9, MediaType.DOS_35_HD,
        MediaType.IBM23FD, MediaType.IBM33FD_128, MediaType.IBM33FD_256, MediaType.IBM33FD_512, MediaType.IBM43FD_128,
        MediaType.IBM43FD_256, MediaType.IBM53FD_256, MediaType.IBM53FD_512, MediaType.IBM53FD_1024, MediaType.RX01,
        MediaType.NEC_8_SD, MediaType.NEC_8_DD, MediaType.ECMA_54, MediaType.ECMA_59, MediaType.ECMA_69_8,
        MediaType.ECMA_70, MediaType.ECMA_78, MediaType.ATARI_525_SD, MediaType.ATARI_525_DD, MediaType.ATARI_525_ED,
        MediaType.ACORN_525_SS_SD_40, MediaType.ACORN_525_SS_SD_80, MediaType.ACORN_525_SS_DD_40,
        MediaType.ACORN_525_SS_DD_80, MediaType.ACORN_525_DS_DD, MediaType.Unknown
    ];

    /// <inheritdoc />
    public IEnumerable<(string name, Type type, string description, object @default)> SupportedOptions => [];

    /// <inheritdoc />
    public IEnumerable<string> KnownExtensions => [".dmk"];

    /// <inheritdoc />
    public bool IsWriting { get; private set; }

    /// <inheritdoc />
    public string ErrorMessage { get; private set; }

    /// <inheritdoc />
    public bool Create(string path,            MediaType mediaType, Dictionary<string, string> options, ulong sectors,
                       uint   negativeSectors, uint      overflowSectors, uint sectorSize)
    {
        try
        {
            using(new FileStream(path, FileMode.Create, FileAccess.ReadWrite, FileShare.None)) {}
        }
        catch(IOException ex)
        {
            ErrorMessage = string.Format(Localization.Could_not_create_new_image_file_exception_0, ex.Message);
            AaruLogging.Exception(ex, Localization.Could_not_create_new_image_file_exception_0, ex.Message);

            return false;
        }

        _writingPath   = path;
        _tracksToWrite = [];
        IsWriting      = true;
        ErrorMessage   = null;

        return true;
    }

    /// <inheritdoc />
    public bool SetGeometry(uint cylinders, uint heads, uint sectorsPerTrack) => true;

    /// <inheritdoc />
    public bool WriteMediaTag(byte[] data, MediaTagType tag)
    {
        ErrorMessage = Localization.Writing_media_tags_is_not_supported;

        return false;
    }

    /// <summary>DMK images are written by track from a floppy layout: sectors by address cannot be placed</summary>
    bool NeedsLayout()
    {
        ErrorMessage = Localization.Dmk_is_written_from_a_floppy_layout_only;

        return false;
    }

    /// <inheritdoc />
    public bool WriteSector(byte[] data, ulong sectorAddress, bool negative, SectorStatus sectorStatus) =>
        NeedsLayout();

    /// <inheritdoc />
    public bool WriteSectorLong(byte[] data, ulong sectorAddress, bool negative, SectorStatus sectorStatus) =>
        NeedsLayout();

    /// <inheritdoc />
    public bool WriteSectors(byte[] data, ulong sectorAddress, bool negative, uint length,
                             SectorStatus[] sectorStatus) => NeedsLayout();

    /// <inheritdoc />
    public bool WriteSectorsLong(byte[] data, ulong sectorAddress, bool negative, uint length,
                                 SectorStatus[] sectorStatus) => NeedsLayout();

    /// <inheritdoc />
    public bool WriteSectorsTag(byte[] data, ulong sectorAddress, bool negative, uint length, SectorTagType tag) =>
        NeedsLayout();

    /// <inheritdoc />
    public bool WriteSectorTag(byte[] data, ulong sectorAddress, bool negative, SectorTagType tag) => NeedsLayout();

    /// <inheritdoc />
    public bool SetMetadata(Metadata metadata) => true;

    /// <inheritdoc />
    public bool SetDumpHardware(List<DumpHardware> dumpHardware) => true;

    /// <inheritdoc />
    public bool SetImageInfo(ImageInfo imageInfo) => true;

#endregion

#region IWritableFloppyImage Members

    /// <inheritdoc />
    /// <remarks>DMK keeps no mappings: they are inferred again from the IDs when the image is read</remarks>
    public bool SetFloppyMappings(FloppyMapping[] mappings) => true;

    /// <inheritdoc />
    public bool SetFloppySkewTable(byte table, ushort[] entries) => true;

    /// <inheritdoc />
    public bool SetFloppyPieceTable(byte table, FloppyPiece[] pieces) => true;

    /// <summary>The track to write at a position, if it can be stored</summary>
    TrackToWrite Track(uint head, ushort track, byte subTrack, bool create)
    {
        if(!IsWriting)
        {
            ErrorMessage = Localization.Tried_to_write_on_a_non_writable_image;

            return null;
        }

        if(head > 1 || track > 255 || subTrack != 0)
        {
            ErrorMessage = string.Format(Localization.Dmk_cannot_store_track_0_head_1_sub_track_2, track, head,
                                         subTrack);

            return null;
        }

        if(_tracksToWrite.TryGetValue((head, track), out TrackToWrite entry) || !create) return entry;

        entry = new TrackToWrite
        {
            Info = new FloppyTrackInfo
            {
                Head  = head,
                Track = track
            }
        };

        _tracksToWrite[(head, track)] = entry;

        return entry;
    }

    /// <inheritdoc />
    public bool WriteFloppyTrack(FloppyTrackInfo info, FloppySectorInfo[] sectors, byte[] data)
    {
        TrackToWrite entry = Track(info.Head, info.Track, info.SubTrack, true);

        if(entry is null) return false;

        entry.Info = info;
        entry.Sectors.Clear();

        foreach(FloppySectorInfo sector in sectors)
        {
            byte[] sectorData = sector.Length == 0 || sector.Status == SectorStatus.NotDumped && data is null
                                    ? null
                                    : data.AsSpan((int)sector.Offset, (int)sector.Length).ToArray();

            entry.Sectors.Add((sector, sectorData, []));
        }

        return true;
    }

    /// <inheritdoc />
    /// <remarks>DMK has no long sectors: their data is written as it is</remarks>
    public bool WriteFloppyTrackLong(FloppyTrackInfo info, FloppySectorInfo[] sectors, byte[] data) =>
        WriteFloppyTrack(info, sectors, data);

    /// <inheritdoc />
    public bool WriteFloppySector(uint head, ushort track, byte subTrack, uint slot, FloppySectorInfo info,
                                  byte[] data)
    {
        TrackToWrite entry = Track(head, track, subTrack, true);

        if(entry is null) return false;

        while(entry.Sectors.Count <= slot) entry.Sectors.Add((default(FloppySectorInfo), null, []));

        entry.Sectors[(int)slot] = (info, data, entry.Sectors[(int)slot].tags);

        return true;
    }

    /// <inheritdoc />
    public bool WriteFloppySectorLong(uint head, ushort track, byte subTrack, uint slot, FloppySectorInfo info,
                                      byte[] data) => WriteFloppySector(head, track, subTrack, slot, info, data);

    /// <inheritdoc />
    public bool WriteFloppySectorTag(uint head, ushort track, byte subTrack, uint slot, SectorTagType tag, byte[] data)
    {
        TrackToWrite entry = Track(head, track, subTrack, false);

        if(entry is null || slot >= entry.Sectors.Count)
        {
            ErrorMessage ??= Localization.Dmk_sector_tag_before_its_sector;

            return false;
        }

        if(!SupportedSectorTags.Contains(tag))
        {
            ErrorMessage = string.Format(Localization.Unsupported_tag_type_0, tag);

            return false;
        }

        entry.Sectors[(int)slot].tags[tag] = data;

        return true;
    }

    /// <inheritdoc />
    public bool SetFloppyTrackInfo(FloppyTrackInfo info)
    {
        TrackToWrite entry = Track(info.Head, info.Track, info.SubTrack, true);

        if(entry is null) return false;

        entry.Info = info;

        return true;
    }

    /// <inheritdoc />
    public bool ClearFloppyTrack(uint head, ushort track, byte subTrack)
    {
        if(Track(head, track, subTrack, false) is null) return ErrorMessage is null;

        _tracksToWrite.Remove((head, track));

        return true;
    }

#endregion

    /// <inheritdoc />
    public bool Close()
    {
        if(!IsWriting)
        {
            ErrorMessage = Localization.Image_is_not_opened_for_writing;

            return false;
        }

        int tracks = _tracksToWrite.Count == 0 ? 0 : _tracksToWrite.Keys.Max(static k => k.track) + 1;
        int heads  = _tracksToWrite.Keys.Any(static k => k.head == 1) ? 2 : 1;

        Dictionary<(uint head, ushort track), (List<byte> bytes, List<ushort> idams)> built = [];

        // Every track with the gaps its rate leaves room for, then all as long as the longest
        int length = TRACK_HEADER_SIZE;

        foreach(KeyValuePair<(uint head, ushort track), TrackToWrite> entry in _tracksToWrite)
        {
            if(!BuildTrack(entry.Value, out List<byte> bytes, out List<ushort> idams)) return false;

            built[entry.Key] = (bytes, idams);

            length = Math.Max(length,
                              TRACK_HEADER_SIZE + Math.Max(bytes.Count, NominalBytes(entry.Value.Info)));
        }

        if(length > MAX_TRACK_LENGTH)
        {
            ErrorMessage = Localization.Dmk_track_too_long;

            return false;
        }

        if(tracks == 0) tracks = 1;

        byte[] image = new byte[HEADER_SIZE + tracks * heads * length];
        image[1] = (byte)tracks;
        BitConverter.GetBytes((ushort)length).CopyTo(image, 2);
        image[4] = heads == 1 ? OPTION_SINGLE_SIDED : (byte)0;

        for(int t = 0; t < tracks; t++)
        {
            for(int h = 0; h < heads; h++)
            {
                int start = HEADER_SIZE + (t * heads + h) * length;

                // Unformatted: no pointers, the bytes of an erased track
                if(!built.TryGetValue(((uint)h, (ushort)t), out (List<byte> bytes, List<ushort> idams) track))
                {
                    image.AsSpan(start + TRACK_HEADER_SIZE, length - TRACK_HEADER_SIZE).Fill(0x4E);

                    continue;
                }

                for(int i = 0; i < track.idams.Count; i++)
                    BitConverter.GetBytes(track.idams[i]).CopyTo(image, start + i * 2);

                track.bytes.ToArray().CopyTo(image, start + TRACK_HEADER_SIZE);

                byte fill = track.idams.Count > 0 && (track.idams[^1] & IDAM_DOUBLE_DENSITY) == 0
                                ? (byte)0xFF
                                : (byte)0x4E;

                image.AsSpan(start + TRACK_HEADER_SIZE + track.bytes.Count,
                             length - TRACK_HEADER_SIZE - track.bytes.Count)
                     .Fill(fill);
            }
        }

        try
        {
            File.WriteAllBytes(_writingPath, image);
        }
        catch(IOException ex)
        {
            ErrorMessage = string.Format(Localization.Could_not_create_new_image_file_exception_0, ex.Message);
            AaruLogging.Exception(ex, Localization.Could_not_create_new_image_file_exception_0, ex.Message);

            return false;
        }

        IsWriting    = false;
        ErrorMessage = "";

        return true;
    }

    /// <summary>Bytes of a revolution of a track, in double density bytes, by its rate and speed</summary>
    static int NominalBytes(FloppyTrackInfo info)
    {
        int rate = info.DataRateKbps > 0 ? info.DataRateKbps : 250;
        int rpm  = info.Rpm          > 0 ? info.Rpm : rate >= 500 ? 360 : 300;

        // Single density tracks are stored at double density's timing, each byte twice
        if(info.Encoding == FloppyEncoding.Fm) rate *= 2;

        return (int)Math.Ceiling(rate * 1000.0 / 8 * 60 / rpm);
    }

    /// <summary>
    ///     The bytes of a track as a Western Digital controller formats it: IBM System 34 layout for double density
    ///     sectors, 3740 for single density ones, each single density byte stored twice
    /// </summary>
    bool BuildTrack(TrackToWrite track, out List<byte> bytes, out List<ushort> idams)
    {
        bytes = [];
        idams = [];

        List<byte>   output  = bytes;
        List<ushort> pointer = idams;

        if(track.Sectors.Count > MAX_IDAMS)
        {
            ErrorMessage = string.Format(Localization.Dmk_track_0_head_1_has_more_than_64_sectors, track.Info.Track,
                                         track.Info.Head);

            return false;
        }

        bool Mfm(FloppySectorInfo sector) => (sector.Encoding == FloppyEncoding.Unknown ? track.Info.Encoding
                                                                                          : sector.Encoding) !=
                                             FloppyEncoding.Fm;

        foreach(FloppySectorInfo sector in track.Sectors.Select(static s => s.info))
        {
            FloppyEncoding encoding = sector.Encoding == FloppyEncoding.Unknown ? track.Info.Encoding : sector.Encoding;

            if(encoding is FloppyEncoding.Fm or FloppyEncoding.Mfm or FloppyEncoding.Mixed or FloppyEncoding.Unknown)
                continue;

            ErrorMessage = string.Format(Localization.Dmk_cannot_store_0_sectors, encoding);

            return false;
        }

        if(track.Sectors.Count == 0) return true;

        // Gap 3 as long as the nominal track leaves room for, between 8 and the standard 54 or 27
        int fixedBytes = 0;

        foreach((FloppySectorInfo info, byte[] data, _) in track.Sectors)
            fixedBytes += Mfm(info) ? 62 + (data?.Length ?? 0) : 2 * (33 + (data?.Length ?? 0));

        bool firstMfm = Mfm(track.Sectors[0].info);
        int  preamble = firstMfm ? 146 : 2 * 73;
        int  room     = NominalBytes(track.Info) - preamble - fixedBytes;
        int  gap3     = Math.Clamp(room / Math.Max(1, track.Sectors.Count), 8, 54);

        void Put(bool mfm, byte value, int count = 1)
        {
            for(int i = 0; i < count * (mfm ? 1 : 2); i++) output.Add(value);
        }

        // Index address mark
        if(firstMfm)
        {
            Put(true, 0x4E, 80);
            Put(true, 0x00, 12);
            Put(true, 0xC2, 3);
            Put(true, 0xFC);
            Put(true, 0x4E, 50);
        }
        else
        {
            Put(false, 0xFF, 40);
            Put(false, 0x00, 6);
            Put(false, 0xFC);
            Put(false, 0xFF, 26);
        }

        foreach((FloppySectorInfo info, byte[] data, Dictionary<SectorTagType, byte[]> tags) in track.Sectors)
        {
            bool mfm = Mfm(info);

            Put(mfm, 0x00, mfm ? 12 : 6);

            if(mfm) Put(true, MFM_SYNC, 3);

            pointer.Add((ushort)(TRACK_HEADER_SIZE + output.Count | (mfm ? IDAM_DOUBLE_DENSITY : 0)));

            byte[] id = [ID_ADDRESS_MARK, (byte)info.IdCylinder, info.IdHead, (byte)info.IdSector, info.IdSizeCode];

            ushort idCrc = mfm
                               ? FloppyCrc.Update(FloppyCrc.Compute(MFM_SYNC, MFM_SYNC, MFM_SYNC), id)
                               : FloppyCrc.Compute(id);

            byte[] idCheck = [(byte)(idCrc >> 8), (byte)idCrc];

            // A bad CRC is kept as it was read, or made wrong if it was not given
            if((info.Flags & FloppySectorFlags.IdCrcError) != 0)
            {
                idCheck = tags.TryGetValue(SectorTagType.FloppyAddressMark, out byte[] recorded) &&
                          recorded is { Length: 7 }
                              ? recorded[5..]
                              : [(byte)~idCheck[0], (byte)~idCheck[1]];
            }

            foreach(byte b in id) Put(mfm, b);

            foreach(byte b in idCheck) Put(mfm, b);

            Put(mfm, mfm ? (byte)0x4E : (byte)0xFF, mfm ? 22 : 11);

            if(data is not null && (info.Flags & FloppySectorFlags.NoDataField) == 0)
            {
                Put(mfm, 0x00, mfm ? 12 : 6);

                if(mfm) Put(true, MFM_SYNC, 3);

                byte mark = (info.Flags & FloppySectorFlags.DeletedMark) != 0 ? DELETED_DATA_MARK : DATA_MARK;

                if(tags.TryGetValue(SectorTagType.FloppyDataMark, out byte[] markTag) &&
                   markTag is { Length: > 0 }                                         &&
                   markTag[^1] is >= DELETED_DATA_MARK and <= DATA_MARK)
                    mark = markTag[^1];

                ushort crc = FloppyCrc.Update(mfm
                                                  ? FloppyCrc.Compute(MFM_SYNC, MFM_SYNC, MFM_SYNC, mark)
                                                  : FloppyCrc.Compute(mark),
                                              data);

                byte[] check = [(byte)(crc >> 8), (byte)crc];

                if((info.Flags & FloppySectorFlags.DataCrcError) != 0 || info.Status == SectorStatus.Errored)
                {
                    check = tags.TryGetValue(SectorTagType.FloppyDataChecksum, out byte[] recorded) &&
                            recorded is { Length: 2 } && !recorded.SequenceEqual(check)
                                ? recorded
                                : [(byte)~check[0], (byte)~check[1]];
                }

                Put(mfm, mark);

                foreach(byte b in data) Put(mfm, b);

                foreach(byte b in check) Put(mfm, b);
            }

            Put(mfm, mfm ? (byte)0x4E : (byte)0xFF, mfm ? gap3 : Math.Min(gap3, 27));
        }

        return true;
    }
}