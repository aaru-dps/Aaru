// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FloppyLayout.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disc image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Physical layout of floppy tracks for image plugins: address mappings,
//     address assignment and reads by address, by track and by sector.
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
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;

namespace Aaru.CommonTypes;

/// <summary>
///     The physical layout of a floppy, built by an image plugin while it parses an image, and read through the
///     members of <see cref="Interfaces.IFloppyImage" />, <see cref="Interfaces.IMediaImage" /> and
///     <see cref="Interfaces.ITwinSectorsImage" />, whose signatures it has so plugins forward to it.
/// </summary>
/// <remarks>
///     <para>
///         Addresses are given exactly as libaaruformat gives them, so an image converted to AaruFormat keeps them. In
///         physical order, a sector with no data field has none; one with no ID field gets the next loose overflow
///         address; one whose ID a mapping covers (subtrack 0, ID cylinder and head the physical ones) gets the
///         mapping's address, or the next twin of it when an earlier sector of the track has it; any other gets the
///         next loose overflow address. Loose addresses come after the ones the overflow mappings give, track by track
///         sorted by head, track and subtrack.
///     </para>
///     <para>
///         When the plugin sets no mappings, <see cref="Complete" /> infers them with <see cref="InferMappings" />.
///     </para>
/// </remarks>
public sealed class FloppyLayout
{
    readonly Dictionary<ulong, List<SectorEntry>>                 _byAddress = [];
    readonly Dictionary<byte, ushort[]>                           _skewTables = [];
    readonly Dictionary<(uint head, ushort track, byte subTrack), TrackEntry> _tracks    = [];
    bool                                                          _completed;
    List<FloppyMapping>                                           _mappings = [];
    bool                                                          _mappingsSet;
    TrackEntry[]                                                  _sorted   = [];

    /// <summary>Address mappings, set or inferred</summary>
    public IReadOnlyList<FloppyMapping> FloppyMappings => _mappings;

    /// <summary>Sector skew tables, by number (from 1), that mappings name to give each sector ID its position</summary>
    public IReadOnlyDictionary<byte, ushort[]> FloppySkewTables => _skewTables;

    /// <summary>Entry of a sector skew table for a sector ID the format does not have</summary>
    public const ushort SKEW_NO_SECTOR = 0xFFFF;

    /// <summary>Tracks sorted by head, track and subtrack</summary>
    public IReadOnlyList<FloppyTrackInfo> FloppyTracks => _sorted.Select(static t => t.Info).ToArray();

    /// <summary>Number of user sectors: where the user mappings end</summary>
    public ulong UserSectors { get; private set; }

    /// <summary>Number of overflow sectors: the ones the overflow mappings give, then the loose ones</summary>
    public ulong OverflowSectors { get; private set; }

    /// <summary>Sector size of the user mapping that covers the most sectors, 0 if there is none</summary>
    public uint SectorSize { get; private set; }

    /// <summary>Cylinders, heads and sectors per track of the user mapping that covers the most sectors</summary>
    public (ushort cylinders, byte heads, ushort sectorsPerTrack) Geometry { get; private set; }

    /// <summary>True if any address has more than one instance</summary>
    public bool HasTwins { get; private set; }

    /// <summary>
    ///     The media type known by the layout's geometry, sector size and encoding, once completed: the encoding most
    ///     tracks holding sectors are in, and the sectors per track on average when the user mappings differ in them,
    ///     as zoned disks do. Of the media types with that geometry, only those of the drive's size are kept when it is
    ///     known. Those of machines that count their sectors from the number the disk's do come first. Of those, when
    ///     the filesystem on the disk says which machines it is of, only those of these machines or of no one machine:
    ///     several machines use one geometry, and none of the others may be named.
    /// </summary>
    /// <param name="driveType">Size of the drive the disk was read in, if known</param>
    /// <param name="platforms">
    ///     Machines the filesystem on the disk is of, the likeliest first; <c>null</c> or empty if none is known
    /// </param>
    /// <returns>The media type, <see cref="MediaType.Unknown" /> if none of that size has that geometry</returns>
    public MediaType GuessMediaType(FloppyDriveType driveType = FloppyDriveType.Unknown,
                                    IReadOnlyCollection<FloppyPlatform> platforms = null)
    {
        if(!_completed || Geometry.sectorsPerTrack == 0 || Geometry.cylinders == 0 || Geometry.heads == 0)
            return MediaType.Unknown;

        FloppyEncoding encoding = _sorted.Where(static t => t.Info.SectorCount > 0)
                                         .GroupBy(static t => t.Info.Encoding)
                                         .OrderByDescending(static g => g.Count())
                                         .Select(static g => g.Key)
                                         .FirstOrDefault();

        MediaEncoding mediaEncoding = encoding switch
                                      {
                                          FloppyEncoding.Fm or FloppyEncoding.EmuFm             => MediaEncoding.FM,
                                          FloppyEncoding.Mfm or FloppyEncoding.AmigaMfm         => MediaEncoding.MFM,
                                          FloppyEncoding.M2fmIntel or FloppyEncoding.M2fmDec    => MediaEncoding.M2FM,
                                          FloppyEncoding.AppleGcr53 or FloppyEncoding.AppleGcr62 or
                                              FloppyEncoding.SonyGcr => MediaEncoding.AppleGCR,
                                          FloppyEncoding.CommodoreGcr => MediaEncoding.CommodoreGCR,
                                          _                           => MediaEncoding.Unknown
                                      };

        if(mediaEncoding == MediaEncoding.Unknown) return MediaType.Unknown;

        bool variable = _mappings.Where(static m => m.Region == FloppyMappingRegion.User)
                                 .Select(static m => m.SectorsPerTrack)
                                 .Distinct()
                                 .Count() > 1;

        ushort sectorsPerTrack = variable
                                     ? (ushort)(UserSectors / ((ulong)Geometry.cylinders * Geometry.heads))
                                     : Geometry.sectorsPerTrack;

        // The number the sectors count from, of the mapping that covers the most: it tells machines of one geometry
        ushort firstSectorId = _mappings.Where(static m => m.Region == FloppyMappingRegion.User)
                                        .OrderByDescending(static m => MappingSectors(m))
                                        .Select(static m => m.FirstSectorId)
                                        .FirstOrDefault();

        MediaType[] types = CommonTypes.Geometry.GetMediaTypes((Geometry.cylinders, Geometry.heads, sectorsPerTrack,
                                                                SectorSize, mediaEncoding, variable), firstSectorId)
                                       .Where(type => driveType.Fits(type))
                                       .ToArray();

        if(platforms is not { Count: > 0 }) return types.FirstOrDefault();

        // The filesystem's machines first, in the order given, then a standard's type of no one machine
        List<FloppyPlatform> order = platforms.ToList();

        return types.Where(type => type.Platform() is { } platform &&
                                   (platform == FloppyPlatform.Generic || order.Contains(platform)))
                    .OrderBy(type => type.Platform() == FloppyPlatform.Generic
                                         ? order.Count
                                         : order.IndexOf(type.Platform()!.Value))
                    .FirstOrDefault();
    }

#region Building

    /// <summary>Adds a track, or updates its information if it was added already.</summary>
    /// <param name="info">The track</param>
    public void AddTrack(FloppyTrackInfo info)
    {
        CheckNotCompleted();

        (uint head, ushort track, byte subTrack) key = (info.Head, info.Track, info.SubTrack);

        if(_tracks.TryGetValue(key, out TrackEntry entry))
        {
            entry.Info   = info;
            _tracks[key] = entry;

            return;
        }

        _tracks[key] = new TrackEntry
        {
            Info    = info,
            Sectors = []
        };
    }

    /// <summary>Appends a sector to a track, in physical order, adding the track if needed.</summary>
    /// <param name="head">Physical head</param>
    /// <param name="track">Physical track</param>
    /// <param name="subTrack">Quarter or half step, 0 normally</param>
    /// <param name="info">ID field, flags, encoding, bit offsets and status of the sector</param>
    /// <param name="data">Its data; <c>null</c> if it has no data field or was not imaged</param>
    /// <param name="longData">Its data in the long form of the media (data and tag), if it has one</param>
    /// <param name="tags">Its sector tags, if any</param>
    /// <returns>Position of the sector in the track</returns>
    public uint AddSector(uint   head, ushort track, byte subTrack, FloppySectorInfo info, byte[] data,
                          byte[] longData = null, IReadOnlyDictionary<SectorTagType, byte[]> tags = null)
    {
        CheckNotCompleted();

        (uint head, ushort track, byte subTrack) key = (head, track, subTrack);

        if(!_tracks.TryGetValue(key, out TrackEntry entry))
        {
            AddTrack(new FloppyTrackInfo
            {
                Head     = head,
                Track    = track,
                SubTrack = subTrack
            });

            entry = _tracks[key];
        }

        if((info.Flags & FloppySectorFlags.NoDataField) != 0) data = null;

        entry.Sectors.Add(new SectorEntry
        {
            Info     = info,
            Data     = data,
            LongData = longData,
            Tags     = tags == null ? null : new Dictionary<SectorTagType, byte[]>(tags)
        });

        return (uint)(entry.Sectors.Count - 1);
    }

    /// <summary>
    ///     Builds the layout of an image that stores its sectors linearly, with no physical information: one mapping
    ///     for the whole geometry, and tracks whose sectors are in ID order (<see cref="FloppyTrackFlags.LogicalOrder" />)
    ///     with the data the plugin reads for each address.
    /// </summary>
    /// <param name="cylinders">Cylinders</param>
    /// <param name="heads">Heads</param>
    /// <param name="sectorsPerTrack">Sectors per track</param>
    /// <param name="firstSectorId">Sector ID of the first sector of each track</param>
    /// <param name="sectorSize">Bytes per sector</param>
    /// <param name="encoding">Encoding of the tracks</param>
    /// <param name="dataRateKbps">Data rate of the tracks in kbit/s, 0 if unknown</param>
    /// <param name="readSector">Reads the data of an address; <c>null</c> if the image does not have it</param>
    /// <param name="interleave">
    ///     Interleave the disk was formatted with, if the image says: sectors are then listed in the physical order it
    ///     gives, instead of in ID order. 0 or 1 is no interleave.
    /// </param>
    /// <param name="skew">Sectors each track is rotated by from the previous one, if the image says</param>
    public void AddLinearImage(ushort cylinders, byte heads, ushort sectorsPerTrack, ushort firstSectorId,
                               uint sectorSize, FloppyEncoding encoding, ushort dataRateKbps,
                               Func<ulong, byte[]> readSector, byte interleave = 0, byte skew = 0)
    {
        bool physicalOrder = interleave > 1 || skew > 0;
        byte sizeCode = 0;

        while(sizeCode < 7 && 128u << sizeCode < sectorSize) sizeCode++;

        SetMappings([
            new FloppyMapping
            {
                FirstLba        = 0,
                Region          = FloppyMappingRegion.User,
                FirstCylinder   = 0,
                LastCylinder    = (ushort)(cylinders - 1),
                FirstHead       = 0,
                LastHead        = (byte)(heads - 1),
                SectorsPerTrack = sectorsPerTrack,
                FirstSectorId   = firstSectorId,
                SectorSize      = sectorSize,
                SizeCode        = sizeCode,
                Order           = FloppyTrackOrder.Interleaved
            }
        ]);

        ulong address = 0;
        int   ordinal = 0;

        for(ushort cylinder = 0; cylinder < cylinders; cylinder++)
        {
            for(byte head = 0; head < heads; head++)
            {
                AddTrack(new FloppyTrackInfo
                {
                    Head     = head,
                    Track    = cylinder,
                    Encoding = encoding,
                    Flags = physicalOrder
                                ? FloppyTrackFlags.Complete
                                : FloppyTrackFlags.Complete | FloppyTrackFlags.LogicalOrder,
                    DataRateKbps = dataRateKbps
                });

                ushort[] order        = PhysicalOrder(sectorsPerTrack, interleave, skew * ordinal++);
                ulong    trackAddress = address;
                address += sectorsPerTrack;

                foreach(ushort sector in order)
                {
                    byte[] data = readSector(trackAddress + sector);

                    AddSector(head, cylinder, 0, new FloppySectorInfo
                    {
                        IdCylinder = cylinder,
                        IdHead     = head,
                        IdSector   = (ushort)(firstSectorId + sector),
                        IdSizeCode = sizeCode,
                        Status     = data == null ? SectorStatus.NotDumped : SectorStatus.Dumped
                    }, data);
                }
            }
        }
    }

    /// <summary>
    ///     Builds the layout of an Apple Sony GCR diskette (400K single-sided or 800K double-sided) stored linearly: five
    ///     speed zones of 16 cylinders with 12, 11, 10, 9 and 8 sectors per track numbered from 0, one mapping each, and
    ///     tracks whose sectors are in ID order with their data, long data and tag.
    /// </summary>
    /// <param name="heads">1 for 400K, 2 for 800K</param>
    /// <param name="readSector">Reads the data of an address; <c>null</c> if the image does not have it</param>
    /// <param name="readLong">Reads the data and tag of an address, if the image has tags; may be <c>null</c></param>
    /// <param name="readTag">Reads the tag of an address, if the image has tags; may be <c>null</c></param>
    /// <param name="tagType">Type of the tags</param>
    public void AddAppleSonyImage(byte heads, Func<ulong, byte[]> readSector, Func<ulong, byte[]> readLong,
                                  Func<ulong, byte[]> readTag, SectorTagType tagType = SectorTagType.AppleSonyTag)
    {
        var   mappings = new List<FloppyMapping>();
        ulong firstLba = 0;

        for(ushort zone = 0; zone < 5; zone++)
        {
            var spt = (ushort)(12 - zone);

            mappings.Add(new FloppyMapping
            {
                FirstLba        = firstLba,
                Region          = FloppyMappingRegion.User,
                FirstCylinder   = (ushort)(zone * 16),
                LastCylinder    = (ushort)(zone * 16 + 15),
                FirstHead       = 0,
                LastHead        = (byte)(heads - 1),
                SectorsPerTrack = spt,
                FirstSectorId   = 0,
                SectorSize      = 512,
                SizeCode        = 2,
                Order           = FloppyTrackOrder.Interleaved
            });

            firstLba += 16u * heads * spt;
        }

        SetMappings(mappings);

        // The format byte of the address field: 0x02 for single-sided, 0x22 for double-sided disks
        byte  format  = heads == 1 ? (byte)0x02 : (byte)0x22;
        ulong address = 0;

        for(ushort cylinder = 0; cylinder < 80; cylinder++)
        {
            var spt = (ushort)(12 - cylinder / 16);

            for(byte head = 0; head < heads; head++)
            {
                AddTrack(new FloppyTrackInfo
                {
                    Head     = head,
                    Track    = cylinder,
                    Encoding = FloppyEncoding.SonyGcr,
                    Flags    = FloppyTrackFlags.Complete | FloppyTrackFlags.LogicalOrder
                });

                for(ushort sector = 0; sector < spt; sector++)
                {
                    byte[] data = readSector(address);
                    byte[] tag  = data == null ? null : readTag?.Invoke(address);

                    AddSector(head, cylinder, 0, new FloppySectorInfo
                    {
                        IdCylinder = cylinder,
                        IdHead     = head,
                        IdSector   = sector,
                        IdSizeCode = 2,
                        IdFormat   = format,
                        Flags      = FloppySectorFlags.NoSizeCode,
                        Status     = data == null ? SectorStatus.NotDumped : SectorStatus.Dumped
                    }, data, data == null ? null : readLong?.Invoke(address), tag == null
                                                                             ? null
                                                                             : new Dictionary<SectorTagType, byte[]>
                                                                             {
                                                                                 [tagType] = tag
                                                                             });

                    address++;
                }
            }
        }
    }

    /// <summary>
    ///     Physical order of the sectors of a track formatted with an interleave and rotated by a skew: each sector goes
    ///     interleave positions after the previous one, to the next free position when that one is taken.
    /// </summary>
    /// <param name="sectorsPerTrack">Sectors per track</param>
    /// <param name="interleave">Interleave, 0 or 1 for none</param>
    /// <param name="skew">Positions the first sector is rotated by</param>
    /// <returns>Sector index (0-based, in ID order) at each physical position</returns>
    public static ushort[] PhysicalOrder(ushort sectorsPerTrack, byte interleave, int skew)
    {
        var order = new ushort[sectorsPerTrack];

        if(sectorsPerTrack == 0) return order;

        bool[] taken    = new bool[sectorsPerTrack];
        int    step     = interleave < 1 ? 1 : interleave;
        int    position = skew % sectorsPerTrack;

        for(ushort sector = 0; sector < sectorsPerTrack; sector++)
        {
            while(taken[position]) position = (position + 1) % sectorsPerTrack;

            taken[position] = true;
            order[position] = sector;
            position        = (position + step) % sectorsPerTrack;
        }

        return order;
    }

    /// <summary>
    ///     Sets a sector skew table: entry n is the position in its track of sector ID FirstSectorId + n of the mappings
    ///     that name it, for soft-interleaved formats such as Apple II DOS 3.3 and ProDOS or CP/M. Set the tables before
    ///     the mappings that name them.
    /// </summary>
    /// <param name="table">Table number, from 1</param>
    /// <param name="entries">
    ///     Positions, or <see cref="SKEW_NO_SECTOR" /> for a sector ID the format does not have; the positions are a
    ///     permutation of 0 to their number - 1
    /// </param>
    /// <exception cref="ArgumentException">The table is not valid</exception>
    public void SetSkewTable(byte table, ushort[] entries)
    {
        CheckNotCompleted();

        if(table == 0 || entries == null || entries.Length > ushort.MaxValue || !IsValidSkewTable(entries))
            throw new ArgumentException("Invalid floppy skew table", nameof(entries));

        _skewTables[table] = (ushort[])entries.Clone();
    }

    /// <summary>Positions of a skew table: its entries that are not <see cref="SKEW_NO_SECTOR" /></summary>
    /// <param name="entries">The table</param>
    /// <returns>Number of positions</returns>
    public static int SkewPositions(ushort[] entries) => entries?.Count(static e => e != SKEW_NO_SECTOR) ?? 0;

    static bool IsValidSkewTable(ushort[] entries)
    {
        int positions = SkewPositions(entries);

        if(positions == 0) return false;

        bool[] seen = new bool[positions];

        foreach(ushort entry in entries)
        {
            if(entry == SKEW_NO_SECTOR) continue;

            if(entry >= positions || seen[entry]) return false;

            seen[entry] = true;
        }

        return true;
    }

    /// <summary>Sets the address mappings. Without them, <see cref="Complete" /> infers them.</summary>
    /// <param name="mappings">The mappings</param>
    /// <exception cref="ArgumentException">The mappings are not a valid set (see <see cref="ValidateMappings" />)</exception>
    public void SetMappings(IEnumerable<FloppyMapping> mappings)
    {
        CheckNotCompleted();

        List<FloppyMapping> list = mappings.ToList();

        if(!ValidateMappings(list, out _, out _, out _, _skewTables))
            throw new ArgumentException("Invalid floppy address mappings", nameof(mappings));

        _mappings    = list;
        _mappingsSet = true;
    }

    /// <summary>Freezes the layout: infers the mappings if none were set, then gives every sector its address.</summary>
    public void Complete()
    {
        CheckNotCompleted();

        _sorted = _tracks.Values.OrderBy(static t => t.Info.Head).
                          ThenBy(static t => t.Info.Track).
                          ThenBy(static t => t.Info.SubTrack).
                          ToArray();

        if(!_mappingsSet)
        {
            _mappings = FloppyMappingInference.Infer(_sorted.Select(static t => (t.Info,
                                                                         t.Sectors.Select(static s => s.Info).ToArray(),
                                                                         t.Sectors.Select(static s => s.Data).ToArray())).
                                                             ToList(),
                                                     out IReadOnlyDictionary<byte, ushort[]> inferredTables).
                ToList();

            foreach(KeyValuePair<byte, ushort[]> table in inferredTables) _skewTables[table.Key] = table.Value;
        }

        ValidateMappings(_mappings, out ulong userEnd, out ulong mappedOverflow, out bool hasUser, _skewTables);

        UserSectors = hasUser ? userEnd : 0;
        ulong nextLoose = mappedOverflow;

        for(int t = 0; t < _sorted.Length; t++)
        {
            TrackEntry track = _sorted[t];
            var        seen  = new Dictionary<ulong, uint>();

            for(int slot = 0; slot < track.Sectors.Count; slot++)
            {
                SectorEntry      sector = track.Sectors[slot];
                FloppySectorInfo info   = sector.Info;

                info.TwinIndex = 0;

                if((info.Flags & FloppySectorFlags.NoDataField) != 0)
                {
                    info.SectorAddress = 0;
                    info.AddressKind   = FloppyAddressKind.None;
                }
                else if(CanonicalAddress(track.Info, info, out ulong address))
                {
                    seen.TryGetValue(address, out uint twin);
                    seen[address] = twin + 1;

                    info.SectorAddress = address;
                    info.TwinIndex     = twin;
                    info.AddressKind   = address >= UserSectors ? FloppyAddressKind.Overflow : FloppyAddressKind.User;
                }
                else
                {
                    info.SectorAddress = UserSectors + nextLoose++;
                    info.AddressKind   = FloppyAddressKind.Overflow;
                }

                info.Length = sector.Data == null ? 0 : (uint)sector.Data.Length;

                // No data: a sector with no data field, or one that was not imaged, is not dumped, as libaaruformat says
                if(info.Length == 0) info.Status = SectorStatus.NotDumped;

                sector.Info        = info;
                track.Sectors[slot] = sector;

                if(info.AddressKind == FloppyAddressKind.None) continue;

                if(!_byAddress.TryGetValue(info.SectorAddress, out List<SectorEntry> instances))
                {
                    instances                       = [];
                    _byAddress[info.SectorAddress] = instances;
                }

                instances.Add(sector);
                if(instances.Count > 1) HasTwins = true;
            }

            FloppyTrackInfo trackInfo = track.Info;
            trackInfo.SectorCount = (ushort)track.Sectors.Count;
            trackInfo.Flags &= ~(FloppyTrackFlags.Mapped | FloppyTrackFlags.Unformatted);

            if(track.Sectors.Count == 0)
                trackInfo.Flags |= FloppyTrackFlags.Unformatted;
            else if(track.Sectors.All(s => s.Info.AddressKind == FloppyAddressKind.None ||
                                           s.Info.TwinIndex == 0 && IsCanonical(trackInfo, s.Info)))
                trackInfo.Flags |= FloppyTrackFlags.Mapped;

            // Tracks are values: both the sorted array and the lookup keep the updated one
            track.Info                                                    = trackInfo;
            _sorted[t]                                                    = track;
            _tracks[(trackInfo.Head, trackInfo.Track, trackInfo.SubTrack)] = track;
        }

        OverflowSectors = nextLoose;

        // The geometry is that of the user sectors: the cylinders and heads their mappings span, with the sectors per
        // track and sector size of the mapping that covers the most sectors. Overflow sectors are outside of it
        FloppyMapping[] user = _mappings.Where(static m => m.Region == FloppyMappingRegion.User).ToArray();

        FloppyMapping largest = user.OrderByDescending(static m => MappingSectors(m)).FirstOrDefault();

        SectorSize = largest.SectorSize;

        Geometry = largest.SectorsPerTrack == 0
                       ? ((ushort)0, (byte)0, (ushort)0)
                       : ((ushort)((ulong)(user.Max(static m => m.LastCylinder) -
                                           user.Min(static m => m.FirstCylinder)) /
                                   MappingStep(largest) +
                                   1),
                          (byte)(user.Max(static m => m.LastHead) - user.Min(static m => m.FirstHead) + 1),
                          largest.SectorsPerTrack);

        _completed = true;
    }

    void CheckNotCompleted()
    {
        if(_completed) throw new InvalidOperationException("The floppy layout is already completed");
    }

    bool CanonicalAddress(FloppyTrackInfo track, FloppySectorInfo sector, out ulong address)
    {
        address = 0;

        if(track.SubTrack != 0 || (sector.Flags & FloppySectorFlags.NoIdField) != 0) return false;

        foreach(FloppyMapping mapping in _mappings)
        {
            // The ID's cylinder and head must be the physical ones, unless the mapping does not check them
            if((mapping.Flags & FloppyMappingFlags.AnyIdCylinder) == 0 &&
               sector.IdCylinder != MappingIdCylinder(mapping, track.Track))
                continue;

            if((mapping.Flags & FloppyMappingFlags.AnyIdHead)     == 0 && sector.IdHead     != track.Head) continue;

            _skewTables.TryGetValue(mapping.SkewTable, out ushort[] skew);

            if(!MappingAddress(mapping, skew, track.Head, track.Track, sector.IdSector, out ulong relative)) continue;

            address = mapping.Region == FloppyMappingRegion.Overflow ? UserSectors + relative : relative;

            return true;
        }

        return false;
    }

    bool IsCanonical(FloppyTrackInfo track, FloppySectorInfo sector) =>
        CanonicalAddress(track, sector, out ulong address) && address == sector.SectorAddress;

#endregion

#region Mappings

    /// <summary>Number of addresses a mapping gives</summary>
    /// <param name="mapping">Mapping</param>
    /// <returns>Number of addresses</returns>
    public static ulong MappingSectors(FloppyMapping mapping) => MappingCylinders(mapping)                         *
                                                                  (ulong)(mapping.LastHead - mapping.FirstHead + 1) *
                                                                  mapping.SectorsPerTrack;

    /// <summary>
    ///     Cylinders a mapping covers: every physical track of its range, or every other one, double stepped
    /// </summary>
    /// <param name="mapping">Mapping</param>
    /// <returns>Number of cylinders</returns>
    public static ulong MappingCylinders(FloppyMapping mapping) =>
        (ulong)(mapping.LastCylinder - mapping.FirstCylinder) / MappingStep(mapping) + 1;

    /// <summary>Physical tracks from one cylinder of a mapping to the next: 2 double stepped, else 1</summary>
    static ulong MappingStep(FloppyMapping mapping) =>
        (mapping.Flags & FloppyMappingFlags.DoubleStep) != 0 ? 2UL : 1UL;

    /// <summary>Whether a mapping covers a physical track: in its range, and on its step when double stepped</summary>
    /// <param name="mapping">Mapping</param>
    /// <param name="track">Physical track</param>
    /// <returns><c>true</c> if it covers it</returns>
    public static bool MappingCoversTrack(FloppyMapping mapping, ushort track) =>
        track >= mapping.FirstCylinder && track <= mapping.LastCylinder &&
        (ulong)(track - mapping.FirstCylinder) % MappingStep(mapping) == 0;

    /// <summary>
    ///     Cylinder the ID fields of a physical track a mapping covers give: the track, or half of it, double stepped
    /// </summary>
    /// <param name="mapping">Mapping</param>
    /// <param name="track">Physical track</param>
    /// <returns>The ID cylinder</returns>
    public static ushort MappingIdCylinder(FloppyMapping mapping, ushort track) =>
        (mapping.Flags & FloppyMappingFlags.DoubleStep) != 0 ? (ushort)(track / 2) : track;

    /// <summary>Address a mapping gives a sector of a physical track, relative to its region, if it covers it.</summary>
    /// <param name="mapping">Mapping</param>
    /// <param name="skew">The mapping's skew table, <c>null</c> if it has none</param>
    /// <param name="head">Physical head</param>
    /// <param name="track">Physical track</param>
    /// <param name="idSector">Sector number of the ID</param>
    /// <param name="address">The address</param>
    /// <returns><c>true</c> if the mapping covers the sector</returns>
    public static bool MappingAddress(FloppyMapping mapping, ushort[] skew, uint head, ushort track, ushort idSector,
                                      out ulong address)
    {
        address = 0;

        if(!MappingCoversTrack(mapping, track)) return false;
        if(head < mapping.FirstHead || head > mapping.LastHead) return false;
        // Sector IDs a mapping covers: one per sector, or one per entry of its skew table, gaps included
        int ids = skew?.Length ?? mapping.SectorsPerTrack;

        if(idSector < mapping.FirstSectorId || idSector >= mapping.FirstSectorId + ids) return false;

        int index = idSector - mapping.FirstSectorId;

        // A skew table gives the position in the track of each sector ID, if the format has it
        ulong position = skew != null ? skew[index] : (ulong)index;

        if(position == SKEW_NO_SECTOR) return false;

        ulong cylinders = MappingCylinders(mapping);
        ulong heads     = (ulong)(mapping.LastHead - mapping.FirstHead + 1);
        ulong cylinder  = (ulong)(track - mapping.FirstCylinder) / MappingStep(mapping);
        ulong side      = head - mapping.FirstHead;

        ulong ordinal = mapping.Order switch
                        {
                            FloppyTrackOrder.SidesSequential => side * cylinders + cylinder,
                            FloppyTrackOrder.SidesSerpentine => side * cylinders +
                                                                (side % 2 == 1 ? cylinders - 1 - cylinder : cylinder),
                            _ => cylinder * heads + side
                        };

        address = mapping.FirstLba + ordinal * mapping.SectorsPerTrack + position;

        return true;
    }

    /// <summary>Whether two mappings covering a track in common cover a head and sector ID in common</summary>
    static bool IdsOverlap(FloppyMapping m, FloppyMapping o, IReadOnlyDictionary<byte, ushort[]> skewTables)
    {
        if(m.FirstHead > o.LastHead || o.FirstHead > m.LastHead) return false;

        // The sector IDs a mapping spans: its skew table's entries, gaps included
        int idsM = IdSpan(m, skewTables);
        int idsO = IdSpan(o, skewTables);

        return m.FirstSectorId <= o.FirstSectorId + idsO - 1 && o.FirstSectorId <= m.FirstSectorId + idsM - 1;
    }

    /// <summary>
    ///     Whether two mappings cover a physical track in common: double stepped ones every other track only
    /// </summary>
    static bool TracksOverlap(FloppyMapping a, FloppyMapping b)
    {
        int first = Math.Max(a.FirstCylinder, b.FirstCylinder);
        int last  = Math.Min(a.LastCylinder, b.LastCylinder);

        // Two tracks of the common range are enough to find one each covers, whatever their steps
        for(int track = first; track <= last && track <= first + 1; track++)
        {
            if(MappingCoversTrack(a, (ushort)track) && MappingCoversTrack(b, (ushort)track)) return true;
        }

        return false;
    }

    /// <summary>
    ///     Checks a set of mappings as libaaruformat does: at most 255; each well formed (ranges in order, sizes not 0,
    ///     the last ID in 16 bits, known region and order, a size code up to 7); no track, head and sector ID covered
    ///     twice; and within each region, addresses in one run from 0 with no gaps or overlaps.
    /// </summary>
    /// <param name="mappings">The mappings</param>
    /// <param name="userEnd">End of the user run</param>
    /// <param name="overflowEnd">End of the overflow run</param>
    /// <param name="hasUser">If there are user mappings</param>
    /// <param name="skewTables">Skew tables the mappings can name; a mapping naming another one is invalid</param>
    /// <returns><c>true</c> if the set is valid</returns>
    public static bool ValidateMappings(IReadOnlyList<FloppyMapping> mappings, out ulong userEnd, out ulong overflowEnd,
                                        out bool hasUser, IReadOnlyDictionary<byte, ushort[]> skewTables = null)
    {
        userEnd     = 0;
        overflowEnd = 0;
        hasUser     = false;

        if(mappings.Count > 255) return false;

        for(int i = 0; i < mappings.Count; i++)
        {
            FloppyMapping m = mappings[i];

            if(m.FirstCylinder > m.LastCylinder || m.FirstHead > m.LastHead) return false;
            if(m.SectorsPerTrack == 0 || m.SectorSize == 0) return false;
            if(m.FirstSectorId + m.SectorsPerTrack - 1 > 0xFFFF) return false;
            if(m.Region > FloppyMappingRegion.Overflow || m.Order > FloppyTrackOrder.SidesSerpentine) return false;
            if(m.SizeCode > 7) return false;
            if((m.Flags & ~(FloppyMappingFlags.AnyIdCylinder | FloppyMappingFlags.AnyIdHead |
                            FloppyMappingFlags.DoubleStep)) !=
               0)
                return false;

            // Double stepped, the last track is on the step of the first
            if((m.Flags & FloppyMappingFlags.DoubleStep) != 0 && (m.LastCylinder - m.FirstCylinder) % 2 != 0)
                return false;

            if(m.FirstLba > ulong.MaxValue - MappingSectors(m)) return false;

            // A skew table must exist, have a position for every sector of the mapping, and its last ID fit in 16 bits
            if(m.SkewTable != 0 &&
               (skewTables == null                                       ||
                !skewTables.TryGetValue(m.SkewTable, out ushort[] skew) ||
                SkewPositions(skew)            != m.SectorsPerTrack       ||
                m.FirstSectorId + skew.Length - 1 > 0xFFFF))
                return false;

            for(int j = 0; j < i; j++)
            {
                FloppyMapping o = mappings[j];

                if(TracksOverlap(m, o) && IdsOverlap(m, o, skewTables)) return false;
            }
        }

        foreach(FloppyMappingRegion region in new[]
                {
                    FloppyMappingRegion.User, FloppyMappingRegion.Overflow
                })
        {
            ulong end     = 0;
            int   reached = 0;

            while(true)
            {
                FloppyMapping[] next = mappings.Where(m => m.Region == region && m.FirstLba == end).ToArray();

                if(next.Length > 1) return false;
                if(next.Length == 0) break;

                end += MappingSectors(next[0]);
                reached++;
            }

            int inRegion = mappings.Count(m => m.Region == region);

            if(reached != inRegion) return false;

            if(region == FloppyMappingRegion.User)
            {
                userEnd = end;
                hasUser = inRegion > 0;
            }
            else
                overflowEnd = end;
        }

        return true;
    }

    static int IdSpan(FloppyMapping mapping, IReadOnlyDictionary<byte, ushort[]> skewTables) =>
        mapping.SkewTable != 0 && skewTables != null && skewTables.TryGetValue(mapping.SkewTable, out ushort[] skew)
            ? skew.Length
            : mapping.SectorsPerTrack;

    /// <summary>
    ///     Infers address mappings from the records of the tracks' sectors, with <see cref="FloppyMappingInference" />,
    ///     without their data
    /// </summary>
    /// <param name="tracks">Every track and its sectors in physical order</param>
    /// <param name="skewTables">The skew tables the mappings name</param>
    /// <returns>The mappings</returns>
    public static FloppyMapping[] InferMappings(IReadOnlyList<(FloppyTrackInfo track, FloppySectorInfo[] sectors)> tracks,
                                                out IReadOnlyDictionary<byte, ushort[]> skewTables) =>
        FloppyMappingInference.Infer(tracks.Select(static t => (t.track, t.sectors, (byte[][])null)).ToList(),
                                     out skewTables);

#endregion

#region IFloppyImage

    /// <summary>As <see cref="Interfaces.IFloppyImage.GetFloppyTrackLayout" /></summary>
    public ErrorNumber GetFloppyTrackLayout(uint                   head, ushort track, byte subTrack, out FloppyTrackInfo info,
                                            out FloppySectorInfo[] sectors)
    {
        info    = default(FloppyTrackInfo);
        sectors = null;

        if(!_tracks.TryGetValue((head, track, subTrack), out TrackEntry entry)) return ErrorNumber.SectorNotFound;

        info    = entry.Info;
        sectors = entry.Sectors.Select(static s => s.Info).ToArray();

        return ErrorNumber.NoError;
    }

    /// <summary>As <see cref="Interfaces.IFloppyImage.FindFloppySector" /></summary>
    public ErrorNumber FindFloppySector(uint head, ushort track, byte subTrack, ushort idSector, uint occurrence,
                                        out uint slot)
    {
        slot = 0;

        if(!_tracks.TryGetValue((head, track, subTrack), out TrackEntry entry)) return ErrorNumber.SectorNotFound;

        uint seen = 0;

        for(int i = 0; i < entry.Sectors.Count; i++)
        {
            FloppySectorInfo info = entry.Sectors[i].Info;

            if((info.Flags & FloppySectorFlags.NoIdField) != 0 || info.IdSector != idSector) continue;

            if(seen++ != occurrence) continue;

            slot = (uint)i;

            return ErrorNumber.NoError;
        }

        return ErrorNumber.SectorNotFound;
    }

    /// <summary>As <see cref="Interfaces.IFloppyImage.ReadFloppySector" /></summary>
    public ErrorNumber ReadFloppySector(uint                 head, ushort track, byte subTrack, uint slot, out byte[] buffer,
                                        out FloppySectorInfo info) =>
        ReadSlot(head, track, subTrack, slot, false, out buffer, out info);

    /// <summary>As <see cref="Interfaces.IFloppyImage.ReadFloppySectorLong" /></summary>
    public ErrorNumber ReadFloppySectorLong(uint                 head, ushort track, byte subTrack, uint slot,
                                            out byte[]           buffer, out FloppySectorInfo info) =>
        ReadSlot(head, track, subTrack, slot, true, out buffer, out info);

    /// <summary>As <see cref="Interfaces.IFloppyImage.ReadFloppySectorTag" /></summary>
    public ErrorNumber ReadFloppySectorTag(uint       head, ushort track, byte subTrack, uint slot, SectorTagType tag,
                                           out byte[] buffer)
    {
        buffer = null;

        if(!_tracks.TryGetValue((head, track, subTrack), out TrackEntry entry) || slot >= entry.Sectors.Count)
            return ErrorNumber.SectorNotFound;

        return TagOf(entry.Sectors[(int)slot], tag, out buffer);
    }

    /// <summary>As <see cref="Interfaces.IFloppyImage.ReadFloppyTrack" /></summary>
    public ErrorNumber ReadFloppyTrack(uint head, ushort track, byte subTrack, out byte[] buffer,
                                       out FloppySectorInfo[] sectors) =>
        ReadTrack(head, track, subTrack, false, out buffer, out sectors);

    /// <summary>As <see cref="Interfaces.IFloppyImage.ReadFloppyTrackLong" /></summary>
    public ErrorNumber ReadFloppyTrackLong(uint head, ushort track, byte subTrack, out byte[] buffer,
                                           out FloppySectorInfo[] sectors) =>
        ReadTrack(head, track, subTrack, true, out buffer, out sectors);

    /// <summary>As <see cref="Interfaces.IFloppyImage.FloppyAddressToSlot" /></summary>
    public ErrorNumber FloppyAddressToSlot(ulong sectorAddress, bool negative, uint twinIndex, out uint head,
                                           out ushort track, out byte subTrack, out uint slot)
    {
        head     = 0;
        track    = 0;
        subTrack = 0;
        slot     = 0;

        if(negative) return ErrorNumber.SectorNotFound;

        foreach(TrackEntry entry in _sorted)
        {
            for(int i = 0; i < entry.Sectors.Count; i++)
            {
                FloppySectorInfo info = entry.Sectors[i].Info;

                if(info.AddressKind == FloppyAddressKind.None ||
                   info.SectorAddress != sectorAddress        ||
                   info.TwinIndex     != twinIndex)
                    continue;

                head     = entry.Info.Head;
                track    = entry.Info.Track;
                subTrack = entry.Info.SubTrack;
                slot     = (uint)i;

                return ErrorNumber.NoError;
            }
        }

        return ErrorNumber.SectorNotFound;
    }

    ErrorNumber ReadSlot(uint head, ushort track, byte subTrack, uint slot, bool longSector, out byte[] buffer,
                         out FloppySectorInfo info)
    {
        buffer = null;
        info   = default(FloppySectorInfo);

        if(!_tracks.TryGetValue((head, track, subTrack), out TrackEntry entry) || slot >= entry.Sectors.Count)
            return ErrorNumber.SectorNotFound;

        SectorEntry sector = entry.Sectors[(int)slot];
        info = sector.Info;

        byte[] data = longSector ? sector.LongData ?? sector.Data : sector.Data;

        if(data == null) return ErrorNumber.NoData;

        buffer = (byte[])data.Clone();

        if(longSector) info.Length = (uint)buffer.Length;

        return ErrorNumber.NoError;
    }

    ErrorNumber ReadTrack(uint                   head, ushort track, byte subTrack, bool longSectors, out byte[] buffer,
                          out FloppySectorInfo[] sectors)
    {
        buffer  = null;
        sectors = null;

        if(!_tracks.TryGetValue((head, track, subTrack), out TrackEntry entry)) return ErrorNumber.SectorNotFound;

        sectors = new FloppySectorInfo[entry.Sectors.Count];
        var  output = new List<byte>();

        for(int i = 0; i < entry.Sectors.Count; i++)
        {
            SectorEntry sector = entry.Sectors[i];
            byte[]      data   = longSectors ? sector.LongData ?? sector.Data : sector.Data;

            sectors[i]        = sector.Info;
            sectors[i].Offset = (uint)output.Count;
            sectors[i].Length = data == null ? 0 : (uint)data.Length;

            if(data != null) output.AddRange(data);
        }

        buffer = output.ToArray();

        return ErrorNumber.NoError;
    }

    static ErrorNumber TagOf(SectorEntry sector, SectorTagType tag, out byte[] buffer)
    {
        buffer = null;

        if(sector.Tags == null || !sector.Tags.TryGetValue(tag, out byte[] value)) return ErrorNumber.NoData;

        buffer = (byte[])value.Clone();

        return ErrorNumber.NoError;
    }

#endregion

#region IMediaImage

    /// <summary>Nominal size of an address: its mapping's sector size, or the image's</summary>
    uint NominalSize(ulong sectorAddress)
    {
        bool  overflow = sectorAddress >= UserSectors;
        ulong relative = overflow ? sectorAddress - UserSectors : sectorAddress;

        foreach(FloppyMapping mapping in _mappings)
        {
            if(mapping.Region == FloppyMappingRegion.Overflow != overflow) continue;

            if(relative >= mapping.FirstLba && relative < mapping.FirstLba + MappingSectors(mapping))
                return mapping.SectorSize;
        }

        return SectorSize == 0 ? 512 : SectorSize;
    }

    ErrorNumber Instance(ulong sectorAddress, bool negative, uint twin, out SectorEntry sector)
    {
        sector = default(SectorEntry);

        if(negative) return ErrorNumber.NotSupported;

        if(sectorAddress >= UserSectors + OverflowSectors) return ErrorNumber.OutOfRange;

        if(!_byAddress.TryGetValue(sectorAddress, out List<SectorEntry> instances) || twin >= instances.Count)
            return twin == 0 ? ErrorNumber.NoError : ErrorNumber.OutOfRange;

        sector = instances[(int)twin];

        return ErrorNumber.NoError;
    }

    /// <summary>
    ///     As <see cref="Interfaces.IMediaImage.ReadSector" />. A sector not dumped, or that no track has, reads as zeros
    ///     of its nominal size with <see cref="SectorStatus.NotDumped" />.
    /// </summary>
    public ErrorNumber ReadSector(ulong sectorAddress, bool negative, out byte[] buffer, out SectorStatus sectorStatus) =>
        ReadInstance(sectorAddress, negative, 0, false, out buffer, out sectorStatus);

    /// <summary>As <see cref="Interfaces.IMediaImage.ReadSectorLong" /></summary>
    public ErrorNumber ReadSectorLong(ulong sectorAddress, bool negative, out byte[] buffer,
                                      out SectorStatus sectorStatus) =>
        ReadInstance(sectorAddress, negative, 0, true, out buffer, out sectorStatus);

    /// <summary>As <see cref="Interfaces.IMediaImage.ReadSectors" /></summary>
    public ErrorNumber ReadSectors(ulong              sectorAddress, bool negative, uint length, out byte[] buffer,
                                   out SectorStatus[] sectorStatus) =>
        ReadMany(sectorAddress, negative, length, false, out buffer, out sectorStatus);

    /// <summary>As <see cref="Interfaces.IMediaImage.ReadSectorsLong" /></summary>
    public ErrorNumber ReadSectorsLong(ulong              sectorAddress, bool negative, uint length, out byte[] buffer,
                                       out SectorStatus[] sectorStatus) =>
        ReadMany(sectorAddress, negative, length, true, out buffer, out sectorStatus);

    /// <summary>As <see cref="Interfaces.IMediaImage.ReadSectorTag" /></summary>
    public ErrorNumber ReadSectorTag(ulong sectorAddress, bool negative, SectorTagType tag, out byte[] buffer)
    {
        buffer = null;
        ErrorNumber errno = Instance(sectorAddress, negative, 0, out SectorEntry sector);

        if(errno != ErrorNumber.NoError) return errno;

        return sector == null ? ErrorNumber.NoData : TagOf(sector, tag, out buffer);
    }

    /// <summary>As <see cref="Interfaces.IMediaImage.ReadSectorsTag" /></summary>
    public ErrorNumber ReadSectorsTag(ulong sectorAddress, bool negative, uint length, SectorTagType tag,
                                      out byte[] buffer)
    {
        buffer = null;
        var output = new List<byte>();

        for(uint i = 0; i < length; i++)
        {
            ErrorNumber errno = ReadSectorTag(sectorAddress + i, negative, tag, out byte[] value);

            if(errno != ErrorNumber.NoError) return errno;

            output.AddRange(value);
        }

        buffer = output.ToArray();

        return ErrorNumber.NoError;
    }

    ErrorNumber ReadInstance(ulong            sectorAddress, bool negative, uint twin, bool longSector, out byte[] buffer,
                             out SectorStatus sectorStatus)
    {
        buffer       = null;
        sectorStatus = SectorStatus.NotDumped;

        ErrorNumber errno = Instance(sectorAddress, negative, twin, out SectorEntry sector);

        if(errno != ErrorNumber.NoError) return errno;

        byte[] data = sector == null ? null : longSector ? sector.LongData ?? sector.Data : sector.Data;

        if(data == null)
        {
            buffer = new byte[NominalSize(sectorAddress)];

            return ErrorNumber.NoError;
        }

        buffer       = (byte[])data.Clone();
        sectorStatus = sector.Info.Status;

        return ErrorNumber.NoError;
    }

    ErrorNumber ReadMany(ulong              sectorAddress, bool negative, uint length, bool longSectors, out byte[] buffer,
                         out SectorStatus[] sectorStatus)
    {
        buffer       = null;
        sectorStatus = null;

        if(sectorAddress + length > UserSectors + OverflowSectors) return ErrorNumber.OutOfRange;

        var output = new List<byte>();
        sectorStatus = new SectorStatus[length];

        for(uint i = 0; i < length; i++)
        {
            ErrorNumber errno = ReadInstance(sectorAddress + i, negative, 0, longSectors, out byte[] data,
                                             out sectorStatus[i]);

            if(errno != ErrorNumber.NoError) return errno;

            output.AddRange(data);
        }

        buffer = output.ToArray();

        return ErrorNumber.NoError;
    }

#endregion

#region ITwinSectorsImage

    /// <summary>As <see cref="Interfaces.ITwinSectorsImage.GetSectorTwinCount" /></summary>
    public ErrorNumber GetSectorTwinCount(ulong sectorAddress, bool negative, out uint count)
    {
        count = 0;
        ErrorNumber errno = Instance(sectorAddress, negative, 0, out _);

        if(errno != ErrorNumber.NoError) return errno;

        if(_byAddress.TryGetValue(sectorAddress, out List<SectorEntry> instances)) count = (uint)instances.Count;

        return ErrorNumber.NoError;
    }

    /// <summary>As <see cref="Interfaces.ITwinSectorsImage.ReadSectorTwin" /></summary>
    public ErrorNumber ReadSectorTwin(ulong            sectorAddress, bool negative, uint index, out byte[] buffer,
                                      out SectorStatus sectorStatus) =>
        ReadInstance(sectorAddress, negative, index, false, out buffer, out sectorStatus);

    /// <summary>As <see cref="Interfaces.ITwinSectorsImage.ReadSectorTwinLong" /></summary>
    public ErrorNumber ReadSectorTwinLong(ulong            sectorAddress, bool negative, uint index, out byte[] buffer,
                                          out SectorStatus sectorStatus) =>
        ReadInstance(sectorAddress, negative, index, true, out buffer, out sectorStatus);

    /// <summary>As <see cref="Interfaces.ITwinSectorsImage.ReadSectorTwinTag" /></summary>
    public ErrorNumber ReadSectorTwinTag(ulong      sectorAddress, bool negative, uint index, SectorTagType tag,
                                         out byte[] buffer)
    {
        buffer = null;
        ErrorNumber errno = Instance(sectorAddress, negative, index, out SectorEntry sector);

        if(errno != ErrorNumber.NoError) return errno;

        return sector == null ? ErrorNumber.NoData : TagOf(sector, tag, out buffer);
    }

    /// <summary>As <see cref="Interfaces.ITwinSectorsImage.GetTwinSectors" /></summary>
    public ErrorNumber GetTwinSectors(out List<TwinSectorInfo> twinSectors)
    {
        twinSectors = _byAddress.Where(static a => a.Value.Count > 1).
                                 OrderBy(static a => a.Key).
                                 Select(static a => new TwinSectorInfo
                                  {
                                      sectorAddress = a.Key,
                                      count         = (uint)a.Value.Count,
                                      negative      = false
                                  }).
                                 ToList();

        return ErrorNumber.NoError;
    }

#endregion

#region Nested types

    sealed class SectorEntry
    {
        public byte[]                            Data;
        public FloppySectorInfo                  Info;
        public byte[]                            LongData;
        public Dictionary<SectorTagType, byte[]> Tags;
    }

    struct TrackEntry
    {
        public FloppyTrackInfo   Info;
        public List<SectorEntry> Sectors;
    }

#endregion
}