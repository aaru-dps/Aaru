// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : BitstreamView.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Core algorithms.
//
// --[ Description ] ----------------------------------------------------------
//
//     The cells of a floppy track with its fields, for the bitstream visualiser.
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
using Aaru.CommonTypes.Structs;
using Aaru.Flux;
using Aaru.Flux.Decoders;
using Aaru.Flux.Recovery;

namespace Aaru.Core.Graphics;

/// <summary>What a stretch of cells of a track is</summary>
public enum BitstreamRegionKind : byte
{
    /// <summary>Sync bytes before an address mark, the ones with a clock missing</summary>
    Sync,
    /// <summary>Address mark of an address field</summary>
    AddressMark,
    /// <summary>Address field: cylinder, head, sector and size (Amiga: its information and label)</summary>
    AddressField,
    /// <summary>Check of the address field</summary>
    AddressCrc,
    /// <summary>Address mark of a data field</summary>
    DataMark,
    /// <summary>Data field</summary>
    Data,
    /// <summary>Check of the data field (Amiga: both checksums)</summary>
    DataCrc
}

/// <summary>Where the cells of a field are on a track</summary>
/// <param name="First">First cell</param>
/// <param name="Count">Number of cells</param>
/// <param name="Kind">What they are</param>
/// <param name="Sector">Index of the sector it belongs to, in <see cref="BitstreamView.Sectors" /></param>
/// <param name="Valid">Whether the check of the field passed; for fields with no check, <c>true</c></param>
public readonly record struct BitstreamRegion(long First, long Count, BitstreamRegionKind Kind, int Sector, bool Valid)
{
    /// <summary>Cell after the last one</summary>
    public long End => First + Count;
}

/// <summary>A sector found on the track</summary>
/// <param name="Cylinder">Cylinder of its address</param>
/// <param name="Head">Head of its address</param>
/// <param name="Number">Sector number of its address</param>
/// <param name="SizeCode">Size code of its address</param>
/// <param name="Occurrence">0 for the first with that address on the track, 1 for the next, and so on</param>
/// <param name="FirstCell">First cell of the sector: its address field, or its data if it has none</param>
/// <param name="EndCell">Cell after the last one of its data field</param>
/// <param name="Valid">Whether the check of its data passed</param>
/// <param name="Deleted">Whether its data mark is the deleted one</param>
public readonly record struct BitstreamSector(int  Cylinder, int Head, int Number, int SizeCode, int Occurrence,
                                              long FirstCell, long EndCell, bool Valid, bool Deleted);

/// <summary>Where the bits of a view come from</summary>
public enum BitstreamOrigin : byte
{
    /// <summary>Stored in the image</summary>
    Stored,
    /// <summary>Decoded from the flux of the image, in memory</summary>
    DecodedFromFlux
}

/// <summary>
///     The cells of a track with what the visualiser draws: which are clock and which data, where the sync marks and
///     fields are, which cells are weak and how well the revolutions agree on each. It holds no text: the window
///     says what each thing is.
/// </summary>
public sealed class BitstreamView
{
    const int BYTE_CELLS = 16;

    readonly BitstreamRegion[] _regions;
    readonly BitstreamSector[] _sectors;

    BitstreamView(BitstreamInfo info, byte[] bits, byte[] weak, byte[] agreement, int revolutions,
                  BitstreamOrigin origin, BitstreamSource[] sources, BitstreamRegion[] regions,
                  BitstreamSector[] sectors, int phase, bool clocked)
    {
        Info        = info;
        Bits        = bits;
        WeakMask    = weak;
        Agreement   = agreement;
        Revolutions = revolutions;
        Origin      = origin;
        Sources     = sources;
        _regions    = regions;
        _sectors    = sectors;
        Phase       = phase;
        HasClock    = clocked;

        if(weak is null) return;

        long weakCells = 0;

        for(long c = 0; c < info.BitLength; c++)
            if(IsWeak(c))
                weakCells++;

        WeakCells = weakCells;
    }

    /// <summary>Description of the track</summary>
    public BitstreamInfo Info { get; }

    /// <summary>Cells, most significant bit first</summary>
    public byte[] Bits { get; }

    /// <summary>Weak mask, one bit per cell; <c>null</c> if no cell is weak</summary>
    public byte[] WeakMask { get; }

    /// <summary>
    ///     For each cell, the share of the other revolutions, 0 to 100, that decided it as the track's bitstream has it;
    ///     255 where it is not known. <c>null</c> if no revolutions were compared.
    /// </summary>
    public byte[] Agreement { get; }

    /// <summary>Revolutions compared in <see cref="Agreement" />, the track's own included; 0 if none</summary>
    public int Revolutions { get; }

    /// <summary>Where the bits come from</summary>
    public BitstreamOrigin Origin { get; }

    /// <summary>Revolutions the bitstream was built from</summary>
    public BitstreamSource[] Sources { get; }

    /// <summary>Number of cells</summary>
    public uint Length => Info.BitLength;

    /// <summary>Number of weak cells</summary>
    public long WeakCells { get; }

    /// <summary>Whether cells are told apart as clock and data: FM and MFM encodings</summary>
    public bool HasClock { get; }

    /// <summary>The parity of the clock cells: those at an even distance from this one are clock, the rest data</summary>
    public int Phase { get; }

    /// <summary>Fields of the track, sorted and not overlapping</summary>
    public IReadOnlyList<BitstreamRegion> Regions => _regions;

    /// <summary>Sectors of the track, in the order they are on it</summary>
    public IReadOnlyList<BitstreamSector> Sectors => _sectors;

    /// <summary>Whether a cell holds a transition</summary>
    public bool this[long cell] => cell >= 0 && cell < Length && (Bits[cell >> 3] & 0x80 >> (int)(cell & 7)) != 0;

    /// <summary>Whether a cell is weak</summary>
    public bool IsWeak(long cell) => WeakMask != null && cell >= 0 && cell < Length && cell >> 3 < WeakMask.Length &&
                                     (WeakMask[cell >> 3] & 0x80 >> (int)(cell & 7)) != 0;

    /// <summary>Whether a cell is a clock cell; always <c>false</c> if <see cref="HasClock" /> is not</summary>
    public bool IsClock(long cell) => HasClock && (cell - Phase & 1) == 0;

    /// <summary>Agreement of a cell, as in <see cref="Agreement" />: 255 if not known</summary>
    public byte AgreementAt(long cell) => Agreement != null && cell >= 0 && cell < Agreement.Length
                                              ? Agreement[cell]
                                              : (byte)255;

    /// <summary>Index of the region that holds a cell, -1 if the cell is in a gap</summary>
    public int RegionAt(long cell)
    {
        int lo = 0, hi = _regions.Length - 1;

        while(lo <= hi)
        {
            int mid = (lo + hi) / 2;

            if(cell < _regions[mid].First)
                hi = mid - 1;
            else if(cell >= _regions[mid].End)
                lo = mid + 1;
            else
                return mid;
        }

        return -1;
    }

    /// <summary>Index of the first region that ends after a cell, <see cref="Regions" />.Count if none</summary>
    public int FirstRegionFrom(long cell)
    {
        int lo = 0, hi = _regions.Length;

        while(lo < hi)
        {
            int mid = (lo + hi) / 2;

            if(_regions[mid].End <= cell)
                lo = mid + 1;
            else
                hi = mid;
        }

        return lo;
    }

    /// <summary>
    ///     The byte whose data cells start in the group of 16 cells that holds a cell: the group is counted from the
    ///     start of the region the cell is in, or from the clock phase in a gap. Raw: an Amiga sector's long words are
    ///     stored as their odd bits and then their even ones, and this is what is stored.
    /// </summary>
    /// <param name="cell">Cell</param>
    /// <param name="first">First cell of the group, which may be before the cell's byte if it is not aligned</param>
    /// <returns>The byte the data cells of the group make</returns>
    public byte RawByte(long cell, out long first)
    {
        int  r     = RegionAt(cell);
        long start = r >= 0 ? _regions[r].First : Phase;

        first = start + Math.DivRem(cell - start, BYTE_CELLS, out long rem) * BYTE_CELLS;

        if(rem < 0) first -= BYTE_CELLS;

        int value = 0;

        for(int i = 0; i < 8; i++) value = value << 1 | (this[first + i * 2 + 1] ? 1 : 0);

        return (byte)value;
    }

    /// <summary>Index of the first sector with a number, -1 if none</summary>
    public int FindSector(int number)
    {
        for(int i = 0; i < _sectors.Length; i++)
            if(_sectors[i].Number == number)
                return i;

        return -1;
    }

    /// <summary>
    ///     Reads what a user typed to go to: a cell number, decimal or hexadecimal with a 0x prefix, or an s followed by
    ///     a sector number
    /// </summary>
    /// <param name="text">What was typed</param>
    /// <param name="cell">The cell, when it is a cell or a sector that is on the track</param>
    /// <param name="sector">The sector number asked for, -1 if a cell was</param>
    /// <returns>
    ///     <c>true</c> if it is a cell of the track or a sector found on it; <c>false</c> if it is neither
    /// </returns>
    public bool TryResolve(string text, out long cell, out int sector)
    {
        cell   = -1;
        sector = -1;

        text = text?.Trim() ?? "";

        if(text.Length == 0) return false;

        if(text[0] is 's' or 'S')
        {
            if(!int.TryParse(text[1..].Trim(), out sector) || sector < 0) return false;

            int found = FindSector(sector);

            if(found < 0) return false;

            cell = _sectors[found].FirstCell % Math.Max(1, Length);

            return true;
        }

        bool parsed = text.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
                          ? long.TryParse(text[2..], System.Globalization.NumberStyles.HexNumber, null, out cell)
                          : long.TryParse(text, out cell);

        if(!parsed || cell < 0 || cell >= Length)
        {
            cell = -1;

            return false;
        }

        return true;
    }

    /// <summary>Builds the view of a track</summary>
    /// <param name="info">Description of the track</param>
    /// <param name="bits">Its cells</param>
    /// <param name="weak">Weak mask, <c>null</c> if none</param>
    /// <param name="agreement">Agreement of each cell, <c>null</c> if not known</param>
    /// <param name="revolutions">Revolutions compared for <paramref name="agreement" /></param>
    /// <param name="origin">Where the bits come from</param>
    /// <param name="sources">Revolutions the bitstream is built from</param>
    /// <param name="decoder">Decoder that finds the fields, <c>null</c> if none reads the track</param>
    /// <returns>The view</returns>
    public static BitstreamView Create(BitstreamInfo info, byte[] bits, byte[] weak, byte[] agreement,
                                       int revolutions, BitstreamOrigin origin, BitstreamSource[] sources,
                                       IRecoverableDecoder decoder)
    {
        RecoverableField[] fields = decoder is null || info.BitLength == 0
                                        ? []
                                        : decoder.Fields(bits, info.BitLength).OrderBy(static f => f.FirstCell)
                                                 .ToArray();

        bool amiga   = decoder is AmigaDecoder;
        bool fm      = decoder?.Code.Family == EncodingFamily.Fm;
        bool clocked = decoder != null && decoder.Code.Family is EncodingFamily.Fm or EncodingFamily.Mfm;
        int  syncLen = amiga ? 32 : fm ? 0 : 48;

        // Clock cells fall on the first cell of every byte's pair; sync starts on one
        int phase = fields.Length > 0 ? (int)(Math.Abs(fields[0].FirstCell) & 1) : 0;

        List<(long first, long count, BitstreamRegionKind kind, int sector, bool valid)> parts = [];
        List<BitstreamSector>                                                            sectors = [];

        foreach(RecoverableField f in fields)
        {
            string[] key  = f.Key[..f.Key.IndexOf('#')].Split('/');
            int      nth  = int.Parse(f.Key[(f.Key.IndexOf('#') + 1)..]);
            int      index = sectors.Count;
            long     mark = f.DataCell - (amiga ? 0 : BYTE_CELLS);
            long     data = f.DataCell;
            long     end;

            if(amiga)
            {
                // Info and label, both checksums, then the data
                Add(parts, f.FirstCell, syncLen, BitstreamRegionKind.Sync, index, true);
                Add(parts, data, 20 * BYTE_CELLS, BitstreamRegionKind.AddressField, index, true);
                Add(parts, data + 20 * BYTE_CELLS, 8 * BYTE_CELLS, BitstreamRegionKind.DataCrc, index, f.Valid);
                Add(parts, data + 28 * BYTE_CELLS, 512 * BYTE_CELLS, BitstreamRegionKind.Data, index, f.Valid);
                end = data + 540 * BYTE_CELLS;
            }
            else
            {
                if(f.IdCell >= 0)
                {
                    Add(parts, f.IdCell, syncLen, BitstreamRegionKind.Sync, index, true);
                    Add(parts, f.IdCell + syncLen, BYTE_CELLS, BitstreamRegionKind.AddressMark, index, true);
                    Add(parts, f.IdCell + syncLen + BYTE_CELLS, 4 * BYTE_CELLS, BitstreamRegionKind.AddressField,
                        index, true);
                    Add(parts, f.IdCell + syncLen + 5 * BYTE_CELLS, 2 * BYTE_CELLS, BitstreamRegionKind.AddressCrc,
                        index, true);
                }

                Add(parts, f.FirstCell, mark - f.FirstCell, BitstreamRegionKind.Sync, index, true);
                Add(parts, mark, BYTE_CELLS, BitstreamRegionKind.DataMark, index, true);

                int bytes = Math.Max(0, f.Bytes.Length - 2);
                Add(parts, data, bytes * BYTE_CELLS, BitstreamRegionKind.Data, index, f.Valid);
                Add(parts, data + bytes * BYTE_CELLS, 2 * BYTE_CELLS, BitstreamRegionKind.DataCrc, index, f.Valid);
                end = data + (long)f.Bytes.Length * BYTE_CELLS;
            }

            sectors.Add(new BitstreamSector(int.Parse(key[0]), int.Parse(key[1]), int.Parse(key[2]), int.Parse(key[3]),
                                            nth, f.IdCell >= 0 ? f.IdCell : f.FirstCell, end, f.Valid,
                                            !amiga && f.Mark == 0xF8));
        }

        BitstreamRegion[] regions = Normalize(parts, info.BitLength);

        return new BitstreamView(info, bits, weak, agreement, revolutions, origin, sources ?? [], regions,
                                 sectors.ToArray(), phase, clocked);
    }

    static void Add(List<(long first, long count, BitstreamRegionKind kind, int sector, bool valid)> parts, long first,
                    long count, BitstreamRegionKind kind, int sector, bool valid)
    {
        if(count > 0) parts.Add((first, count, kind, sector, valid));
    }

    /// <summary>Wraps what runs past the index, sorts, and trims overlaps so every cell is in one region at most</summary>
    static BitstreamRegion[] Normalize(List<(long first, long count, BitstreamRegionKind kind, int sector, bool valid)> parts,
                                       uint length)
    {
        List<BitstreamRegion> wrapped = [];

        foreach((long first, long count, BitstreamRegionKind kind, int sector, bool valid) in parts)
        {
            if(length == 0) break;

            long start = (first % length + length) % length;

            if(start + count <= length)
                wrapped.Add(new BitstreamRegion(start, count, kind, sector, valid));
            else
            {
                wrapped.Add(new BitstreamRegion(start, length - start, kind, sector, valid));
                wrapped.Add(new BitstreamRegion(0, Math.Min(count - (length - start), start), kind, sector, valid));
            }
        }

        wrapped.Sort(static (x, y) => x.First.CompareTo(y.First));

        List<BitstreamRegion> result = [];
        long                  last   = 0;

        foreach(BitstreamRegion region in wrapped)
        {
            long first = Math.Max(region.First, last);
            long end   = region.End;

            if(end <= first) continue;

            result.Add(region with { First = first, Count = end - first });
            last = end;
        }

        return result.ToArray();
    }
}
