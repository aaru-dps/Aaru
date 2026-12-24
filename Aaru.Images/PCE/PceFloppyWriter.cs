// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : PceFloppyWriter.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Keeps what is written to the PCE emulator's sector images (PSI and PFDC).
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
using System.Collections.Generic;
using System.Linq;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;

namespace Aaru.Images;

/// <summary>
///     What is given to write to a PCE sector image (PSI or PFDC), kept until it is closed: whole tracks with their
///     sectors in physical order, or sectors by address, laid out by the geometry when no track is given
/// </summary>
sealed class PceFloppyWriter
{
    /// <summary>Data of the sectors written by address</summary>
    readonly SortedDictionary<ulong, byte[]> _addressData = new();
    /// <summary>Status of the sectors written by address</summary>
    readonly Dictionary<ulong, SectorStatus> _addressStatus = new();
    /// <summary>Macintosh tags of the sectors written by address</summary>
    readonly Dictionary<ulong, byte[]> _addressTags = new();
    /// <summary>Tracks written whole or sector by sector</summary>
    readonly SortedDictionary<(uint head, ushort track, byte subTrack), WrittenTrack> _tracks = new();
    uint      _cylinders;
    uint      _heads;
    MediaType _mediaType;
    uint      _sectorSize;
    uint      _sectorsPerTrack;

    /// <summary>Tags the formats store</summary>
    readonly SectorTagType[] _supportedTags;

    /// <summary>Creates a writer</summary>
    /// <param name="supportedTags">Sector tags the format stores</param>
    public PceFloppyWriter(SectorTagType[] supportedTags) => _supportedTags = supportedTags;

    /// <summary>Why the last call failed</summary>
    public string ErrorMessage { get; private set; }

    /// <summary>Starts a new image</summary>
    /// <param name="mediaType">Media type</param>
    /// <param name="sectorSize">Bytes per sector of the sectors written by address</param>
    public void Create(MediaType mediaType, uint sectorSize)
    {
        _tracks.Clear();
        _addressData.Clear();
        _addressStatus.Clear();
        _addressTags.Clear();
        _mediaType       = mediaType;
        _sectorSize      = sectorSize;
        _cylinders       = 0;
        _heads           = 0;
        _sectorsPerTrack = 0;
        ErrorMessage     = null;
    }

    /// <summary>Sets the geometry the sectors written by address are laid out with</summary>
    public bool SetGeometry(uint cylinders, uint heads, uint sectorsPerTrack)
    {
        _cylinders       = cylinders;
        _heads           = heads;
        _sectorsPerTrack = sectorsPerTrack;

        return true;
    }

#region Tracks

    /// <summary>Sets a track's information, adding it with no sectors if needed</summary>
    public bool SetTrackInfo(FloppyTrackInfo info)
    {
        if(!CheckTrack(info.Head, info.Track, info.SubTrack)) return false;

        WrittenTrack track = GetTrack(info.Head, info.Track, info.SubTrack);
        track.Info = info;

        return true;
    }

    /// <summary>Removes a track</summary>
    public bool ClearTrack(uint head, ushort track, byte subTrack) => _tracks.Remove((head, track, subTrack));

    /// <summary>Writes a whole track, replacing what it had</summary>
    /// <param name="info">Track</param>
    /// <param name="sectors">Its sectors in physical order</param>
    /// <param name="data">Their data, located by each one's offset and length</param>
    /// <param name="longSectors">If the data is in the long form, the tag after the data</param>
    public bool WriteTrack(FloppyTrackInfo info, FloppySectorInfo[] sectors, byte[] data, bool longSectors)
    {
        if(!CheckTrack(info.Head, info.Track, info.SubTrack)) return false;

        List<WrittenSector> written = [];

        foreach(FloppySectorInfo sector in sectors ?? [])
        {
            if(sector.Length > 0 && (data is null || (ulong)sector.Offset + sector.Length > (ulong)data.Length))
            {
                ErrorMessage = Localization.Sector_data_is_outside_the_track_data;

                return false;
            }

            byte[] bytes = sector.Length > 0 ? data.AsSpan((int)sector.Offset, (int)sector.Length).ToArray() : null;

            written.Add(MakeSector(sector, bytes, longSectors));
        }

        WrittenTrack track = GetTrack(info.Head, info.Track, info.SubTrack);
        track.Info    = info;
        track.Sectors = written;

        return true;
    }

    /// <summary>Writes a sector by its position in the track: appends it, or replaces one's data and state</summary>
    public bool WriteSector(uint head, ushort track, byte subTrack, uint slot, FloppySectorInfo info, byte[] data,
                            bool longSector)
    {
        if(!CheckTrack(head, track, subTrack)) return false;

        WrittenTrack written = GetTrack(head, track, subTrack);

        if(slot > written.Sectors.Count)
        {
            ErrorMessage = Localization.Sector_slot_is_past_the_end_of_the_track;

            return false;
        }

        WrittenSector sector = MakeSector(info, data, longSector);

        if(slot == written.Sectors.Count)
        {
            written.Sectors.Add(sector);

            return true;
        }

        // A sector written again keeps its ID field
        WrittenSector old = written.Sectors[(int)slot];
        sector.Info.IdCylinder = old.Info.IdCylinder;
        sector.Info.IdHead     = old.Info.IdHead;
        sector.Info.IdSector   = old.Info.IdSector;
        sector.Info.IdSizeCode = old.Info.IdSizeCode;
        sector.Info.IdFormat   = old.Info.IdFormat;

        foreach(KeyValuePair<SectorTagType, byte[]> tag in old.Tags) sector.Tags.TryAdd(tag.Key, tag.Value);

        written.Sectors[(int)slot] = sector;

        return true;
    }

    /// <summary>Writes a tag of a sector by its position in the track</summary>
    public bool WriteSectorTag(uint head, ushort track, byte subTrack, uint slot, SectorTagType tag, byte[] data)
    {
        if(!_supportedTags.Contains(tag))
        {
            ErrorMessage = string.Format(Localization.Unsupported_tag_type_0, tag);

            return false;
        }

        if(!_tracks.TryGetValue((head, track, subTrack), out WrittenTrack written) || slot >= written.Sectors.Count)
        {
            ErrorMessage = Localization.Sector_slot_is_past_the_end_of_the_track;

            return false;
        }

        written.Sectors[(int)slot].Tags[tag] = data;

        return true;
    }

#endregion

#region Addresses

    /// <summary>Writes sectors by address</summary>
    public bool WriteSectors(byte[] data, ulong address, bool negative, uint length, SectorStatus[] status,
                             bool longSectors)
    {
        if(negative)
        {
            ErrorMessage = Localization.Unsupported_feature;

            return false;
        }

        if(data is null || length == 0 || data.Length % length != 0)
        {
            ErrorMessage = Localization.Incorrect_data_size;

            return false;
        }

        int size = data.Length / (int)length;

        for(uint i = 0; i < length; i++)
        {
            byte[] sector = data.AsSpan((int)(i * size), size).ToArray();

            // The long form of a Macintosh sector is its data and then its tag
            if(longSectors && size == _sectorSize + PceSector.MAC_TAG_SIZE)
            {
                _addressTags[address + i] = sector[(int)_sectorSize..];
                sector                    = sector[..(int)_sectorSize];
            }

            _addressData[address + i]   = sector;
            _addressStatus[address + i] = status?.Length > i ? status[i] : SectorStatus.Dumped;
        }

        return true;
    }

    /// <summary>Writes the tags of sectors by address</summary>
    public bool WriteSectorsTag(byte[] data, ulong address, bool negative, uint length, SectorTagType tag)
    {
        if(negative || tag != SectorTagType.AppleSonyTag || !_supportedTags.Contains(tag))
        {
            ErrorMessage = string.Format(Localization.Unsupported_tag_type_0, tag);

            return false;
        }

        if(data is null || length == 0 || data.Length != length * PceSector.MAC_TAG_SIZE)
        {
            ErrorMessage = Localization.Incorrect_data_size;

            return false;
        }

        for(uint i = 0; i < length; i++)
        {
            _addressTags[address + i] =
                data.AsSpan((int)(i * PceSector.MAC_TAG_SIZE), PceSector.MAC_TAG_SIZE).ToArray();
        }

        return true;
    }

#endregion

    /// <summary>Gets the sectors to write, in the order of the image: by cylinder, head and physical order</summary>
    /// <returns>The sectors, each with its alternates; <c>null</c> if one cannot be stored</returns>
    public List<PceSector> Collect()
    {
        // Nothing written is a blank disk, as PCE writes it: no sectors at all
        if(_tracks.Count == 0) return _addressData.Count == 0 ? [] : CollectAddresses();

        List<PceSector> sectors = [];

        foreach(KeyValuePair<(uint head, ushort track, byte subTrack), WrittenTrack> pair in
                _tracks.OrderBy(static t => t.Key.track).ThenBy(static t => t.Key.head))
        {
            FloppyTrackInfo track   = pair.Value.Info;
            PceSector       primary = null;

            foreach(WrittenSector written in pair.Value.Sectors)
            {
                FloppySectorInfo info = written.Info;

                FloppyEncoding encoding = info.Encoding == FloppyEncoding.Unknown ? track.Encoding : info.Encoding;
                ushort?        pce      = PceSector.FromFloppy(encoding, track.DataRateKbps);

                if(pce is null)
                {
                    ErrorMessage = string.Format(Localization.PCE_cannot_store_0_sectors, encoding);

                    return null;
                }

                bool gcr = pce == PceSector.ENCODING_GCR;

                PceSector sector = new()
                {
                    PhysicalCylinder = pair.Key.track,
                    PhysicalHead     = (ushort)pair.Key.head,
                    IdCylinder       = info.IdCylinder,
                    IdHead           = info.IdHead,
                    IdSector         = info.IdSector,
                    SizeCode         = gcr || (info.Flags & FloppySectorFlags.NoSizeCode) != 0 ? null : info.IdSizeCode,
                    GcrFormat        = gcr ? info.IdFormat : (byte)0,
                    Encoding         = pce.Value,
                    IdCrcError       = (info.Flags & FloppySectorFlags.IdCrcError) != 0,
                    Deleted          = (info.Flags & FloppySectorFlags.DeletedMark) != 0,
                    NoDataMark       = (info.Flags & FloppySectorFlags.NoDataField) != 0,
                    DataCrcError = (info.Flags & FloppySectorFlags.DataCrcError) != 0 ||
                                   info.Status == SectorStatus.Errored,
                    Data = written.Data
                };

                // Positions are in data bits, half the cells of FM and MFM
                if(info.BitOffset != 0) sector.Position = gcr ? info.BitOffset : info.BitOffset / 2;

                if(sector.NoDataMark)
                    sector.Data = [];
                else if(sector.Data is null)
                {
                    // A sector that was not read has no data to give: zeros, marked as read wrong
                    sector.Data         = new byte[gcr ? 512 : 128 << Math.Min((int)info.IdSizeCode, 7)];
                    sector.DataCrcError = true;
                }

                if(written.Tags.TryGetValue(SectorTagType.FloppyWeakMask, out byte[] weak) &&
                   weak?.Length > 0                                                       &&
                   _supportedTags.Contains(SectorTagType.FloppyWeakMask))
                {
                    sector.Weak = new byte[sector.Data.Length];
                    Array.Copy(weak, sector.Weak, Math.Min(weak.Length, sector.Weak.Length));
                }

                if(written.Tags.TryGetValue(SectorTagType.AppleSonyTag, out byte[] tags) && tags?.Length > 0)
                    sector.Tags = tags;

                // Another reading of the sector before: same ID field and position
                if(info.TwinIndex > 0                                     &&
                   primary is not null                                    &&
                   primary.IdCylinder        == sector.IdCylinder        &&
                   primary.IdHead            == sector.IdHead            &&
                   primary.IdSector          == sector.IdSector          &&
                   primary.EffectiveSizeCode == sector.EffectiveSizeCode &&
                   primary.Position          == sector.Position)
                {
                    primary.Alternates.Add(sector);

                    continue;
                }

                sectors.Add(sector);
                primary = sector;
            }
        }

        return sectors;
    }

    /// <summary>Lays out the sectors written by address with the geometry, numbered from 1 in each track</summary>
    List<PceSector> CollectAddresses()
    {
        (ushort cylinders, byte heads, ushort sectorsPerTrack, uint bytesPerSector, MediaEncoding encoding,
            bool variable, MediaType _) geometry = Geometry.GetGeometry(_mediaType);

        bool sony = _mediaType is MediaType.AppleSonySS or MediaType.AppleSonyDS;

        uint heads           = _heads           != 0 ? _heads : geometry.heads;
        uint sectorsPerTrack = _sectorsPerTrack != 0 ? _sectorsPerTrack : geometry.sectorsPerTrack;

        if(sony) heads = _mediaType == MediaType.AppleSonySS ? 1u : 2u;

        if(heads == 0 || sectorsPerTrack == 0 && !sony)
        {
            ErrorMessage = Localization.PCE_needs_the_geometry_to_lay_out_the_sectors;

            return null;
        }

        uint   size     = _sectorSize != 0 ? _sectorSize : 512;
        ushort pce      = AddressEncoding(geometry.encoding, sectorsPerTrack * size, geometry.cylinders);
        byte   sizeCode = 0;

        while(128u << sizeCode < size && sizeCode < 7) sizeCode++;

        List<PceSector> sectors = [];

        foreach(KeyValuePair<ulong, byte[]> pair in _addressData)
        {
            ushort cylinder, head, id;

            if(sony)
            {
                // Five zones of 16 cylinders, 12 sectors per track in the first, one fewer in each next
                ulong left = pair.Key;
                int   zone = 0;

                while(zone < 5 && left >= 16u * heads * (12u - (uint)zone))
                {
                    left -= 16u * heads * (12u - (uint)zone);
                    zone++;
                }

                if(zone == 5) continue;

                uint zoneTrack = (uint)(left / (12u - (uint)zone));
                cylinder = (ushort)(zone * 16 + zoneTrack / heads);
                head     = (ushort)(zoneTrack % heads);
                id       = (ushort)(left % (12u - (uint)zone));
            }
            else
            {
                cylinder = (ushort)(pair.Key / (heads * sectorsPerTrack));
                head     = (ushort)(pair.Key / sectorsPerTrack % heads);
                id       = (ushort)(pair.Key % sectorsPerTrack + 1);
            }

            SectorStatus status = _addressStatus.GetValueOrDefault(pair.Key, SectorStatus.Dumped);

            PceSector sector = new()
            {
                PhysicalCylinder = cylinder,
                PhysicalHead     = head,
                IdCylinder       = cylinder,
                IdHead           = head,
                IdSector         = id,
                SizeCode         = sony ? null : sizeCode,
                GcrFormat        = sony ? (byte)(heads == 1 ? 0x02 : 0x22) : (byte)0,
                Encoding         = sony ? PceSector.ENCODING_GCR : pce,
                Data             = pair.Value,
                DataCrcError     = status == SectorStatus.Errored
            };

            if(_addressTags.TryGetValue(pair.Key, out byte[] tags)) sector.Tags = tags;

            sectors.Add(sector);
        }

        return sectors;
    }

    /// <summary>The PCE encoding of a disk's sectors written by address, from its encoding and size</summary>
    static ushort AddressEncoding(MediaEncoding encoding, uint trackBytes, ushort cylinders) => encoding switch
    {
        // Eight-inch disks, 77 cylinders, turn at 360 rpm: 250 kbit/s in FM
        MediaEncoding.FM => cylinders == 77 || trackBytes > 3500
                                ? PceSector.ENCODING_FM_HD
                                : PceSector.ENCODING_FM_SD,
        MediaEncoding.AppleGCR => PceSector.ENCODING_GCR,
        _ => trackBytes switch
             {
                 > 12000 => PceSector.ENCODING_MFM_ED,
                 > 6700  => PceSector.ENCODING_MFM_HD,
                 _       => PceSector.ENCODING_MFM_DD
             }
    };

    /// <summary>Checks a track can be stored</summary>
    bool CheckTrack(uint head, ushort track, byte subTrack)
    {
        if(subTrack == 0 && head <= ushort.MaxValue) return true;

        ErrorMessage = string.Format(Localization.PCE_cannot_store_track_0_head_1_sub_track_2, track, head, subTrack);

        return false;
    }

    WrittenTrack GetTrack(uint head, ushort track, byte subTrack)
    {
        if(_tracks.TryGetValue((head, track, subTrack), out WrittenTrack written)) return written;

        written = new WrittenTrack
        {
            Info = new FloppyTrackInfo
            {
                Head     = head,
                Track    = track,
                SubTrack = subTrack
            }
        };

        _tracks[(head, track, subTrack)] = written;

        return written;
    }

    /// <summary>A sector given to write, its data apart from its tag if it is in the long form</summary>
    static WrittenSector MakeSector(FloppySectorInfo info, byte[] data, bool longSector)
    {
        WrittenSector sector = new()
        {
            Info = info,
            Data = data
        };

        // The long form of a Macintosh sector is its data and then its tag
        if(longSector && data?.Length == 512 + PceSector.MAC_TAG_SIZE)
        {
            sector.Data                             = data[..512];
            sector.Tags[SectorTagType.AppleSonyTag] = data[512..];
        }

        return sector;
    }

    /// <summary>A track given to write</summary>
    sealed class WrittenTrack
    {
        public FloppyTrackInfo     Info;
        public List<WrittenSector> Sectors = [];
    }

    /// <summary>A sector given to write</summary>
    sealed class WrittenSector
    {
        public readonly Dictionary<SectorTagType, byte[]> Tags = new();
        public          byte[]                            Data;
        public          FloppySectorInfo                  Info;
    }
}