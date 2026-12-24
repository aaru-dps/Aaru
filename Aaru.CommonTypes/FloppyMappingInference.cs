// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FloppyMappingInference.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disc image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Infers the address mappings of a floppy from its tracks.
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
///     Infers the address mappings of a floppy from its tracks, their sectors' records and, where it has them, their
///     data, with the rules of the floppy track layout design (§7.4), so every plugin, converter and dumper agrees
/// </summary>
public static class FloppyMappingInference
{
    /// <summary>Most cylinders a disk can be imaged without, at its end, for its known layout to be inferred</summary>
    const int MAX_MISSING_CYLINDERS = 2;

    /// <summary>Most cylinders a disk is formatted with past a known geometry, as fdformat does up to 84 of 80</summary>
    const int MAX_OVERFORMATTED_CYLINDERS = 4;

    /// <summary>Infers the mappings of a floppy</summary>
    /// <param name="tracks">Every track, its sectors in physical order and their data (<c>null</c> if unknown)</param>
    /// <param name="skewTables">The skew tables the mappings name</param>
    /// <param name="pieceTables">The piece tables the mappings name</param>
    /// <returns>The mappings; none if the tracks give none, or more than 255 mappings or skew tables</returns>
    public static FloppyMapping[] Infer(IReadOnlyList<(FloppyTrackInfo track, FloppySectorInfo[] sectors, byte[][] data)>
                                            tracks, out IReadOnlyDictionary<byte, ushort[]> skewTables,
                                        out IReadOnlyDictionary<byte, FloppyPiece[]> pieceTables) =>
        Infer(tracks, true, out skewTables, out pieceTables);

    /// <summary>Infers the mappings of a floppy</summary>
    /// <param name="tracks">Every track, its sectors in physical order and their data (<c>null</c> if unknown)</param>
    /// <param name="asRecorded">
    ///     <c>false</c> when the IDs were rewritten from logical track numbers, so the sides of an Emulator II disk do
    ///     not look like an Emulator I's repeated side
    /// </param>
    /// <param name="skewTables">The skew tables the mappings name</param>
    /// <param name="pieceTables">The piece tables the mappings name</param>
    /// <returns>The mappings</returns>
    static FloppyMapping[] Infer(
        IReadOnlyList<(FloppyTrackInfo track, FloppySectorInfo[] sectors, byte[][] data)> tracks,
                                 bool asRecorded, out IReadOnlyDictionary<byte, ushort[]> skewTables,
                                 out IReadOnlyDictionary<byte, FloppyPiece[]> pieceTables)
    {
        // A disk recorded on every other track: its mappings are those of its own cylinders, double stepped
        if(DoubleStepped(tracks))
        {
            List<(FloppyTrackInfo track, FloppySectorInfo[] sectors, byte[][] data)> cylinders = [];

            foreach((FloppyTrackInfo track, FloppySectorInfo[] sectors, byte[][] data) in tracks)
            {
                if(track.SubTrack != 0 || track.Track % 2 != 0) continue;

                FloppyTrackInfo cylinder = track;
                cylinder.Track = (ushort)(track.Track / 2);
                cylinders.Add((cylinder, sectors, data));
            }

            FloppyMapping[] stepped = Infer(cylinders, asRecorded, out skewTables, out pieceTables);

            for(int i = 0; i < stepped.Length; i++)
            {
                stepped[i].FirstCylinder =  (ushort)(stepped[i].FirstCylinder * 2);
                stepped[i].LastCylinder  =  (ushort)(stepped[i].LastCylinder  * 2);
                stepped[i].Flags         |= FloppyMappingFlags.DoubleStep;
            }

            return stepped;
        }

        // An E-mu Emulator I disk read on both sides: its second side repeats the first, and only the first is the
        // disk's
        if(asRecorded && EmulatorISecondSide(tracks))
            return Infer(tracks.Where(static t => t.track.Head == 0).ToList(), false, out skewTables, out pieceTables);

        // A disk whose IDs give the logical track number, 2 × cylinder + head, as an E-mu Emulator II's: its mappings
        // are those of its IDs read as cylinders, with the flag. Sectors whose ID cylinder is anything else are left
        // out
        if(LogicalTracks(tracks))
        {
            List<(FloppyTrackInfo track, FloppySectorInfo[] sectors, byte[][] data)> cylinders = [];

            foreach((FloppyTrackInfo track, FloppySectorInfo[] sectors, byte[][] data) in tracks)
            {
                cylinders.Add((track, sectors.Select(s => (s.Flags & FloppySectorFlags.NoIdField) != 0
                                                              ? s
                                                              : s with
                                                              {
                                                                  IdCylinder =
                                                                      s.IdCylinder == track.Track * 2 + track.Head
                                                                          ? track.Track
                                                                          : ushort.MaxValue
                                                              }).
                                              ToArray(), data));
            }

            FloppyMapping[] logical = Infer(cylinders, false, out skewTables, out pieceTables);

            for(int i = 0; i < logical.Length; i++) logical[i].Flags |= FloppyMappingFlags.IdCylinderIsTrack;

            return logical;
        }

        var tables = new Dictionary<byte, ushort[]>();
        skewTables = tables;

        // Formats whose logical disk is not one sector per address, known by their boot sector
        if(FloppyKnownFormats.TryInfer(tracks, out FloppyMapping[] known, out Dictionary<byte, FloppyPiece[]> pieces))
        {
            pieceTables = pieces;

            return known;
        }

        var inferredPieces = new Dictionary<byte, FloppyPiece[]>();
        pieceTables = inferredPieces;

        int offset = CylinderOffset(tracks);

        Dictionary<(ushort cylinder, byte head), TrackCandidates> candidates = Candidates(tracks, offset);

        HashSet<(ushort cylinder, byte head)> otherHead = HeadNumbering(candidates);

        Dictionary<(ushort cylinder, byte head), Signature> signatures = new();

        foreach(KeyValuePair<(ushort cylinder, byte head), TrackCandidates> track in candidates)
        {
            Signature signature = SignatureOf(track.Value.Usable);

            if(signature != null) signatures[track.Key] = signature;
        }

        // Disks with no ID fields, as Arburg's, are mapped by their physical tracks
        if(signatures.Count == 0) return NoIdMappings(tracks);

        byte heads = (byte)(signatures.Keys.Max(static k => k.head) + 1);

        // Sides numbered apart, as a Kaypro 4's: one mapping, each side's sectors after the other's
        if(heads == 2 && otherHead.Count == 0 && SidesApart(signatures, offset, out FloppyPiece[] apart) is { } sides)
        {
            inferredPieces[1] = apart;

            return [sides];
        }

        List<Zone> zones = Zones(signatures, heads);

        // Rule 5: the cylinders of the first zone's geometry
        var    geometryFound = false;
        ushort splitCylinder = 0;

        if(zones.Count > 0 && zones[0].First == offset && zones[0].FirstHead == 0 && zones[0].LastHead == heads - 1)
        {
            Zone zone      = zones[0];
            int  cylinders = zone.Last - offset + 1;
            int  geometry  = GeometryCylinders(zone, heads, cylinders, BootSector(candidates, offset));

            if(geometry > 0)
            {
                geometryFound = true;

                // Cylinders the image lacks extend the zone, unless another zone spans them with the same sector IDs
                if(geometry > cylinders &&
                   zones.Skip(1).
                         All(z => z.Last  <  offset + cylinders ||
                                  z.First >= offset + geometry  ||
                                  !IdsOverlap(z.Signature, zone.Signature)))
                    zones[0] = zone with
                    {
                        Last = (ushort)(offset + geometry - 1)
                    };
                else if(geometry < cylinders) splitCylinder = (ushort)(offset + geometry);
            }
        }

        // Rule 6: the mappings
        List<FloppyMapping> mappings = [];
        var  tableKeys = new Dictionary<string, byte>();
        var  tooMany   = false;
        var  userLba   = 0UL;
        var  overLba   = 0UL;

        byte TableOf(Signature signature)
        {
            if(signature.Skew == null) return 0;

            if(tableKeys.TryGetValue(signature.Skew, out byte number)) return number;

            if(tableKeys.Count == 255)
            {
                tooMany = true;

                return 0;
            }

            number                    = (byte)(tableKeys.Count + 1);
            tableKeys[signature.Skew] = number;
            tables[number]            = signature.Skew.Split(',').Select(ushort.Parse).ToArray();

            return number;
        }

        void Add(FloppyMappingRegion region, ushort first, ushort last, Zone zone)
        {
            FloppyMapping mapping = new()
            {
                FirstLba        = region == FloppyMappingRegion.User ? userLba : overLba,
                Region          = region,
                FirstCylinder   = first,
                LastCylinder    = last,
                FirstHead       = zone.FirstHead,
                LastHead        = zone.LastHead,
                SectorsPerTrack = zone.Signature.Count,
                FirstSectorId   = zone.Signature.FirstId,
                SectorSize      = zone.Signature.SectorSize,
                SizeCode        = Math.Min(zone.Signature.SizeCode, (byte)7),
                Order           = FloppyTrackOrder.Interleaved,
                SkewTable       = TableOf(zone.Signature),
                Flags = (otherHead.Any(t => t.cylinder >= first          &&
                                            t.cylinder <= last           &&
                                            t.head     >= zone.FirstHead &&
                                            t.head     <= zone.LastHead)
                             ? FloppyMappingFlags.AnyIdHead
                             : FloppyMappingFlags.None) |
                        CylinderFlags(offset)
            };

            mappings.Add(mapping);

            if(region == FloppyMappingRegion.User)
                userLba += FloppyLayout.MappingSectors(mapping);
            else
                overLba += FloppyLayout.MappingSectors(mapping);
        }

        for(int z = 0; z < zones.Count; z++)
        {
            Zone zone = zones[z];

            if(z == 0 && splitCylinder > 0)
            {
                Add(FloppyMappingRegion.User,     zone.First,    (ushort)(splitCylinder - 1), zone);
                Add(FloppyMappingRegion.Overflow, splitCylinder, zone.Last,                   zone);

                continue;
            }

            Add(z > 0 && geometryFound ? FloppyMappingRegion.Overflow : FloppyMappingRegion.User, zone.First, zone.Last,
                zone);
        }

        if(mappings.Count <= 255 && !tooMany) return mappings.ToArray();

        tables.Clear();

        return [];
    }

    /// <summary>
    ///     Mappings of a disk whose sectors have no ID fields, as Arburg's, one block a track: each track's sectors
    ///     with no ID field and a data field, numbered in physical order, their cylinder and head the physical ones.
    ///     Each head is mapped after the other, as runs of cylinders whose tracks have as many such sectors of the same
    ///     size (a track without any does not break a run); heads with one run each, the same, share one mapping
    /// </summary>
    /// <param name="tracks">Every track, its sectors in physical order and their data (<c>null</c> if unknown)</param>
    /// <returns>The mappings; none if no track has sectors with no ID field, or more than 255 mappings</returns>
    static FloppyMapping[] NoIdMappings(
        IReadOnlyList<(FloppyTrackInfo track, FloppySectorInfo[] sectors, byte[][] data)> tracks)
    {
        // Sectors, size and size code of the sectors with no ID field of each track
        Dictionary<(ushort cylinder, byte head), (ushort count, uint size, byte sizeCode)> signatures = new();

        foreach((FloppyTrackInfo track, FloppySectorInfo[] sectors, byte[][] data) in tracks)
        {
            if(track.SubTrack != 0 || track.Head > byte.MaxValue) continue;

            (FloppySectorInfo info, uint length)[] noId = sectors.
                                                          Select((info, i) => (info,
                                                                     length: data != null &&
                                                                             i < data.Length &&
                                                                             data[i] != null
                                                                                 ? (uint)data[i].Length
                                                                                 : info.Length)).
                                                          Where(static s =>
                                                                    (s.info.Flags & (FloppySectorFlags.NoIdField |
                                                                         FloppySectorFlags.NoDataField)) ==
                                                                    FloppySectorFlags.NoIdField).
                                                          ToArray();

            if(noId.Length == 0 || noId.Length > ushort.MaxValue) continue;

            uint size = noId.Select(static s => s.length).
                             Where(static l => l > 0).
                             GroupBy(static l => l).
                             OrderByDescending(static g => g.Count()).
                             Select(static g => g.Key).
                             FirstOrDefault();

            if(size == 0) continue;

            byte sizeCode = noId.GroupBy(static s => s.info.IdSizeCode).
                                 OrderByDescending(static g => g.Count()).
                                 First().
                                 Key;

            signatures[(track.Track, (byte)track.Head)] = ((ushort)noId.Length, size, Math.Min(sizeCode, (byte)7));
        }

        if(signatures.Count == 0) return [];

        // Runs of cylinders of each head with the same signature
        List<List<(ushort first, ushort last, (ushort count, uint size, byte sizeCode) signature)>> heads = [];

        foreach(IGrouping<byte, KeyValuePair<(ushort cylinder, byte head), (ushort count, uint size, byte sizeCode)>>
                    head in signatures.GroupBy(static s => s.Key.head).OrderBy(static g => g.Key))
        {
            List<(ushort first, ushort last, (ushort count, uint size, byte sizeCode) signature)> runs = [];

            foreach(KeyValuePair<(ushort cylinder, byte head), (ushort count, uint size, byte sizeCode)> track in head.
                        OrderBy(static t => t.Key.cylinder))
            {
                if(runs.Count > 0 && runs[^1].signature == track.Value)
                    runs[^1] = (runs[^1].first, track.Key.cylinder, track.Value);
                else
                    runs.Add((track.Key.cylinder, track.Key.cylinder, track.Value));
            }

            heads.Add(runs);
        }

        byte[] headNumbers = signatures.Keys.Select(static k => k.head).Distinct().Order().ToArray();
        List<FloppyMapping> mappings = [];
        ulong lba = 0UL;

        void Add(ushort first, ushort last, byte firstHead, byte lastHead,
                 (ushort count, uint size, byte sizeCode) signature)
        {
            FloppyMapping mapping = new()
            {
                FirstLba        = lba,
                Region          = FloppyMappingRegion.User,
                FirstCylinder   = first,
                LastCylinder    = last,
                FirstHead       = firstHead,
                LastHead        = lastHead,
                SectorsPerTrack = signature.count,
                FirstSectorId   = 1,
                SectorSize      = signature.size,
                SizeCode        = signature.sizeCode,
                Order = firstHead == lastHead
                            ? FloppyTrackOrder.Interleaved
                            : FloppyTrackOrder.SidesSequential,
                Flags           = FloppyMappingFlags.NoIdFields
            };

            mappings.Add(mapping);
            lba += FloppyLayout.MappingSectors(mapping);
        }

        // Consecutive heads with the same single run share a mapping, each head after the other
        if(heads.All(static h => h.Count == 1)                           &&
           heads.All(h => h[0] == heads[0][0])                          &&
           headNumbers[^1] - headNumbers[0] == headNumbers.Length - 1)
            Add(heads[0][0].first, heads[0][0].last, headNumbers[0], headNumbers[^1], heads[0][0].signature);
        else
        {
            for(int h = 0; h < heads.Count; h++)
            {
                foreach((ushort first, ushort last, (ushort count, uint size, byte sizeCode) signature) in heads[h])
                    Add(first, last, headNumbers[h], headNumbers[h], signature);
            }
        }

        return mappings.Count <= 255 ? mappings.ToArray() : [];
    }

    /// <summary>
    ///     Geometry a FAT filesystem in the first sector of track 0 says the disk has: its BIOS parameter block, if it
    ///     is one, gives the sectors per track, the heads, the sector size and the total sectors.
    /// </summary>
    /// <param name="data">The first sector</param>
    /// <returns>The geometry, or <c>null</c> if there is no BIOS parameter block</returns>
    public static (byte heads, ushort sectorsPerTrack, uint sectorSize, ushort cylinders)? FatGeometry(byte[] data)
    {
        if(data is not { Length: >= 512 } || data[0] != 0xEB && data[0] != 0xE9) return null;

        var  bytesPerSector = BitConverter.ToUInt16(data, 11);
        byte media          = data[21];
        var  spt            = BitConverter.ToUInt16(data, 24);
        var  heads          = BitConverter.ToUInt16(data, 26);
        uint total          = BitConverter.ToUInt16(data, 19);

        if(total == 0) total = BitConverter.ToUInt32(data, 32);

        if(bytesPerSector != data.Length || media < 0xF0 || spt == 0 || heads is 0 or > 2 || total == 0) return null;

        if(total % (uint)(spt * heads) != 0 || total / (uint)(spt * heads) > ushort.MaxValue) return null;

        return ((byte)heads, spt, bytesPerSector, (ushort)(total / (uint)(spt * heads)));
    }

    /// <summary>
    ///     Whether the disk was recorded on every other track, as a 40-track disk read in an 80-track drive: more even
    ///     tracks past track 0 whose sectors mostly say half the track as their cylinder (or one more, on systems
    ///     that number their tracks from 1, as Commodore's) than tracks of any parity whose sectors say the track
    ///     itself, and at least two of them
    /// </summary>
    static bool DoubleStepped(IReadOnlyList<(FloppyTrackInfo track, FloppySectorInfo[] sectors, byte[][] data)> tracks)
    {
        var halves  = 0;
        var fromOne = 0;
        var evens   = 0;
        var sames   = 0;

        foreach((FloppyTrackInfo track, FloppySectorInfo[] sectors, byte[][] _) in tracks)
        {
            if(track.SubTrack != 0 || track.Track < 2) continue;

            int? cylinder = sectors.Where(static s => (s.Flags & FloppySectorFlags.NoIdField) == 0).
                                    GroupBy(static s => (int)s.IdCylinder).
                                    OrderByDescending(static g => g.Count()).
                                    Select(static g => (int?)g.Key).
                                    FirstOrDefault();

            if(cylinder is null) continue;

            if(track.Track % 2 == 0) evens++;

            if(cylinder == track.Track)
                sames++;
            else if(track.Track % 2 == 0 && cylinder == track.Track / 2)
                halves++;
            else if(track.Track % 2 == 0 && cylinder == track.Track / 2 + 1) fromOne++;
        }

        // Numbered from 1, a few tracks of a disk imaged a track or two off fit by chance: most even tracks must
        return halves >= 2 && halves > sames || fromOne >= 2 && fromOne > sames && fromOne * 2 > evens;
    }

    /// <summary>
    ///     Whether the disk is an E-mu Emulator I's whose second side repeats its first, as a single-sided disk read on
    ///     both sides gives: every track with sectors in E-mu's FM, and every track of head 1 with sectors has those of
    ///     the same cylinder of head 0, with the same ID cylinders and, where both are known, the same data. The
    ///     Emulator II numbers its sides apart, so its tracks never repeat
    /// </summary>
    static bool EmulatorISecondSide(
        IReadOnlyList<(FloppyTrackInfo track, FloppySectorInfo[] sectors, byte[][] data)> tracks)
    {
        // Tracks with no sectors, as the unformatted ones past the disk's, have no encoding
        if(!tracks.Any(static t => t.sectors.Length > 0) ||
           tracks.Any(static t => (t.sectors.Length > 0 && t.track.Encoding != FloppyEncoding.EmuFm) ||
                                  t.track.Head > 1))
            return false;

        Dictionary<ushort, (FloppyTrackInfo track, FloppySectorInfo[] sectors, byte[][] data)> firstSide =
            tracks.Where(static t => t.track.Head == 0 && t.track.SubTrack == 0).
                   GroupBy(static t => t.track.Track).
                   ToDictionary(static g => g.Key, static g => g.First());

        int repeats = 0;

        foreach((FloppyTrackInfo track, FloppySectorInfo[] sectors, byte[][] data) in tracks)
        {
            if(track.Head != 1 || sectors.Length == 0) continue;

            if(track.SubTrack != 0 ||
               !firstSide.TryGetValue(track.Track,
                                      out (FloppyTrackInfo track, FloppySectorInfo[] sectors, byte[][] data) first) ||
               first.sectors.Length != sectors.Length)
                return false;

            for(int i = 0; i < sectors.Length; i++)
            {
                if(sectors[i].IdCylinder != first.sectors[i].IdCylinder) return false;

                byte[] mine  = data  != null && i < data.Length ? data[i] : null;
                byte[] other = first.data != null && i < first.data.Length ? first.data[i] : null;

                if(mine != null && other != null && !mine.AsSpan().SequenceEqual(other)) return false;
            }

            repeats++;
        }

        return repeats > 0;
    }

    /// <summary>
    ///     Whether the IDs of the disk give the logical track number, 2 × cylinder + head, as an E-mu Emulator II's or
    ///     SP-1200's: most tracks, past track 0 of head 0, whose sectors mostly say so, and at least two of them. An
    ///     Emulator I disk, whose IDs give the cylinder, is not
    /// </summary>
    static bool LogicalTracks(IReadOnlyList<(FloppyTrackInfo track, FloppySectorInfo[] sectors, byte[][] data)> tracks)
    {
        int logical = 0;
        int counted = 0;

        foreach((FloppyTrackInfo track, FloppySectorInfo[] sectors, byte[][] _) in tracks)
        {
            if(track.SubTrack != 0 || track.Track == 0 && track.Head == 0) continue;

            int? cylinder = sectors.Where(static s => (s.Flags & FloppySectorFlags.NoIdField) == 0).
                                    GroupBy(static s => (int)s.IdCylinder).
                                    OrderByDescending(static g => g.Count()).
                                    Select(static g => (int?)g.Key).
                                    FirstOrDefault();

            if(cylinder is null) continue;

            counted++;

            if(cylinder == track.Track * 2 + track.Head) logical++;
        }

        return logical >= 2 && logical * 2 > counted;
    }

    /// <summary>How the mappings check the ID cylinder, from the cylinder offset of the tracks</summary>
    /// <param name="offset">Cylinders the tracks are past their IDs</param>
    /// <returns>
    ///     Not at all when the tracks are past their IDs, counted from 1 when one before them, else as recorded
    /// </returns>
    static FloppyMappingFlags CylinderFlags(int offset) => offset switch
    {
        > 0 => FloppyMappingFlags.AnyIdCylinder,
        -1  => FloppyMappingFlags.IdCylinderFromOne,
        _   => FloppyMappingFlags.None
    };

    /// <summary>
    ///     Rule 1: how many cylinders past their ID cylinder most tracks are, as a disk imaged on a drive whose track 0
    ///     was not the disk's gives; -1 when the IDs count the tracks from 1; 0 when most tracks are where their IDs
    ///     say
    /// </summary>
    static int CylinderOffset(IReadOnlyList<(FloppyTrackInfo track, FloppySectorInfo[] sectors, byte[][] data)> tracks)
    {
        int[] offsets = tracks.Where(static t => t.track.SubTrack == 0).
                               Select(static t => t.sectors.Where(static s => (s.Flags & FloppySectorFlags.NoIdField) == 0).
                                                    GroupBy(s => t.track.Track - s.IdCylinder).
                                                    OrderByDescending(static g => g.Count()).
                                                    Select(static g => (int?)g.Key).
                                                    FirstOrDefault()).
                               Where(static o => o.HasValue).
                               Select(static o => o.Value).
                               ToArray();

        if(offsets.Length == 0) return 0;

        IGrouping<int, int> common = offsets.GroupBy(static o => o).OrderByDescending(static g => g.Count()).First();

        // Systems that number their tracks from 1, as Commodore's, are one cylinder before their IDs
        return (common.Key > 0 || common.Key == -1) && common.Count() * 2 > offsets.Length ? common.Key : 0;
    }

    /// <summary>
    ///     Rule 1: the sectors of every track of subtrack 0 with a data field, an ID field and the track's cylinder,
    ///     less the cylinder offset
    /// </summary>
    static Dictionary<(ushort cylinder, byte head), TrackCandidates> Candidates(
        IReadOnlyList<(FloppyTrackInfo track, FloppySectorInfo[] sectors, byte[][] data)> tracks, int offset)
    {
        var candidates = new Dictionary<(ushort cylinder, byte head), TrackCandidates>();

        foreach((FloppyTrackInfo track, FloppySectorInfo[] sectors, byte[][] data) in tracks)
        {
            if(track.SubTrack != 0 || track.Head > byte.MaxValue) continue;

            var all = new List<Candidate>();

            for(int i = 0; i < sectors.Length; i++)
            {
                FloppySectorInfo info = sectors[i];

                if((info.Flags & (FloppySectorFlags.NoDataField | FloppySectorFlags.NoIdField)) != 0) continue;

                if(info.IdCylinder != track.Track - offset) continue;

                all.Add(new Candidate(info, data != null && i < data.Length ? data[i] : null));
            }

            if(all.Count == 0) continue;

            var head = (byte)track.Head;

            // An own-head track counts only its own-head sectors; an other-head one, all of them
            Candidate[] own = all.Where(c => c.Info.IdHead == head).ToArray();

            candidates[(track.Track, head)] = own.Length > 0
                                                  ? new TrackCandidates(own, null)
                                                  : all.All(c => c.Info.IdHead == all[0].Info.IdHead)
                                                      ? new TrackCandidates(all.ToArray(), all[0].Info.IdHead)
                                                      : new TrackCandidates([], null);
        }

        return candidates;
    }

    /// <summary>
    ///     Rule 2: the other-head tracks that count, the ones of a side that is not another head read again. The ones
    ///     of a side read again lose their candidates.
    /// </summary>
    static HashSet<(ushort cylinder, byte head)> HeadNumbering(
        Dictionary<(ushort cylinder, byte head), TrackCandidates> candidates)
    {
        var otherHead = new HashSet<(ushort cylinder, byte head)>();

        foreach(IGrouping<byte, KeyValuePair<(ushort cylinder, byte head), TrackCandidates>> side in candidates.
                    Where(static t => t.Value.OtherHead.HasValue).
                    GroupBy(static t => t.Key.head).
                    ToArray())
        {
            bool readAgain = side.All(t => candidates.TryGetValue((t.Key.cylinder, t.Value.OtherHead!.Value),
                                                                  out TrackCandidates other) &&
                                           other.OtherHead == null                           &&
                                           SameSectors(t.Value.Usable, other.Usable));

            foreach(KeyValuePair<(ushort cylinder, byte head), TrackCandidates> track in side)
            {
                if(readAgain)
                    candidates[track.Key] = new TrackCandidates([], null);
                else
                    otherHead.Add(track.Key);
            }
        }

        return otherHead;
    }

    static bool SameSectors(Candidate[] a, Candidate[] b) =>
        a.Length == b.Length &&
        a.All(x => b.Any(y => y.Info.IdSector == x.Info.IdSector &&
                              x.Data          != null            &&
                              y.Data          != null            &&
                              x.Data.AsSpan().SequenceEqual(y.Data)));

    /// <summary>
    ///     Rule 3: first sector ID, sectors, most common size code and data length, and a skew table if the IDs leave a
    ///     few gaps; <c>null</c> without candidates or with scattered IDs. Sectors whose ID is far past the others, by
    ///     more than twice the sectors of the track, are left out
    /// </summary>
    static Signature SignatureOf(Candidate[] usable)
    {
        if(usable.Length == 0) return null;

        ushort[] ids = usable.Select(static c => c.Info.IdSector).Distinct().Order().ToArray();

        // A sector whose ID is far past the others is not one of the format's: a mark some tools leave on every track,
        // or a copy protection. It is not part of the geometry, so it gets an overflow address
        while(ids.Length >= 3 && ids[^1] - ids[^2] > 2 * ids.Length)
        {
            ushort stray = ids[^1];

            ids    = ids[..^1];
            usable = usable.Where(c => c.Info.IdSector != stray).ToArray();
        }

        ushort first = ids[0];
        int      span  = ids[^1] - first + 1;
        string   skew  = null;

        if(ids.Length != span)
        {
            if(span > 2 * ids.Length) return null;

            ushort[] table = Enumerable.Repeat(FloppyLayout.SKEW_NO_SECTOR, span).ToArray();

            for(int i = 0; i < ids.Length; i++) table[ids[i] - first] = (ushort)i;

            skew = string.Join(",", table);
        }

        byte sizeCode = usable.GroupBy(static c => c.Info.IdSizeCode).OrderByDescending(static g => g.Count()).First().Key;

        uint size = usable.Select(static c => c.Data != null ? (uint)c.Data.Length : c.Info.Length).
                           Where(static l => l > 0).
                           GroupBy(static l => l).
                           OrderByDescending(static g => g.Count()).
                           Select(static g => g.Key).
                           FirstOrDefault();

        if(size == 0) size = 128u << Math.Min(sizeCode, (byte)7);

        return new Signature(first, (ushort)ids.Length, (ushort)span, sizeCode, size, skew, string.Join(",", ids));
    }

    /// <summary>
    ///     Rule 4: runs of cylinders whose heads have the same signature; a track without one does not break a run, and
    ///     a cylinder whose heads disagree gives one zone per head
    /// </summary>
    /// <summary>
    ///     Whether the two sides of the disk number their sectors apart, the second's after the first's, as a Kaypro 4
    ///     does (0 to 9, then 10 to 19): every track of a side is its side's geometry or one with sectors missing, the
    ///     sides have as many sectors of the same size, without skew, and their IDs do not overlap. Its mapping has a
    ///     piece table putting each side's sectors in turn, so a cylinder lacking a side keeps the addresses of the
    ///     other
    /// </summary>
    /// <param name="signatures">Geometry of each track</param>
    /// <param name="offset">Cylinders the tracks are past their IDs</param>
    /// <param name="pieces">The piece table of the mapping</param>
    /// <returns>The mapping, or <c>null</c> if the sides are not numbered apart</returns>
    static FloppyMapping? SidesApart(Dictionary<(ushort cylinder, byte head), Signature> signatures, int offset,
                                     out FloppyPiece[] pieces)
    {
        pieces = null;

        var sides = new Signature[2];

        for(byte head = 0; head < 2; head++)
        {
            Signature[] side = signatures.Where(s => s.Key.head == head).Select(static s => s.Value).ToArray();

            sides[head] = side.OrderByDescending(static s => s.Count).FirstOrDefault(s => side.All(s.Covers));

            if(sides[head] is not { Skew: null }) return null;
        }

        if(sides[0].Count      != sides[1].Count      ||
           sides[0].SizeCode   != sides[1].SizeCode   ||
           sides[0].SectorSize != sides[1].SectorSize ||
           sides[0].SizeCode   > 7                    ||
           sides[0].SectorSize != 128u << sides[0].SizeCode ||
           IdsOverlap(sides[0], sides[1]))
            return null;

        ushort count = sides[0].Count;

        pieces = Enumerable.Range(0, 2).
                            SelectMany(head => Enumerable.Range(0, count).
                                                          Select(i => new FloppyPiece
                                                           {
                                                               Kind          = FloppyPieceKind.Sector,
                                                               Head          = (byte)head,
                                                               SectorId      = (ushort)(sides[head].FirstId + i),
                                                               SizeCode      = sides[head].SizeCode,
                                                               FirstPosition = (ushort)(head * count + i),
                                                               Count         = 1
                                                           })).
                            ToArray();

        return new FloppyMapping
        {
            FirstLba        = 0,
            Region          = FloppyMappingRegion.User,
            FirstCylinder   = signatures.Keys.Min(static k => k.cylinder),
            LastCylinder    = signatures.Keys.Max(static k => k.cylinder),
            FirstHead       = 0,
            LastHead        = 1,
            SectorsPerTrack = count,
            FirstSectorId   = 0,
            SectorSize      = sides[0].SectorSize,
            SizeCode        = 0,
            Order           = FloppyTrackOrder.Interleaved,
            SkewTable       = 1,
            Flags           = FloppyMappingFlags.Pieces |
                              CylinderFlags(offset)
        };
    }

    static List<Zone> Zones(Dictionary<(ushort cylinder, byte head), Signature> signatures, byte heads)
    {
        var    zones        = new List<Zone>();
        ushort lastCylinder = signatures.Keys.Max(static k => k.cylinder);
        Zone   open         = null;

        Signature[] Present(int cylinder) => Enumerable.Range(0, heads).
                                                        Select(h => signatures.GetValueOrDefault(((ushort)cylinder,
                                                                   (byte)h))).
                                                        Where(static s => s != null).
                                                        ToArray();

        for(ushort cylinder = 0; cylinder <= lastCylinder; cylinder++)
        {
            Signature[] present = Present(cylinder);

            if(present.Length == 0) continue;

            Signature[] next = Present(cylinder + 1);

            // The geometry of the cylinder: the one its tracks share, or the fullest one, of which the others are
            // tracks with sectors missing
            Signature whole = present.FirstOrDefault(s => present.All(s.Covers));

            if(open != null)
            {
                if(present.All(s => open.Signature.Equals(s)))
                {
                    open = open with
                    {
                        Last = cylinder
                    };

                    continue;
                }

                // An odd cylinder, whose tracks lack sectors of the zone or have others besides them, does not break
                // the zone: sectors missing, unreadable or not formatted, or an extra one. A run of such cylinders
                // does, as the speed zones of a Macintosh disk, unless they only lack sectors and keep the zone's last
                // ID, as the tracks whose first sector a controller missed.
                bool odd       = present.All(s => open.Signature.Covers(s) || s.Covers(open.Signature));
                bool keepsLast = present.All(s => open.Signature.Covers(s) && s.LastId == open.Signature.LastId);
                bool run       = next.Length > 0 && next.All(n => !n.Equals(open.Signature) && present.Contains(n));

                if(odd && (keepsLast || !run))
                {
                    open = open with
                    {
                        Last = cylinder
                    };

                    continue;
                }

                // A first cylinder with sectors missing takes the fuller geometry of the ones after it
                if(open.First == open.Last && whole != null && whole.Covers(open.Signature))
                {
                    open = open with
                    {
                        Last = cylinder,
                        Signature = whole
                    };

                    continue;
                }
            }

            if(whole != null)
            {
                if(open != null) zones.Add(open);

                open = new Zone(cylinder, cylinder, 0, (byte)(heads - 1), whole);

                continue;
            }

            // The heads have different geometries: one zone each
            if(open != null) zones.Add(open);

            open = null;

            for(byte h = 0; h < heads; h++)
                if(signatures.TryGetValue((cylinder, h), out Signature signature))
                    zones.Add(new Zone(cylinder, cylinder, h, h, signature));
        }

        if(open != null) zones.Add(open);

        return zones;
    }

    /// <summary>
    ///     Rule 5: the cylinders the first zone's geometry has, from its filesystem, the known geometries and layouts,
    ///     or 0 if none says
    /// </summary>
    static int GeometryCylinders(Zone zone, byte heads, int cylinders, byte[] bootSector)
    {
        if(FatGeometry(bootSector) is { } fs                     &&
           fs.heads           == heads                           &&
           fs.sectorsPerTrack == zone.Signature.Count            &&
           fs.sectorSize      == zone.Signature.SectorSize)
            return fs.cylinders;

        int[] known = KnownCylinders(heads, zone.Signature.Count, zone.Signature.SectorSize).ToArray();

        if(known.Contains(cylinders)) return cylinders;

        int missing = known.Where(c => c > cylinders && c - cylinders <= MAX_MISSING_CYLINDERS).DefaultIfEmpty(0).Min();

        if(missing > 0) return missing;

        return known.Where(c => c < cylinders && cylinders - c <= MAX_OVERFORMATTED_CYLINDERS).DefaultIfEmpty(0).Max();
    }

    /// <summary>Cylinders of every known geometry and floppy layout of the given heads, sectors and size</summary>
    static IEnumerable<int> KnownCylinders(byte heads, ushort sectorsPerTrack, uint sectorSize) =>
        Geometry.KnownGeometries.
                 Where(g => g.heads           == heads           &&
                            g.sectorsPerTrack == sectorsPerTrack &&
                            g.bytesPerSector  == sectorSize      &&
                            !g.variableSectorsPerTrack).
                 Select(static g => (int)g.cylinders).
                 Concat(Geometry.KnownFloppyLayouts.
                                 Where(l => l.heads           == heads           &&
                                            l.sectorsPerTrack == sectorsPerTrack &&
                                            l.bytesPerSector  == sectorSize).
                                 Select(static l => (int)l.cylinders));

    /// <summary>The first sector of cylinder 0 of head 0, the one with the lowest ID</summary>
    static byte[] BootSector(Dictionary<(ushort cylinder, byte head), TrackCandidates> candidates, int offset) =>
        candidates.TryGetValue(((ushort)offset, 0), out TrackCandidates track)
            ? track.Usable.Where(static c => c.Data != null).OrderBy(static c => c.Info.IdSector).FirstOrDefault()?.Data
            : null;

    static bool IdsOverlap(Signature a, Signature b) =>
        a.FirstId <= b.FirstId + b.Span - 1 && b.FirstId <= a.FirstId + a.Span - 1;

    sealed record Candidate(FloppySectorInfo Info, byte[] Data);

    /// <summary>Candidates a track counts, and the other head its IDs name if it is an other-head track</summary>
    sealed record TrackCandidates(Candidate[] Usable, byte? OtherHead);

    /// <summary>Geometry of a track: first sector ID, sectors, IDs it spans, size code, size and skew table key</summary>
    sealed record Signature(ushort FirstId, ushort Count, ushort Span, byte SizeCode, uint SectorSize, string Skew,
                            string Ids)
    {
        /// <summary>
        ///     If a track of the other signature can be one of this one with sectors missing: same size, and its IDs
        ///     among these
        /// </summary>
        /// <summary>Last sector ID</summary>
        public int LastId => FirstId + Span - 1;

        public bool Covers(Signature other) => SizeCode   == other.SizeCode   &&
                                               SectorSize == other.SectorSize &&
                                               !other.Ids.Split(',').Except(Ids.Split(',')).Any();
    }

    sealed record Zone(ushort First, ushort Last, byte FirstHead, byte LastHead, Signature Signature);
}