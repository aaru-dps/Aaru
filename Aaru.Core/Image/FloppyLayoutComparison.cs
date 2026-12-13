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
    /// <summary>Tracks present in both images</summary>
    public int TracksCompared { get; init; }
    /// <summary>Tracks only the first image has</summary>
    public (uint head, ushort track, byte subTrack)[] OnlyInFirst { get; init; } = [];
    /// <summary>Tracks only the second image has</summary>
    public (uint head, ushort track, byte subTrack)[] OnlyInSecond { get; init; } = [];
    /// <summary>Tracks present in both images that differ</summary>
    public FloppyTrackDifference[] Differences { get; init; } = [];

    /// <summary>If both images have the same physical layout and data</summary>
    public bool Match => !MappingsDiffer        &&
                         !SkewTablesDiffer      &&
                         OnlyInFirst.Length  == 0 &&
                         OnlyInSecond.Length == 0 &&
                         Differences.Length  == 0;
}

/// <summary>Compares the physical layouts of two floppy images, track by track and slot by slot</summary>
public static class FloppyLayoutComparison
{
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
            MappingsDiffer   = !image1.FloppyMappings.SequenceEqual(image2.FloppyMappings),
            SkewTablesDiffer = !SameSkewTables(image1.FloppySkewTables, image2.FloppySkewTables),
            TracksCompared   = compared,
            OnlyInFirst      = tracks1.Keys.Except(tracks2.Keys).Order().ToArray(),
            OnlyInSecond     = tracks2.Keys.Except(tracks1.Keys).Order().ToArray(),
            Differences      = differences.ToArray()
        };
    }

    static bool SameSkewTables(IReadOnlyDictionary<byte, ushort[]> tables1, IReadOnlyDictionary<byte, ushort[]> tables2)
    {
        if(tables1.Count != tables2.Count) return false;

        return tables1.All(t => tables2.TryGetValue(t.Key, out ushort[] other) && t.Value.SequenceEqual(other));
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