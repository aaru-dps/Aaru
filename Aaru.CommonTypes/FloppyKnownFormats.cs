// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FloppyKnownFormats.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disc image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Address mappings of floppy formats known by their boot sector: XDF.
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
///     Address mappings of the floppy formats whose logical disk is not one sector per address: IBM XDF, whose tracks
///     hold sectors of several sizes, some on the other head. Each is known by its boot sector, which says the logical
///     geometry.
/// </summary>
static class FloppyKnownFormats
{
    const ushort LOGICAL_SIZE = 512;

    /// <summary>
    ///     XDF's tracks past cylinder 0, as XDF.COM lists them: entries for the logical track of head 0 and of head 1
    ///     in turn, each the size code of a sector (its ID is 80h plus it) and, in bit 7, the head it is on
    /// </summary>
    static readonly byte[] _xdf525Tracks = [0x03, 0x02, 0x06, 0x86, 0x82, 0x83];
    static readonly byte[] _xdf35Tracks  = [0x03, 0x82, 0x04, 0x06, 0x86, 0x84, 0x02, 0x83];
    static readonly byte[] _xdfEdTracks  = [0x03, 0x83, 0x04, 0x84, 0x05, 0x85, 0x07, 0x87];

    /// <summary>
    ///     XDF's cylinder 0, as XDF.COM maps it: for the logical sectors from each first one on, the sector number of
    ///     the first in the low 6 bits, the head in bit 7, and in bit 6 the second FAT, read from the first; FFh none
    /// </summary>
    static readonly (byte first, byte code)[] _xdf525Cylinder0 =
        [(0x00, 0x01), (0x08, 0x81), (0x0A, 0x42), (0x11, 0xC1), (0x13, 0x83), (0x21, 0xFF)];
    static readonly (byte first, byte code)[] _xdf35Cylinder0 =
        [(0x00, 0x01), (0x0B, 0x81), (0x0C, 0x42), (0x16, 0xC1), (0x17, 0x82), (0x25, 0xFF), (0x2A, 0x90)];
    static readonly (byte first, byte code)[] _xdfEdCylinder0 =
        [(0x00, 0x01), (0x17, 0x42), (0x2D, 0x18), (0x34, 0x81), (0x3B, 0xFF), (0x3D, 0x88)];

    /// <summary>The mappings of a disk in one of the known formats</summary>
    /// <param name="tracks">Every track, its sectors in physical order and their data</param>
    /// <param name="mappings">The mappings</param>
    /// <param name="pieceTables">The piece tables they name, by number</param>
    /// <returns>If the disk is in one of the formats</returns>
    internal static bool TryInfer(
        IReadOnlyList<(FloppyTrackInfo track, FloppySectorInfo[] sectors, byte[][] data)> tracks,
        out FloppyMapping[] mappings, out Dictionary<byte, FloppyPiece[]> pieceTables)
    {
        pieceTables = [];

        return TryXdf(tracks, out mappings, pieceTables);
    }

    /// <summary>
    ///     IBM XDF: its boot sector is sector 81h of cylinder 0, head 0, and its BIOS parameter block gives 19 (5.25"),
    ///     23 (3.5" HD) or 46 (3.5" ED) logical sectors per track; the tracks past cylinder 0 hold its big sectors
    /// </summary>
    static bool TryXdf(IReadOnlyList<(FloppyTrackInfo track, FloppySectorInfo[] sectors, byte[][] data)> tracks,
                       out FloppyMapping[] mappings, Dictionary<byte, FloppyPiece[]> pieceTables)
    {
        mappings = [];

        byte[] boot = SectorData(tracks, 0, 0, 0x81);

        if(boot is not { Length: >= 512 } || Word(boot, 11) != LOGICAL_SIZE || Word(boot, 26) != 2) return false;

        ushort sectorsPerTrack = Word(boot, 24);
        ushort total           = Word(boot, 19);

        (byte[] list, (byte first, byte code)[] cylinder0) = sectorsPerTrack switch
                                                             {
                                                                 19 => (_xdf525Tracks, _xdf525Cylinder0),
                                                                 23 => (_xdf35Tracks, _xdf35Cylinder0),
                                                                 46 => (_xdfEdTracks, _xdfEdCylinder0),
                                                                 _  => (null, null)
                                                             };

        if(list is null || total == 0 || total % (sectorsPerTrack * 2) != 0) return false;

        int cylinders = total / (sectorsPerTrack * 2);

        // Its big sectors past cylinder 0: an 8 KiB one (16 KiB on ED) on cylinder 1
        byte big = (byte)(sectorsPerTrack == 46 ? 0x87 : 0x86);

        if(cylinders < 2 || SectorData(tracks, 1, 0, big) is null && SectorData(tracks, 1, 1, big) is null)
            return false;

        FloppyPiece[] first = XdfCylinder0(cylinder0, sectorsPerTrack);
        FloppyPiece[] rest  = XdfTracks(list, sectorsPerTrack);

        if(first is null || rest is null) return false;

        pieceTables[1] = first;
        pieceTables[2] = rest;

        mappings =
        [
            PiecesMapping(0, 0, 0, sectorsPerTrack, 1),
            PiecesMapping((ulong)sectorsPerTrack * 2, 1, (ushort)(cylinders - 1), sectorsPerTrack, 2)
        ];

        return true;
    }

    /// <summary>
    ///     XDF's cylinder 0: one piece per logical sector on the disk, and the second FAT read from the first
    /// </summary>
    static FloppyPiece[] XdfCylinder0((byte first, byte code)[] map, ushort sectorsPerTrack)
    {
        int positions = sectorsPerTrack * 2;
        var physical  = new (byte head, ushort id)?[positions];
        var fat2      = new (byte head, ushort id)?[positions];

        for(int position = 0; position < positions; position++)
        {
            (byte first, byte code) = map.Last(m => m.first <= position);

            if(code == 0xFF) continue;

            var  sector = (ushort)(0x80 | position - first + (code & 0x3F));
            var  head   = (byte)(code >> 7);

            if((code & 0x40) != 0)
                fat2[position] = (head, sector);
            else
                physical[position] = (head, sector);
        }

        List<FloppyPiece> pieces = [];

        for(int position = 0; position < positions; position++)
        {
            if(physical[position] is { } sector)
            {
                pieces.Add(new FloppyPiece
                {
                    Kind          = FloppyPieceKind.Sector,
                    Head          = sector.head,
                    SectorId      = sector.id,
                    SizeCode      = 2,
                    FirstPosition = (ushort)position,
                    Count         = 1
                });

                continue;
            }

            if(fat2[position] is not { } copy) continue;

            // The second FAT reads the first's sector: the position that holds it
            int source = Array.FindIndex(physical, p => p == copy);

            if(source < 0) return null;

            if(pieces.Count > 0                                     &&
               pieces[^1].Kind                                      == FloppyPieceKind.Alias &&
               pieces[^1].FirstPosition + pieces[^1].Count          == position              &&
               pieces[^1].Source        + pieces[^1].Count          == source)
            {
                FloppyPiece alias = pieces[^1];
                alias.Count++;
                pieces[^1] = alias;

                continue;
            }

            pieces.Add(new FloppyPiece
            {
                Kind          = FloppyPieceKind.Alias,
                FirstPosition = (ushort)position,
                Count         = 1,
                Source        = (ushort)source
            });
        }

        return pieces.ToArray();
    }

    /// <summary>XDF's tracks past cylinder 0: each logical track, the sectors of its list in order</summary>
    static FloppyPiece[] XdfTracks(byte[] list, ushort sectorsPerTrack)
    {
        List<FloppyPiece> pieces = [];

        for(int logicalHead = 0; logicalHead < 2; logicalHead++)
        {
            int position = logicalHead * sectorsPerTrack;

            for(int i = logicalHead; i < list.Length; i += 2)
            {
                var sizeCode = (byte)(list[i] & 0x7F);
                int count    = (128 << sizeCode) / LOGICAL_SIZE;

                pieces.Add(new FloppyPiece
                {
                    Kind          = FloppyPieceKind.Sector,
                    Head          = (byte)(list[i] >> 7),
                    SectorId      = (ushort)(0x80 | sizeCode),
                    SizeCode      = sizeCode,
                    FirstPosition = (ushort)position,
                    Count         = (ushort)count
                });

                position += count;
            }

            if(position != (logicalHead + 1) * sectorsPerTrack) return null;
        }

        return pieces.ToArray();
    }

    /// <summary>A Pieces mapping of both heads</summary>
    static FloppyMapping PiecesMapping(ulong firstLba, ushort firstCylinder, ushort lastCylinder,
                                       ushort sectorsPerTrack, byte table) => new()
    {
        FirstLba        = firstLba,
        Region          = FloppyMappingRegion.User,
        FirstCylinder   = firstCylinder,
        LastCylinder    = lastCylinder,
        FirstHead       = 0,
        LastHead        = 1,
        SectorsPerTrack = sectorsPerTrack,
        FirstSectorId   = 0,
        SectorSize      = LOGICAL_SIZE,
        SizeCode        = 0,
        Order           = FloppyTrackOrder.Interleaved,
        SkewTable       = table,
        Flags           = FloppyMappingFlags.Pieces
    };

    /// <summary>The data of the first sector with data of the given ID on a track, or <c>null</c></summary>
    static byte[] SectorData(IReadOnlyList<(FloppyTrackInfo track, FloppySectorInfo[] sectors, byte[][] data)> tracks,
                             ushort cylinder, byte head, ushort id) => Sector(tracks, cylinder, head, id).data;

    /// <summary>The first sector with data of the given ID on a track, and its data, or <c>null</c> data</summary>
    static (FloppySectorInfo info, byte[] data) Sector(
        IReadOnlyList<(FloppyTrackInfo track, FloppySectorInfo[] sectors, byte[][] data)> tracks, ushort cylinder,
        byte head, ushort id)
    {
        foreach((FloppyTrackInfo track, FloppySectorInfo[] sectors, byte[][] data) in tracks)
        {
            if(track.SubTrack != 0 || track.Track != cylinder || track.Head != head || data is null) continue;

            for(int i = 0; i < sectors.Length && i < data.Length; i++)
                if(sectors[i].IdSector == id && data[i] is { Length: > 0 })
                    return (sectors[i], data[i]);
        }

        return (default(FloppySectorInfo), null);
    }

    static ushort Word(byte[] data, int offset) => BitConverter.ToUInt16(data, offset);
}