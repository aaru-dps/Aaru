// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FloppyLayoutComparison.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Core algorithms.
//
// --[ Description ] ----------------------------------------------------------
//
//     Compares the physical layouts of two floppy images.
//
// --[ License ] --------------------------------------------------------------
//
//     This program is free software: you can redistribute it and/or modify
//     it under the terms of the GNU General public License as
//     published by the Free Software Foundation, either version 3 of the
//     License, or (at your option) any later version.
//
//     This program is distributed in the hope that it will be useful,
//     but WITHOUT ANY WARRANTY; without even the implied warranty of
//     MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
//     GNU General public License for more details.
//
//     You should have received a copy of the GNU General public License
//     along with this program.  If not, see <http://www.gnu.org/licenses/>.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/

using System;
using System.Collections.Generic;
using System.Linq;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;

namespace Aaru.Core.Image;

/// <summary>What differs in a track present in both floppy images</summary>
[Flags]
public enum FloppyTrackDifferenceKind : byte
{
    /// <summary>Nothing</summary>
    None = 0,
    /// <summary>The track's encoding, data rate, speed or flags</summary>
    TrackInfo = 1,
    /// <summary>Its sectors: how many, their IDs, flags, statuses, encodings or addresses</summary>
    Sectors = 2,
    /// <summary>The data of its sectors</summary>
    Data = 4
}

/// <summary>A track present in both floppy images that differs</summary>
public readonly record struct FloppyTrackDifference(
    uint                      Head,
    ushort                    Track,
    byte                      SubTrack,
    FloppyTrackDifferenceKind Kind,
    uint[]                    Slots);

/// <summary>Result of comparing the physical layouts of two floppy images</summary>
public sealed class FloppyLayoutComparisonResult
{
    /// <summary>If the address mappings differ</summary>
    public bool MappingsDiffer { get; init; }
    /// <summary>If the sector skew tables differ</summary>
    public bool SkewTablesDiffer { get; init; }
    /// <summary>If the piece tables differ</summary>
    public bool PieceTablesDiffer { get; init; }
    /// <summary>Tracks present in both images</summary>
    public int TracksCompared { get; init; }
    /// <summary>Tracks only the first image has</summary>
    public (uint head, ushort track, byte subTrack)[] OnlyInFirst { get; init; } = [];
    /// <summary>Tracks only the second image has</summary>
    public (uint head, ushort track, byte subTrack)[] OnlyInSecond { get; init; } = [];
    /// <summary>
    ///     Unformatted tracks only the first image has: the second does not say what is there, so they do not make the
    ///     layouts differ
    /// </summary>
    public (uint head, ushort track, byte subTrack)[] UnformattedOnlyInFirst { get; init; } = [];
    /// <summary>Unformatted tracks only the second image has, that do not make the layouts differ either</summary>
    public (uint head, ushort track, byte subTrack)[] UnformattedOnlyInSecond { get; init; } = [];
    /// <summary>Tracks present in both images that differ</summary>
    public FloppyTrackDifference[] Differences { get; init; } = [];

    /// <summary>If both images have the same physical layout and data</summary>
    public bool Match => !MappingsDiffer        &&
                         !SkewTablesDiffer      &&
                         !PieceTablesDiffer     &&
                         OnlyInFirst.Length  == 0 &&
                         OnlyInSecond.Length == 0 &&
                         Differences.Length  == 0;
}

/// <summary>Result of comparing the overflow sectors of two floppy images</summary>
/// <param name="Compared">Overflow sectors both images have</param>
/// <param name="Differ">Of those, the ones whose data differ</param>
/// <param name="OnlyInFirst">Overflow sectors only the first image has</param>
/// <param name="OnlyInSecond">Overflow sectors only the second image has</param>
public readonly record struct FloppyOverflowComparisonResult(ulong Compared, ulong Differ, ulong OnlyInFirst,
                                                             ulong OnlyInSecond);

/// <summary>Compares the physical layouts of two floppy images, track by track and slot by slot</summary>
public static class FloppyLayoutComparison
{
    /// <summary>
    ///     Compares the overflow sectors of two floppy images. Their addresses are given in the order they are found,
    ///     so the same sector can have different ones in each image: they are matched instead by where they are, the
    ///     physical track and head, by their ID, and by which of the sectors of that ID on the track they are. Only the
    ///     part of their data on the medium is compared.
    /// </summary>
    /// <param name="image1">First image</param>
    /// <param name="image2">Second image</param>
    /// <returns>How many were compared, how many differ, and how many only one image has</returns>
    public static FloppyOverflowComparisonResult CompareOverflow(IFloppyImage image1, IFloppyImage image2)
    {
        Dictionary<OverflowKey, (byte[] data, int onMedium, bool dumped)> sectors1 = OverflowSectors(image1);
        Dictionary<OverflowKey, (byte[] data, int onMedium, bool dumped)> sectors2 = OverflowSectors(image2);

        ulong compared = 0;
        ulong differ   = 0;

        foreach(KeyValuePair<OverflowKey, (byte[] data, int onMedium, bool dumped)> sector in sectors1)
        {
            if(!sectors2.TryGetValue(sector.Key, out (byte[] data, int onMedium, bool dumped) other)) continue;

            compared++;

            // A sector not dumped is not one of zeros, whatever its buffer holds
            if(sector.Value.dumped != other.dumped)
            {
                differ++;

                continue;
            }

            if(!sector.Value.dumped) continue;

            byte[] data1 = sector.Value.data ?? [];
            byte[] data2 = other.data        ?? [];

            // The fewer bytes on the medium either says, 0 being all of them
            int part = sector.Value.onMedium == 0 ? other.onMedium :
                       other.onMedium        == 0 ? sector.Value.onMedium :
                                                    Math.Min(sector.Value.onMedium, other.onMedium);

            bool same = part > 0 && part <= data1.Length && part <= data2.Length
                            ? data1.AsSpan(0, part).SequenceEqual(data2.AsSpan(0, part))
                            : data1.AsSpan().SequenceEqual(data2);

            if(!same) differ++;
        }

        return new FloppyOverflowComparisonResult(compared, differ, (ulong)sectors1.Count - compared,
                                                  (ulong)sectors2.Keys.Count(k => !sectors1.ContainsKey(k)));
    }

    /// <summary>Where an overflow sector is and what its ID says</summary>
    readonly record struct OverflowKey(
        uint   Head,
        ushort Track,
        byte   SubTrack,
        ushort IdCylinder,
        byte   IdHead,
        ushort IdSector,
        byte   IdSizeCode,
        int    Occurrence);

    /// <summary>The overflow sectors of an image with their data, and how much of it is on the medium</summary>
    static Dictionary<OverflowKey, (byte[] data, int onMedium, bool dumped)> OverflowSectors(IFloppyImage image)
    {
        Dictionary<OverflowKey, (byte[] data, int onMedium, bool dumped)> sectors = [];

        foreach(FloppyTrackInfo track in image.FloppyTracks)
        {
            if(image.GetFloppyTrackLayout(track.Head, track.Track, track.SubTrack, out _,
                                          out FloppySectorInfo[] layout) !=
               ErrorNumber.NoError ||
               layout is null)
                continue;

            // Sectors of the same ID on a track, numbered in physical order
            Dictionary<(ushort cylinder, byte head, ushort sector, byte size), int> seen = [];

            for(uint slot = 0; slot < layout.Length; slot++)
            {
                FloppySectorInfo sector = layout[slot];

                if(sector.AddressKind != FloppyAddressKind.Overflow) continue;

                (ushort cylinder, byte head, ushort sector, byte size) id =
                    (sector.IdCylinder, sector.IdHead, sector.IdSector, sector.IdSizeCode);

                seen.TryGetValue(id, out int occurrence);
                seen[id] = occurrence + 1;

                image.ReadFloppySector(track.Head, track.Track, track.SubTrack, slot, out byte[] data,
                                       out FloppySectorInfo read);

                sectors[new OverflowKey(track.Head, track.Track, track.SubTrack, sector.IdCylinder, sector.IdHead,
                                        sector.IdSector, sector.IdSizeCode, occurrence)] =
                    (data, sector.DataOnMedium,
                     read.Status != SectorStatus.NotDumped && sector.Status != SectorStatus.NotDumped);
            }
        }

        return sectors;
    }

    /// <summary>
    ///     The sectors of an image only part of whose data is on the medium, as those longer than their track: past
    ///     the index their bytes are the start of the track read again, which no two reads need agree on
    /// </summary>
    /// <param name="image">Image</param>
    /// <returns>By sector address, how many bytes of its data, from its start, are on the medium</returns>
    public static Dictionary<ulong, int> DataOnMedium(IFloppyImage image)
    {
        Dictionary<ulong, int> sectors = [];

        foreach(FloppyTrackInfo track in image.FloppyTracks)
        {
            if(image.GetFloppyTrackLayout(track.Head, track.Track, track.SubTrack, out _,
                                          out FloppySectorInfo[] layout) !=
               ErrorNumber.NoError ||
               layout is null)
                continue;

            foreach(FloppySectorInfo sector in layout)
            {
                if(sector.DataOnMedium == 0 || sector.TwinIndex != 0) continue;

                if(sector.AddressKind is not (FloppyAddressKind.User or FloppyAddressKind.Overflow)) continue;

                sectors[sector.SectorAddress] = sector.DataOnMedium;
            }
        }

        return sectors;
    }

    /// <summary>Compares two floppy images</summary>
    /// <param name="image1">First image</param>
    /// <param name="image2">Second image</param>
    /// <returns>What differs</returns>
    public static FloppyLayoutComparisonResult Compare(IFloppyImage image1, IFloppyImage image2)
    {
        Dictionary<(uint head, ushort track, byte subTrack), FloppyTrackInfo> tracks1 =
            image1.FloppyTracks.ToDictionary(static t => (t.Head, t.Track, t.SubTrack));

        Dictionary<(uint head, ushort track, byte subTrack), FloppyTrackInfo> tracks2 =
            image2.FloppyTracks.ToDictionary(static t => (t.Head, t.Track, t.SubTrack));

        var differences = new List<FloppyTrackDifference>();
        var compared    = 0;

        foreach(KeyValuePair<(uint head, ushort track, byte subTrack), FloppyTrackInfo> track in
                tracks1.OrderBy(static t => t.Key))
        {
            if(!tracks2.TryGetValue(track.Key, out FloppyTrackInfo other)) continue;

            compared++;

            FloppyTrackDifference? difference = CompareTrack(image1, image2, track.Value, other);

            if(difference.HasValue) differences.Add(difference.Value);
        }

        return new FloppyLayoutComparisonResult
        {
            MappingsDiffer    = !image1.FloppyMappings.SequenceEqual(image2.FloppyMappings),
            SkewTablesDiffer  = !SameSkewTables(image1.FloppySkewTables, image2.FloppySkewTables),
            PieceTablesDiffer = !SamePieceTables(image1.FloppyPieceTables, image2.FloppyPieceTables),
            TracksCompared    = compared,
            OnlyInFirst             = OnlyIn(tracks1, tracks2, false),
            OnlyInSecond            = OnlyIn(tracks2, tracks1, false),
            UnformattedOnlyInFirst  = OnlyIn(tracks1, tracks2, true),
            UnformattedOnlyInSecond = OnlyIn(tracks2, tracks1, true),
            Differences       = differences.ToArray()
        };
    }

    static bool SameSkewTables(IReadOnlyDictionary<byte, ushort[]> tables1, IReadOnlyDictionary<byte, ushort[]> tables2)
    {
        if(tables1.Count != tables2.Count) return false;

        return tables1.All(t => tables2.TryGetValue(t.Key, out ushort[] other) && t.Value.SequenceEqual(other));
    }

    /// <summary>If two sets of piece tables have the same tables, with the same pieces in the same order</summary>
    /// <param name="tables1">Piece tables of one image</param>
    /// <param name="tables2">Piece tables of the other</param>
    /// <returns><c>true</c> if they are the same</returns>
    public static bool SamePieceTables(IReadOnlyDictionary<byte, FloppyPiece[]> tables1,
                                       IReadOnlyDictionary<byte, FloppyPiece[]> tables2)
    {
        if(tables1.Count != tables2.Count) return false;

        return tables1.All(t => tables2.TryGetValue(t.Key, out FloppyPiece[] other) && t.Value.SequenceEqual(other));
    }

    /// <summary>Tracks one image has and the other does not, either the unformatted ones or the others</summary>
    /// <param name="tracks">Tracks of the image</param>
    /// <param name="other">Tracks of the other image</param>
    /// <param name="unformatted">To give the unformatted tracks instead of the others</param>
    /// <returns>The tracks, sorted</returns>
    static (uint head, ushort track, byte subTrack)[] OnlyIn(
        Dictionary<(uint head, ushort track, byte subTrack), FloppyTrackInfo> tracks,
        Dictionary<(uint head, ushort track, byte subTrack), FloppyTrackInfo> other, bool unformatted)
    {
        return tracks.Where(t => !other.ContainsKey(t.Key) &&
                                 (t.Value.Flags & FloppyTrackFlags.Unformatted) != 0 == unformatted).
                      Select(static t => t.Key).
                      Order().
                      ToArray();
    }

    static FloppyTrackDifference? CompareTrack(IFloppyImage image1, IFloppyImage image2, FloppyTrackInfo track1,
                                               FloppyTrackInfo track2)
    {
        FloppyTrackDifferenceKind kind  = FloppyTrackDifferenceKind.None;
        var                       slots = new SortedSet<uint>();

        // Whether a track is mapped follows from the mappings, compared apart
        const FloppyTrackFlags derived = FloppyTrackFlags.Mapped;

        if(track1.Encoding     != track2.Encoding     ||
           track1.DataRateKbps != track2.DataRateKbps ||
           track1.Rpm          != track2.Rpm          ||
           (track1.Flags & ~derived) != (track2.Flags & ~derived))
            kind |= FloppyTrackDifferenceKind.TrackInfo;

        if(image1.GetFloppyTrackLayout(track1.Head, track1.Track, track1.SubTrack, out _,
                                       out FloppySectorInfo[] sectors1) !=
           ErrorNumber.NoError ||
           image2.GetFloppyTrackLayout(track2.Head, track2.Track, track2.SubTrack, out _,
                                       out FloppySectorInfo[] sectors2) !=
           ErrorNumber.NoError)
            return new FloppyTrackDifference(track1.Head, track1.Track, track1.SubTrack,
                                             kind | FloppyTrackDifferenceKind.Sectors, []);

        if(sectors1.Length != sectors2.Length) kind |= FloppyTrackDifferenceKind.Sectors;

        for(uint slot = 0; slot < Math.Min(sectors1.Length, sectors2.Length); slot++)
        {
            FloppySectorInfo a = sectors1[slot];
            FloppySectorInfo b = sectors2[slot];

            if(a.IdCylinder    != b.IdCylinder    ||
               a.IdHead        != b.IdHead        ||
               a.IdSector      != b.IdSector      ||
               a.IdSizeCode    != b.IdSizeCode    ||
               a.IdFormat      != b.IdFormat      ||
               a.Flags         != b.Flags         ||
               a.Status        != b.Status        ||
               a.Encoding      != b.Encoding      ||
               a.AddressKind   != b.AddressKind   ||
               a.SectorAddress != b.SectorAddress ||
               a.TwinIndex     != b.TwinIndex)
            {
                kind |= FloppyTrackDifferenceKind.Sectors;
                slots.Add(slot);
            }

            ErrorNumber errno1 = image1.ReadFloppySector(track1.Head, track1.Track, track1.SubTrack, slot,
                                                         out byte[] data1, out _);

            ErrorNumber errno2 = image2.ReadFloppySector(track2.Head, track2.Track, track2.SubTrack, slot,
                                                         out byte[] data2, out _);

            if(errno1 == errno2 && (data1 ?? []).AsSpan().SequenceEqual(data2 ?? [])) continue;

            kind |= FloppyTrackDifferenceKind.Data;
            slots.Add(slot);
        }

        return kind == FloppyTrackDifferenceKind.None
                   ? null
                   : new FloppyTrackDifference(track1.Head, track1.Track, track1.SubTrack, kind, slots.ToArray());
    }
}