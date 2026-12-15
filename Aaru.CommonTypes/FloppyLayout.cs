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
    readonly Dictionary<byte, FloppyPiece[]>                      _pieceTables = [];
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

    /// <summary>
    ///     Piece tables, by number (from 1), that mappings with <see cref="FloppyMappingFlags.Pieces" /> name to
    ///     place their logical sectors in the physical sectors of each cylinder
    /// </summary>
    public IReadOnlyDictionary<byte, FloppyPiece[]> FloppyPieceTables => _pieceTables;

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
                                          FloppyEncoding.Fm or FloppyEncoding.EmuFm or FloppyEncoding.AtariFm =>
                                              MediaEncoding.FM,
                                          FloppyEncoding.Mfm or FloppyEncoding.AmigaMfm or FloppyEncoding.Aed6200P or
                                              FloppyEncoding.AtariMfm => MediaEncoding.MFM,
                                          FloppyEncoding.M2fmIntel or FloppyEncoding.M2fmDec or FloppyEncoding.M2fmHp =>
                                              MediaEncoding.M2FM,
                                          FloppyEncoding.AppleGcr53 or FloppyEncoding.AppleGcr62 or
                                              FloppyEncoding.SonyGcr => MediaEncoding.AppleGCR,
                                          FloppyEncoding.CommodoreGcr => MediaEncoding.CommodoreGCR,
                                          FloppyEncoding.ArburgData or FloppyEncoding.ArburgSys =>
                                              MediaEncoding.Arburg,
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

    /// <summary>
    ///     Sets a piece table: where the logical sectors of each cylinder of the mappings with
    ///     <see cref="FloppyMappingFlags.Pieces" /> that name it are, for formats whose sectors are of several sizes
    ///     such as XDF. Set the tables before the mappings that name them.
    /// </summary>
    /// <param name="table">Table number, from 1</param>
    /// <param name="pieces">The pieces (see <see cref="IsValidPieceTable" />)</param>
    /// <exception cref="ArgumentException">The table is not valid</exception>
    public void SetPieceTable(byte table, FloppyPiece[] pieces)
    {
        CheckNotCompleted();

        if(table == 0 || !IsValidPieceTable(pieces))
            throw new ArgumentException("Invalid floppy piece table", nameof(pieces));

        _pieceTables[table] = (FloppyPiece[])pieces.Clone();
    }

    /// <summary>
    ///     Checks a piece table on its own, as libaaruformat does: at least one piece and at most 65535; known kinds;
    ///     pieces of at least one logical sector, whose positions fit in 16 bits and do not overlap; Sector pieces with
    ///     a size code up to 7, a source of 0, and no two with the same head and sector ID; Alias pieces with head,
    ///     sector ID, size code and skip 0, reading positions that Sector pieces hold. What depends on the mappings
    ///     that name it is checked with them, by <see cref="ValidateMappings" />.
    /// </summary>
    /// <param name="pieces">The pieces</param>
    /// <returns><c>true</c> if the table is valid</returns>
    public static bool IsValidPieceTable(FloppyPiece[] pieces)
    {
        if(pieces is not { Length: > 0 } || pieces.Length > ushort.MaxValue) return false;

        HashSet<(byte head, ushort sectorId)> ids = [];

        foreach(FloppyPiece piece in pieces)
        {
            if(piece.Count == 0 || piece.FirstPosition + piece.Count > 0x10000) return false;

            switch(piece.Kind)
            {
                case FloppyPieceKind.Sector:
                    if(piece.SizeCode > 7 || piece.Source != 0 || !ids.Add((piece.Head, piece.SectorId)))
                        return false;

                    break;
                case FloppyPieceKind.Alias:
                    if(piece.Head != 0 || piece.SectorId != 0 || piece.SizeCode != 0 || piece.Skip != 0)
                        return false;

                    break;
                default:
                    return false;
            }
        }

        // No position is covered twice
        FloppyPiece[] sorted = pieces.OrderBy(static p => p.FirstPosition).ToArray();

        for(int i = 1; i < sorted.Length; i++)
        {
            if(sorted[i - 1].FirstPosition + sorted[i - 1].Count > sorted[i].FirstPosition) return false;
        }

        // An alias reads positions that Sector pieces hold
        foreach(FloppyPiece alias in pieces.Where(static p => p.Kind == FloppyPieceKind.Alias))
        {
            for(int position = alias.Source; position < alias.Source + alias.Count; position++)
            {
                if(PieceAt(pieces, position) is not { Kind: FloppyPieceKind.Sector }) return false;
            }
        }

        return true;
    }

    /// <summary>The piece of a table that covers a position of a cylinder, if any</summary>
    /// <param name="pieces">The table</param>
    /// <param name="position">Position in the cylinder</param>
    /// <returns>The piece, <c>null</c> if none covers it</returns>
    public static FloppyPiece? PieceAt(FloppyPiece[] pieces, int position)
    {
        if(pieces == null) return null;

        foreach(FloppyPiece piece in pieces)
        {
            if(position >= piece.FirstPosition && position < piece.FirstPosition + piece.Count) return piece;
        }

        return null;
    }

    /// <summary>Sets the address mappings. Without them, <see cref="Complete" /> infers them.</summary>
    /// <param name="mappings">The mappings</param>
    /// <exception cref="ArgumentException">The mappings are not a valid set (see <see cref="ValidateMappings" />)</exception>
    public void SetMappings(IEnumerable<FloppyMapping> mappings)
    {
        CheckNotCompleted();

        List<FloppyMapping> list = mappings.ToList();

        if(!ValidateMappings(list, out _, out _, out _, _skewTables, _pieceTables))
            throw new ArgumentException("Invalid floppy address mappings", nameof(mappings));

        _mappings    = list;
        _mappingsSet = true;
    }

    /// <summary>
    ///     Gives a 2MGUI disk's stream sectors, inferred as such, the status their own sum says: their data CRC never
    ///     checks, as 2MGUI cuts each transfer short, so every one reads as errored until its sum says it is whole
    /// </summary>
    void CheckTwoMGuiTracks()
    {
        foreach(FloppyMapping mapping in _mappings.Where(static m => (m.Flags & FloppyMappingFlags.Stream) != 0))
        {
            foreach(TrackEntry track in _sorted)
            {
                if(track.Info.SubTrack != 0                    ||
                   track.Info.Head      < mapping.FirstHead    ||
                   track.Info.Head      > mapping.LastHead     ||
                   !MappingCoversTrack(mapping, track.Info.Track))
                    continue;

                foreach(SectorEntry sector in track.Sectors)
                {
                    if(sector.Info.IdSector   != mapping.FirstSectorId ||
                       sector.Info.IdSizeCode != mapping.SizeCode      ||
                       sector.Info.Status     != SectorStatus.Errored  ||
                       !FloppyKnownFormats.TwoMGuiTrackChecks(sector.Data, mapping.StreamBytes))
                        continue;

                    sector.Info.Status = SectorStatus.Dumped;
                }
            }
        }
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
                                                     out IReadOnlyDictionary<byte, ushort[]> inferredTables,
                                                     out IReadOnlyDictionary<byte, FloppyPiece[]> inferredPieces).
                ToList();

            foreach(KeyValuePair<byte, ushort[]> table in inferredTables) _skewTables[table.Key] = table.Value;

            foreach(KeyValuePair<byte, FloppyPiece[]> table in inferredPieces) _pieceTables[table.Key] = table.Value;

            CheckTwoMGuiTracks();
        }

        ValidateMappings(_mappings, out ulong userEnd, out ulong mappedOverflow, out bool hasUser, _skewTables,
                         _pieceTables);

        UserSectors = hasUser ? userEnd : 0;
        ulong nextLoose = mappedOverflow;

        for(int t = 0; t < _sorted.Length; t++)
        {
            TrackEntry track     = _sorted[t];
            var        seen      = new Dictionary<ulong, uint>();
            int[]      positions = NoIdPositions(track);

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
                // A physical sector holding logical sectors has no twins: another one with its address is loose
                else if(CanonicalAddress(track.Info, info, positions[slot], out ulong address, out bool piece) &&
                        !(piece && seen.ContainsKey(address)))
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
            else if(track.Sectors.Select((s, slot) => (s, slot)).
                           All(e => e.s.Info.AddressKind == FloppyAddressKind.None ||
                                    e.s.Info.TwinIndex == 0 && IsCanonical(trackInfo, e.s.Info, positions[e.slot])))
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

    /// <summary>
    ///     Position of each sector of a track among its sectors with no ID field and a data field, the number a
    ///     <see cref="FloppyMappingFlags.NoIdFields" /> mapping gives it; 0 for the others
    /// </summary>
    static int[] NoIdPositions(TrackEntry track)
    {
        int[] positions = new int[track.Sectors.Count];
        var   next      = 0;

        for(int slot = 0; slot < positions.Length; slot++)
        {
            if((track.Sectors[slot].Info.Flags & (FloppySectorFlags.NoIdField | FloppySectorFlags.NoDataField)) ==
               FloppySectorFlags.NoIdField)
                positions[slot] = next++;
        }

        return positions;
    }

    bool CanonicalAddress(FloppyTrackInfo track, FloppySectorInfo sector, int noIdPosition, out ulong address,
                          out bool piece)
    {
        address = 0;
        piece   = false;

        if(track.SubTrack != 0) return false;

        bool noId = (sector.Flags & FloppySectorFlags.NoIdField) != 0;

        foreach(FloppyMapping mapping in _mappings)
        {
            // A sector with no ID field is covered only by a NoIdFields mapping, numbered by its order on the track
            if(noId != ((mapping.Flags & FloppyMappingFlags.NoIdFields) != 0)) continue;

            if(noId)
            {
                if(noIdPosition > ushort.MaxValue - mapping.FirstSectorId) continue;

                _skewTables.TryGetValue(mapping.SkewTable, out ushort[] noIdSkew);

                if(!MappingAddress(mapping, noIdSkew, track.Head, track.Track,
                                   (ushort)(mapping.FirstSectorId + noIdPosition), out ulong noIdRelative))
                    continue;

                address = mapping.Region == FloppyMappingRegion.Overflow ? UserSectors + noIdRelative : noIdRelative;

                return true;
            }

            // The ID's cylinder and head must be the physical ones, unless the mapping does not check them
            if((mapping.Flags & FloppyMappingFlags.AnyIdCylinder) == 0 &&
               sector.IdCylinder != MappingIdCylinder(mapping, track.Track, track.Head))
                continue;

            if((mapping.Flags & FloppyMappingFlags.AnyIdHead)     == 0 && sector.IdHead     != track.Head) continue;

            ulong relative;

            if((mapping.Flags & FloppyMappingFlags.Pieces) != 0)
            {
                _pieceTables.TryGetValue(mapping.SkewTable, out FloppyPiece[] pieces);

                if(!PieceAddress(mapping, pieces, track.Head, track.Track, sector.IdSector, sector.IdSizeCode,
                                 out relative, out _))
                    continue;

                piece = true;
            }
            else
            {
                _skewTables.TryGetValue(mapping.SkewTable, out ushort[] skew);

                if(!MappingAddress(mapping, skew, track.Head, track.Track, sector.IdSector, out relative)) continue;
            }

            address = mapping.Region == FloppyMappingRegion.Overflow ? UserSectors + relative : relative;

            return true;
        }

        return false;
    }

    bool IsCanonical(FloppyTrackInfo track, FloppySectorInfo sector, int noIdPosition) =>
        CanonicalAddress(track, sector, noIdPosition, out ulong address, out _) && address == sector.SectorAddress;

#endregion

#region Mappings

    /// <summary>
    ///     Number of addresses a mapping gives. For a mapping with <see cref="FloppyMappingFlags.Stream" />, the whole
    ///     logical sectors of its own stream bytes: the addresses of a stream of several zones, that can cross from one
    ///     to the next, are <see cref="StreamAddresses" />, all given by its first zone (see
    ///     <see cref="MappingAddresses" />).
    /// </summary>
    /// <param name="mapping">Mapping</param>
    /// <returns>Number of addresses</returns>
    public static ulong MappingSectors(FloppyMapping mapping) => (mapping.Flags & FloppyMappingFlags.Stream) != 0
                                                                     ? mapping.SectorSize == 0
                                                                           ? 0
                                                                           : StreamMappingBytes(mapping) /
                                                                             mapping.SectorSize
                                                                     : MappingCylinders(mapping)                    *
                                                                       (ulong)(mapping.LastHead - mapping.FirstHead +
                                                                               1)                                   *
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
    ///     Cylinder the ID fields of a physical track and head a mapping covers give: the track, or half of it, double
    ///     stepped; the logical track number, 2 × cylinder + head, when the system numbers its tracks so; one more when
    ///     it counts its tracks from 1
    /// </summary>
    /// <param name="mapping">Mapping</param>
    /// <param name="track">Physical track</param>
    /// <param name="head">Physical head</param>
    /// <returns>The ID cylinder</returns>
    public static ushort MappingIdCylinder(FloppyMapping mapping, ushort track, uint head)
    {
        ushort cylinder = (mapping.Flags & FloppyMappingFlags.DoubleStep) != 0 ? (ushort)(track / 2) : track;

        if((mapping.Flags & FloppyMappingFlags.IdCylinderIsTrack) != 0) cylinder = (ushort)(cylinder * 2 + head);

        return (mapping.Flags & FloppyMappingFlags.IdCylinderFromOne) != 0 ? (ushort)(cylinder + 1) : cylinder;
    }

    /// <summary>Address a mapping gives a sector of a physical track, relative to its region, if it covers it.</summary>
    /// <param name="mapping">Mapping</param>
    /// <param name="skew">The mapping's skew table, <c>null</c> if it has none</param>
    /// <param name="head">Physical head</param>
    /// <param name="track">Physical track</param>
    /// <param name="idSector">Sector number of the ID</param>
    /// <param name="address">The address</param>
    /// <returns>
    ///     <c>true</c> if the mapping covers the sector; always <c>false</c> for a mapping with
    ///     <see cref="FloppyMappingFlags.Pieces" />, whose addresses <see cref="PieceAddress" /> gives, and for one
    ///     with <see cref="FloppyMappingFlags.Stream" />, whose stream sectors have loose addresses
    /// </returns>
    public static bool MappingAddress(FloppyMapping mapping, ushort[] skew, uint head, ushort track, ushort idSector,
                                      out ulong address)
    {
        address = 0;

        if((mapping.Flags & (FloppyMappingFlags.Pieces | FloppyMappingFlags.Stream)) != 0) return false;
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

    /// <summary>
    ///     Address a mapping with <see cref="FloppyMappingFlags.Pieces" /> gives a physical sector of a track,
    ///     relative to its region, if a Sector piece of its piece table is that sector: the address of the first of the
    ///     logical sectors it holds.
    /// </summary>
    /// <param name="mapping">Mapping</param>
    /// <param name="pieces">The mapping's piece table</param>
    /// <param name="head">Physical head</param>
    /// <param name="track">Physical track</param>
    /// <param name="idSector">Sector number of the ID</param>
    /// <param name="sizeCode">Size code of the ID</param>
    /// <param name="address">The address</param>
    /// <param name="count">Logical sectors the sector holds, at consecutive addresses</param>
    /// <returns><c>true</c> if the mapping covers the sector</returns>
    public static bool PieceAddress(FloppyMapping mapping, FloppyPiece[] pieces, uint head, ushort track,
                                    ushort idSector, byte sizeCode, out ulong address, out ushort count)
    {
        address = 0;
        count   = 0;

        if((mapping.Flags & FloppyMappingFlags.Pieces) == 0 || pieces == null) return false;
        if(!MappingCoversTrack(mapping, track)) return false;
        if(head < mapping.FirstHead || head > mapping.LastHead) return false;

        foreach(FloppyPiece piece in pieces)
        {
            if(piece.Kind     != FloppyPieceKind.Sector     ||
               piece.Head     != head - mapping.FirstHead ||
               piece.SectorId != idSector                 ||
               piece.SizeCode != sizeCode)
                continue;

            address = mapping.FirstLba + CylinderOrdinal(mapping, track) * PiecePositions(mapping) +
                      piece.FirstPosition;

            count = piece.Count;

            return true;
        }

        return false;
    }

    /// <summary>Logical sectors of a cylinder of a mapping with <see cref="FloppyMappingFlags.Pieces" /></summary>
    /// <param name="mapping">Mapping</param>
    /// <returns>Sectors per track times its heads</returns>
    public static ulong PiecePositions(FloppyMapping mapping) =>
        (ulong)mapping.SectorsPerTrack * (ulong)(mapping.LastHead - mapping.FirstHead + 1);

    /// <summary>Cylinder of a mapping a physical track it covers is, from 0</summary>
    static ulong CylinderOrdinal(FloppyMapping mapping, ushort track) =>
        (ulong)(track - mapping.FirstCylinder) / MappingStep(mapping);

    /// <summary>
    ///     Whether a mapping with <see cref="FloppyMappingFlags.Pieces" /> fits its piece table: it is Interleaved with
    ///     size code and first sector ID 0, its table exists, the pieces' positions are within a cylinder, the Sector
    ///     pieces' heads within the mapping, and each holds its size in logical sectors less the ones it skips.
    /// </summary>
    static bool PiecesFit(FloppyMapping m, IReadOnlyDictionary<byte, FloppyPiece[]> pieceTables)
    {
        if(m.Order != FloppyTrackOrder.Interleaved || m.SizeCode != 0 || m.FirstSectorId != 0 || m.SkewTable == 0)
            return false;

        if(pieceTables == null || !pieceTables.TryGetValue(m.SkewTable, out FloppyPiece[] pieces)) return false;

        ulong positions = PiecePositions(m);

        if(positions > 0x10000) return false;

        foreach(FloppyPiece piece in pieces)
        {
            if((ulong)piece.FirstPosition + piece.Count > positions) return false;

            if(piece.Kind != FloppyPieceKind.Sector) continue;

            uint size = 128u << piece.SizeCode;

            if(piece.Head > m.LastHead - m.FirstHead || size % m.SectorSize != 0) return false;

            if(size / m.SectorSize != (ulong)piece.Skip + piece.Count) return false;
        }

        return true;
    }

    /// <summary>
    ///     Whether two mappings covering a track in common cover a head and sector ID in common: a mapping with pieces
    ///     spans every sector ID of its tracks and heads, as libaaruformat checks
    /// </summary>
    static bool IdsOverlap(FloppyMapping m, FloppyMapping o, IReadOnlyDictionary<byte, ushort[]> skewTables)
    {
        if(m.FirstHead > o.LastHead || o.FirstHead > m.LastHead) return false;

        if((m.Flags & FloppyMappingFlags.Pieces) != 0 || (o.Flags & FloppyMappingFlags.Pieces) != 0) return true;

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
    ///     the last ID in 16 bits, known region and order, a size code up to 7, or 8 for a stream sector); mappings
    ///     with pieces fitting their piece table, and the zones of a byte stream agreeing; no track, head and sector ID
    ///     covered twice; and within each region, addresses in one run from 0 with no gaps or overlaps.
    /// </summary>
    /// <param name="mappings">The mappings</param>
    /// <param name="userEnd">End of the user run</param>
    /// <param name="overflowEnd">End of the overflow run</param>
    /// <param name="hasUser">If there are user mappings</param>
    /// <param name="skewTables">Skew tables the mappings can name; a mapping naming another one is invalid</param>
    /// <param name="pieceTables">
    ///     Piece tables the mappings with <see cref="FloppyMappingFlags.Pieces" /> can name; such a mapping naming
    ///     another one, or one it does not fit, is invalid
    /// </param>
    /// <returns><c>true</c> if the set is valid</returns>
    public static bool ValidateMappings(IReadOnlyList<FloppyMapping> mappings, out ulong userEnd, out ulong overflowEnd,
                                        out bool hasUser, IReadOnlyDictionary<byte, ushort[]> skewTables = null,
                                        IReadOnlyDictionary<byte, FloppyPiece[]> pieceTables = null)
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
            bool stream = (m.Flags & FloppyMappingFlags.Stream) != 0;
            bool pieces = (m.Flags & FloppyMappingFlags.Pieces) != 0;

            // A stream sector can be of 32 KiB, size code 8, as 2MGUI's on extra density disks
            if(m.SizeCode > (stream ? 8 : 7)) return false;

            if((m.Flags & ~(FloppyMappingFlags.AnyIdCylinder | FloppyMappingFlags.AnyIdHead |
                            FloppyMappingFlags.DoubleStep    | FloppyMappingFlags.Pieces    |
                            FloppyMappingFlags.Stream        | FloppyMappingFlags.IdCylinderFromOne |
                            FloppyMappingFlags.IdCylinderIsTrack | FloppyMappingFlags.NoIdFields)) !=
               0)
                return false;

            // The sectors of a NoIdFields mapping have no ID to check, nor pieces or a stream: it can only be double
            // stepped
            if((m.Flags & FloppyMappingFlags.NoIdFields) != 0 &&
               (m.Flags & ~(FloppyMappingFlags.NoIdFields | FloppyMappingFlags.DoubleStep)) != 0)
                return false;

            // A Stream mapping takes from each track's stream sector, one sector ID, at least a byte and at most all of
            // it, in cylinder order; its skew table is its stream's number
            if(stream &&
               (pieces                                 ||
                m.Order != FloppyTrackOrder.Interleaved ||
                m.SectorsPerTrack != 1                 ||
                m.SkewTable       == 0                 ||
                m.StreamBytes     == 0                 ||
                m.StreamBytes > 128u << m.SizeCode))
                return false;

            if(!stream && m.StreamBytes != 0) return false;

            // Double stepped, the last track is on the step of the first
            if((m.Flags & FloppyMappingFlags.DoubleStep) != 0 && (m.LastCylinder - m.FirstCylinder) % 2 != 0)
                return false;

            if(m.FirstLba > ulong.MaxValue - (stream ? StreamMappingBytes(m) : MappingSectors(m))) return false;

            // A piece table must exist and fit the mapping
            if(pieces && !PiecesFit(m, pieceTables)) return false;

            // The zones of a stream: same region, first address, logical sector size and heads, cylinders apart, and
            // at least one logical sector in all
            if(stream)
            {
                FloppyMapping[] members = StreamMembers(mappings, m.SkewTable);

                if(StreamAddresses(members) == 0) return false;

                for(int z = 1; z < members.Length; z++)
                {
                    if(members[z].Region     != members[0].Region     ||
                       members[z].FirstLba   != members[0].FirstLba   ||
                       members[z].SectorSize != members[0].SectorSize ||
                       members[z].FirstHead  != members[0].FirstHead  ||
                       members[z].LastHead   != members[0].LastHead   ||
                       members[z - 1].LastCylinder >= members[z].FirstCylinder)
                        return false;
                }
            }

            // A skew table must exist, have a position for every sector of the mapping, and its last ID fit in 16 bits
            if(!pieces           &&
               !stream           &&
               m.SkewTable != 0 &&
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

            // The zones of a stream after its first add no addresses: the first holds the stream's
            while(true)
            {
                FloppyMapping[] next = mappings.Where(m => m.Region == region && m.FirstLba == end &&
                                                           MappingAddresses(mappings, m) > 0).
                                                ToArray();

                if(next.Length > 1) return false;
                if(next.Length == 0) break;

                end += MappingAddresses(mappings, next[0]);
                reached++;
            }

            int inRegion = mappings.Count(m => m.Region == region && MappingAddresses(mappings, m) > 0);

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
        mapping.SkewTable != 0                                                                       &&
        (mapping.Flags & (FloppyMappingFlags.Pieces | FloppyMappingFlags.Stream)) == 0              &&
        skewTables != null && skewTables.TryGetValue(mapping.SkewTable, out ushort[] skew)
            ? skew.Length
            : mapping.SectorsPerTrack;

    /// <summary>The mappings of a byte stream, its zones, in stream order: by their first cylinder</summary>
    /// <param name="mappings">Every mapping</param>
    /// <param name="number">Number of the stream</param>
    /// <returns>The mappings with <see cref="FloppyMappingFlags.Stream" /> of that number</returns>
    public static FloppyMapping[] StreamMembers(IReadOnlyList<FloppyMapping> mappings, byte number) =>
        mappings.Where(m => (m.Flags & FloppyMappingFlags.Stream) != 0 && m.SkewTable == number).
                 OrderBy(static m => m.FirstCylinder).
                 ToArray();

    /// <summary>Bytes of its stream a mapping with <see cref="FloppyMappingFlags.Stream" /> holds</summary>
    /// <param name="mapping">Mapping</param>
    /// <returns>Its stream bytes of every track it covers</returns>
    public static ulong StreamMappingBytes(FloppyMapping mapping) =>
        MappingCylinders(mapping) * (ulong)(mapping.LastHead - mapping.FirstHead + 1) * mapping.StreamBytes;

    /// <summary>Addresses of a byte stream: its whole logical sectors; a last partial one has none</summary>
    /// <param name="members">The stream's mappings, in stream order</param>
    /// <returns>Number of addresses</returns>
    public static ulong StreamAddresses(IReadOnlyList<FloppyMapping> members)
    {
        if(members is not { Count: > 0 } || members[0].SectorSize == 0) return 0;

        ulong bytes = 0;

        foreach(FloppyMapping member in members) bytes += StreamMappingBytes(member);

        return bytes / members[0].SectorSize;
    }

    /// <summary>
    ///     Addresses a mapping adds to its region's run: those of its stream for the first mapping of a stream, none
    ///     for the other zones of it, and <see cref="MappingSectors" /> for any other mapping
    /// </summary>
    /// <param name="mappings">Every mapping</param>
    /// <param name="mapping">The mapping</param>
    /// <returns>Number of addresses</returns>
    public static ulong MappingAddresses(IReadOnlyList<FloppyMapping> mappings, FloppyMapping mapping)
    {
        if((mapping.Flags & FloppyMappingFlags.Stream) == 0) return MappingSectors(mapping);

        FloppyMapping[] members = StreamMembers(mappings, mapping.SkewTable);

        return members.Length > 0 && members[0].Equals(mapping) ? StreamAddresses(members) : 0;
    }

    /// <summary>
    ///     Infers address mappings from the records of the tracks' sectors, with <see cref="FloppyMappingInference" />,
    ///     without their data
    /// </summary>
    /// <param name="tracks">Every track and its sectors in physical order</param>
    /// <param name="skewTables">The skew tables the mappings name</param>
    /// <param name="pieceTables">The piece tables the mappings name</param>
    /// <returns>The mappings</returns>
    public static FloppyMapping[] InferMappings(IReadOnlyList<(FloppyTrackInfo track, FloppySectorInfo[] sectors)> tracks,
                                                out IReadOnlyDictionary<byte, ushort[]> skewTables,
                                                out IReadOnlyDictionary<byte, FloppyPiece[]> pieceTables) =>
        FloppyMappingInference.Infer(tracks.Select(static t => (t.track, t.sectors, (byte[][])null)).ToList(),
                                     out skewTables, out pieceTables);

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

        // A logical sector of a byte stream is in the stream sector holding its first byte
        if(twinIndex == 0 && StreamLocation(sectorAddress, out FloppyMapping[] members, out ulong logical))
        {
            if(!StreamByte(members, logical * members[0].SectorSize, out FloppyMapping zone, out ushort streamTrack,
                           out uint streamHead, out _) ||
               !_tracks.TryGetValue((streamHead, streamTrack, 0), out TrackEntry streamEntry) ||
               StreamSlot(zone, streamEntry) is not { } streamSlot)
                return ErrorNumber.SectorNotFound;

            head  = streamHead;
            track = streamTrack;
            slot  = (uint)streamSlot;

            return ErrorNumber.NoError;
        }

        // A logical sector of a piece is in the physical sector holding it, or in the one its alias reads; an absent
        // one is in none
        switch(ResolvePiece(sectorAddress, out ulong holder, out _, out _, out _))
        {
            case PieceHolding.Absent:
                return ErrorNumber.SectorNotFound;
            case PieceHolding.Held:
                if(twinIndex != 0) return ErrorNumber.SectorNotFound;

                sectorAddress = holder;

                break;
        }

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

        if(!negative && sectorAddress < UserSectors + OverflowSectors)
        {
            if(StreamLocation(sectorAddress, out FloppyMapping[] members, out ulong logical))
                return ReadStream(members, logical, twin, out buffer, out sectorStatus);

            PieceHolding holding = ResolvePiece(sectorAddress, out ulong holder, out int index, out uint size, out _);

            if(holding != PieceHolding.None)
                return ReadPiece(holding, holder, index, size, twin, out buffer, out sectorStatus);
        }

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

    /// <summary>
    ///     Reads a logical sector of a Pieces mapping: its part of the data of the physical sector holding it, the same
    ///     in long form, with that sector's status; zeros not dumped if no physical sector holds it or it was not read
    /// </summary>
    ErrorNumber ReadPiece(PieceHolding holding, ulong holder, int index, uint size, uint twin, out byte[] buffer,
                          out SectorStatus sectorStatus)
    {
        buffer       = null;
        sectorStatus = SectorStatus.NotDumped;

        // Logical sectors have no twins
        if(twin != 0) return ErrorNumber.OutOfRange;

        buffer = new byte[size];

        if(holding != PieceHolding.Held                                         ||
           !_byAddress.TryGetValue(holder, out List<SectorEntry> instances) ||
           instances[0].Data == null)
            return ErrorNumber.NoError;

        SectorEntry sector = instances[0];
        long        offset = (long)index * size;

        // Data shorter than the sector does not reach the logical sector
        if(offset >= sector.Data.Length) return ErrorNumber.NoError;

        Array.Copy(sector.Data, offset, buffer, 0, Math.Min(size, sector.Data.Length - offset));

        sectorStatus = sector.Info.Status;

        return ErrorNumber.NoError;
    }

    /// <summary>Finds the byte stream an address is a logical sector of</summary>
    /// <param name="sectorAddress">Address, overflow ones after the user sectors</param>
    /// <param name="members">The stream's mappings, in stream order</param>
    /// <param name="logical">Logical sector of the stream the address is</param>
    /// <returns><c>true</c> if a stream has the address</returns>
    bool StreamLocation(ulong sectorAddress, out FloppyMapping[] members, out ulong logical)
    {
        members = null;
        logical = 0;

        bool  overflow = sectorAddress >= UserSectors;
        ulong relative = overflow ? sectorAddress - UserSectors : sectorAddress;

        foreach(FloppyMapping mapping in _mappings)
        {
            if((mapping.Flags & FloppyMappingFlags.Stream) == 0          ||
               mapping.Region == FloppyMappingRegion.Overflow != overflow ||
               relative < mapping.FirstLba)
                continue;

            FloppyMapping[] zones = StreamMembers(_mappings, mapping.SkewTable);

            // Each stream once, through its first zone
            if(!zones[0].Equals(mapping) || relative - mapping.FirstLba >= StreamAddresses(zones)) continue;

            members = zones;
            logical = relative - mapping.FirstLba;

            return true;
        }

        return false;
    }

    /// <summary>
    ///     The zone, physical track and head of a byte of a stream, and its offset in that track's stream sector
    /// </summary>
    static bool StreamByte(FloppyMapping[] members, ulong streamByte, out FloppyMapping zone, out ushort track,
                           out uint head, out uint offset)
    {
        zone   = default(FloppyMapping);
        track  = 0;
        head   = 0;
        offset = 0;

        foreach(FloppyMapping mapping in members)
        {
            ulong bytes = StreamMappingBytes(mapping);

            if(streamByte >= bytes)
            {
                streamByte -= bytes;

                continue;
            }

            ulong heads = (ulong)(mapping.LastHead - mapping.FirstHead + 1);
            ulong index = streamByte / mapping.StreamBytes;

            zone   = mapping;
            track  = (ushort)(mapping.FirstCylinder + index / heads * MappingStep(mapping));
            head   = (uint)(mapping.FirstHead + index % heads);
            offset = (uint)(streamByte % mapping.StreamBytes);

            return true;
        }

        return false;
    }

    /// <summary>
    ///     Slot of the stream sector of a track a stream mapping covers: the first in physical order with ID and data
    ///     fields whose ID has the mapping's sector ID and size code, and its cylinder and head unless the mapping does
    ///     not check them
    /// </summary>
    static int? StreamSlot(FloppyMapping mapping, TrackEntry entry)
    {
        for(int i = 0; i < entry.Sectors.Count; i++)
        {
            FloppySectorInfo info = entry.Sectors[i].Info;

            if((info.Flags & (FloppySectorFlags.NoIdField | FloppySectorFlags.NoDataField)) != 0) continue;
            if(info.IdSector != mapping.FirstSectorId || info.IdSizeCode != mapping.SizeCode) continue;

            if((mapping.Flags & FloppyMappingFlags.AnyIdCylinder) == 0 &&
               info.IdCylinder != MappingIdCylinder(mapping, entry.Info.Track, entry.Info.Head))
                continue;

            if((mapping.Flags & FloppyMappingFlags.AnyIdHead) == 0 && info.IdHead != entry.Info.Head) continue;

            return i;
        }

        return null;
    }

    /// <summary>
    ///     Reads a logical sector of a byte stream from the stream sectors of the tracks it crosses: zeros not dumped
    ///     if any of them is missing, not dumped, or shorter than the bytes the stream takes from it; otherwise with
    ///     their status when they all have the same one, or errored when they differ, as libaaruformat does. Its long
    ///     form is its data.
    /// </summary>
    ErrorNumber ReadStream(FloppyMapping[] members, ulong logical, uint twin, out byte[] buffer,
                           out SectorStatus sectorStatus)
    {
        buffer       = null;
        sectorStatus = SectorStatus.NotDumped;

        // Logical sectors have no twins
        if(twin != 0) return ErrorNumber.OutOfRange;

        uint         size       = members[0].SectorSize;
        byte[]       data       = new byte[size];
        ulong        streamByte = logical * size;
        uint         done       = 0;
        SectorStatus first      = SectorStatus.NotDumped;
        bool         differ     = false;

        buffer = new byte[size];

        while(done < size)
        {
            if(!StreamByte(members, streamByte, out FloppyMapping zone, out ushort track, out uint head,
                           out uint offset) ||
               !_tracks.TryGetValue((head, track, 0), out TrackEntry entry) ||
               StreamSlot(zone, entry) is not { } slot)
                return ErrorNumber.NoError;

            SectorEntry sector = entry.Sectors[slot];
            uint        chunk  = Math.Min(size - done, zone.StreamBytes - offset);

            if(sector.Data                == null                   ||
               sector.Info.Status         == SectorStatus.NotDumped ||
               sector.Data.Length < offset + chunk)
                return ErrorNumber.NoError;

            Array.Copy(sector.Data, offset, data, done, chunk);

            if(done == 0)
                first = sector.Info.Status;
            else if(sector.Info.Status != first) differ = true;

            done       += chunk;
            streamByte += chunk;
        }

        buffer       = data;
        sectorStatus = differ ? SectorStatus.Errored : first;

        return ErrorNumber.NoError;
    }

    /// <summary>
    ///     Finds which physical sector holds an address of a mapping with <see cref="FloppyMappingFlags.Pieces" />,
    ///     following an alias to the position it reads
    /// </summary>
    /// <param name="sectorAddress">Address, overflow ones after the user sectors</param>
    /// <param name="holder">Address of the physical sector holding it, the first of its logical sectors</param>
    /// <param name="index">Logical sector of the physical sector's data it is, its skipped ones included</param>
    /// <param name="size">Bytes of the logical sector</param>
    /// <param name="alias">If the address is of an alias piece</param>
    /// <returns>If no Pieces mapping gives the address, if no piece covers it, or the piece holding it</returns>
    PieceHolding ResolvePiece(ulong sectorAddress, out ulong holder, out int index, out uint size, out bool alias)
    {
        holder = 0;
        index  = 0;
        size   = 0;
        alias  = false;

        bool  overflow = sectorAddress >= UserSectors;
        ulong relative = overflow ? sectorAddress - UserSectors : sectorAddress;

        foreach(FloppyMapping mapping in _mappings)
        {
            if((mapping.Flags & FloppyMappingFlags.Pieces) == 0          ||
               mapping.Region == FloppyMappingRegion.Overflow != overflow ||
               relative < mapping.FirstLba                               ||
               relative >= mapping.FirstLba + MappingSectors(mapping))
                continue;

            size = mapping.SectorSize;

            if(!_pieceTables.TryGetValue(mapping.SkewTable, out FloppyPiece[] pieces)) return PieceHolding.Absent;

            ulong positions     = PiecePositions(mapping);
            ulong cylinderStart = sectorAddress - (relative - mapping.FirstLba) % positions;
            var   position      = (int)((relative - mapping.FirstLba) % positions);
            FloppyPiece? piece  = PieceAt(pieces, position);

            if(piece is { Kind: FloppyPieceKind.Alias })
            {
                alias    = true;
                position = piece.Value.Source + position - piece.Value.FirstPosition;
                piece    = PieceAt(pieces, position);
            }

            if(piece is not { Kind: FloppyPieceKind.Sector }) return PieceHolding.Absent;

            holder = cylinderStart + piece.Value.FirstPosition;
            index  = piece.Value.Skip + position - piece.Value.FirstPosition;

            return PieceHolding.Held;
        }

        return PieceHolding.None;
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

        // A logical sector of a byte stream has no physical sector of its own
        if(StreamLocation(sectorAddress, out _, out _)) return ErrorNumber.NoError;

        // A logical sector of a piece is one, if a physical sector holds it; an alias or an absent one is none
        switch(ResolvePiece(sectorAddress, out ulong holder, out _, out _, out bool alias))
        {
            case PieceHolding.Absent:
                return ErrorNumber.NoError;
            case PieceHolding.Held:
                if(!alias && _byAddress.ContainsKey(holder)) count = 1;

                return ErrorNumber.NoError;
        }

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

    /// <summary>What holds an address</summary>
    enum PieceHolding
    {
        /// <summary>No mapping with pieces gives it</summary>
        None,
        /// <summary>A mapping with pieces gives it, but no physical sector holds it</summary>
        Absent,
        /// <summary>A physical sector holds it</summary>
        Held
    }

    struct TrackEntry
    {
        public FloppyTrackInfo   Info;
        public List<SectorEntry> Sectors;
    }

#endregion
}