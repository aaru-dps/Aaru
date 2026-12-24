// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Read.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disc image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Reads 86Box floppy images (86F).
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
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Helpers;
using Aaru.Logging;

namespace Aaru.Images;

[SuppressMessage("ReSharper", "UnusedType.Global")]
public sealed partial class D86F
{
#region IWritableBitstreamImage Members

    /// <inheritdoc />
    public ErrorNumber Open(IFilter imageFilter)
    {
        Stream stream = imageFilter.GetDataForkStream();

        if(stream.Length < HEADER_SIZE + TABLE_ENTRIES * 2) return ErrorNumber.InvalidArgument;

        byte[] block = new byte[HEADER_SIZE];
        stream.Seek(0, SeekOrigin.Begin);
        stream.EnsureRead(block, 0, HEADER_SIZE);
        _header = Marshal.ByteArrayToStructureLittleEndian<Header>(block);

        int    sides   = _header.flags.HasFlag(DiskFlags.TwoSides) ? 2 : 1;
        int    entries = TABLE_ENTRIES / 2 * sides;
        byte[] table   = new byte[entries * 4];
        stream.EnsureRead(table, 0, table.Length);

        if(!IsValid(_header, BitConverter.ToUInt32(table, 0), stream.Length)) return ErrorNumber.InvalidArgument;

        DiskFlags flags = Effective(_header.flags, _header.version);

        AaruLogging.Debug(MODULE_NAME,
                          "Version {0}.{1:00}, flags 0x{2:X4}, {3} sides",
                          _header.version >> 8,
                          _header.version & 0xFF,
                          (ushort)_header.flags,
                          sides);

        // Sides of each track of a 96 tpi drive
        Dictionary<int, Stored?[]> stored = [];

        // Where each side ends: at the next one in the file, or at its end
        uint[] starts = Enumerable.Range(0, entries)
                                  .Select(e => BitConverter.ToUInt32(table, e * 4))
                                  .Where(static o => o != 0)
                                  .Order()
                                  .ToArray();

        for(int e = 0; e < entries; e++)
        {
            uint offset = BitConverter.ToUInt32(table, e * 4);

            if(offset == 0) continue;

            if(offset < HEADER_SIZE + table.Length || offset >= stream.Length)
            {
                AaruLogging.Debug(MODULE_NAME, "Entry {0} points outside the file", e);

                return ErrorNumber.InvalidArgument;
            }

            int     next = Array.BinarySearch(starts, offset) + 1;
            long    end  = next < starts.Length ? starts[next] : stream.Length;
            Stored? side = ReadTrack(stream, offset, end, flags);

            if(side is null)
            {
                AaruLogging.Debug(MODULE_NAME, "Entry {0} is cut short", e);

                return ErrorNumber.InvalidArgument;
            }

            if(!stored.TryGetValue(e / sides, out Stored?[] track)) stored[e / sides] = track = new Stored?[sides];

            track[e % sides] = side;
        }

        if(stored.Count == 0) return ErrorNumber.InvalidArgument;

        string thick = ThickLayout(stored, sides);

        if(thick is not null) AaruLogging.Debug(MODULE_NAME, "48 tpi disk, odd tracks {0}", thick);

        _tracks.Clear();

        foreach((int position, Stored?[] track) in stored)
        {
            if(thick is not null && position % 2 != 0) continue;

            ushort number = (ushort)(thick is null ? position : position / 2);

            stored.TryGetValue(position + 1, out Stored?[] pair);

            for(int h = 0; h < sides; h++)
            {
                if(track[h] is not { } side) continue;

                uint? pairOffset = thick is null ? null : pair?[h]?.Offset;

                _tracks[((uint)h, number)] = MakeTrack(side, (uint)h, number, flags, thick, pairOffset);
            }
        }

        _imageInfo.Application          = "86Box";
        _imageInfo.Version              = $"{_header.version >> 8}.{_header.version & 0xFF:00}";
        _imageInfo.ImageSize            = (ulong)stream.Length;
        _imageInfo.CreationTime         = imageFilter.CreationTime;
        _imageInfo.LastModificationTime = imageFilter.LastWriteTime;
        _imageInfo.MediaTitle           = Path.GetFileNameWithoutExtension(imageFilter.Filename);
        _imageInfo.MediaType            = MediaType.Unknown;
        _imageInfo.MetadataMediaType    = MetadataMediaType.BlockMedia;
        _imageInfo.Cylinders            = (uint)_tracks.Keys.Max(static k => k.track) + 1;
        _imageInfo.Heads                = (uint)sides;
        _imageInfo.Sectors              = 0;
        _imageInfo.SectorSize           = 0;

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber GetAllBitstreams(out List<BitstreamInfo> bitstreams)
    {
        bitstreams = _tracks.Values.Select(static t => t.Info).ToList();

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadBitstream(uint head, ushort track, byte subTrack, out BitstreamInfo info, out byte[] bits,
                                     out uint[] indexOffsets)
    {
        info         = default(BitstreamInfo);
        bits         = null;
        indexOffsets = null;

        if(subTrack != 0 || !_tracks.TryGetValue((head, track), out Track stored)) return ErrorNumber.SectorNotFound;

        info         = stored.Info;
        bits         = (byte[])stored.Bits.Clone();
        indexOffsets = [stored.Index];

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadBitstreamWeakMask(uint head, ushort track, byte subTrack, out byte[] mask)
    {
        mask = null;

        if(subTrack != 0 || !_tracks.TryGetValue((head, track), out Track stored)) return ErrorNumber.SectorNotFound;

        if(stored.Weak is null) return ErrorNumber.NoData;

        mask = (byte[])stored.Weak.Clone();

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadBitstreamCellTimes(uint head, ushort track, byte subTrack, out BitstreamCellRun[] runs)
    {
        runs = null;

        if(subTrack != 0 || !_tracks.TryGetValue((head, track), out Track stored)) return ErrorNumber.SectorNotFound;

        if(stored.CellTimes is null) return ErrorNumber.NoData;

        runs = (BitstreamCellRun[])stored.CellTimes.Clone();

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadBitstreamSources(uint head, ushort track, byte subTrack, out BitstreamSource[] sources)
    {
        sources = null;

        return subTrack == 0 && _tracks.ContainsKey((head, track)) ? ErrorNumber.NoData : ErrorNumber.SectorNotFound;
    }

    /// <inheritdoc />
    public ErrorNumber ReadBitstreamProvenance(uint head, ushort track, byte subTrack, out string provenance)
    {
        provenance = null;

        if(subTrack != 0 || !_tracks.TryGetValue((head, track), out Track stored)) return ErrorNumber.SectorNotFound;

        provenance = stored.Provenance;

        return provenance is null ? ErrorNumber.NoData : ErrorNumber.NoError;
    }

#endregion

    /// <summary>
    ///     Reads a side of a track as the file stores it, null if the file ends before its flags and index
    /// </summary>
    static Stored? ReadTrack(Stream stream, uint offset, long end, DiskFlags flags)
    {
        bool   hasExtra = flags.HasFlag(DiskFlags.ExtraBitCells);
        int    head     = hasExtra ? 10 : 6;
        byte[] fields   = new byte[head];

        if(offset + head > stream.Length) return null;

        stream.Seek(offset, SeekOrigin.Begin);
        stream.EnsureRead(fields, 0, head);

        ushort trackFlags = BitConverter.ToUInt16(fields, 0);
        int?   extra      = hasExtra ? BitConverter.ToInt32(fields, 2) : null;
        uint   index      = BitConverter.ToUInt32(fields, hasExtra ? 6 : 2);

        // 86Box keeps a count added to the nominal length within ±32768
        if(extra is not null && !TotalCount(flags)) extra = Math.Clamp(extra.Value, -MAX_EXTRA_CELLS, MAX_EXTRA_CELLS);

        int  arrayBytes = ArrayBytes(flags, extra ?? 0);
        long dataStart  = offset + head;

        // A track may be shorter than 86Box reads, at the end of the file or written by other tools to whole bytes
        byte[] bits = ReadUpTo(stream, dataStart, arrayBytes);

        byte[] surface = flags.HasFlag(DiskFlags.SurfaceData) ? ReadUpTo(stream, dataStart + arrayBytes, arrayBytes)
                                                               : null;

        if(flags.HasFlag(DiskFlags.ReverseEndianness))
        {
            SwapPairs(bits);

            if(surface is not null) SwapPairs(surface);
        }

        uint               baseRate  = 0;
        BitstreamCellRun[] cellTimes = null;

        if((trackFlags & 7) == RATE_VARIABLE)
        {
            long table = dataStart + (long)arrayBytes * (surface is null ? 1 : 2);
            (baseRate, cellTimes) = ReadClockTable(stream, table);
        }

        long cells = TotalCount(flags) ? Math.Max(extra ?? 0, 0)
                                       : NominalCells(trackFlags, flags, baseRate) + (long)(extra ?? 0);

        cells = Math.Clamp(cells, 0, (long)bits.Length * 8);

        long room = (end - dataStart) / (surface is null ? 1 : 2);

        return new Stored
        {
            Offset    = offset,
            Room      = (int)Math.Clamp(room, 0, arrayBytes),
            Flags     = trackFlags,
            Extra     = extra,
            Index     = index,
            BitLength = (uint)cells,
            Bits      = bits,
            Surface   = surface,
            BaseRate  = baseRate,
            CellTimes = cellTimes
        };
    }

    /// <summary>Reads up to <paramref name="count" /> bytes at an offset, fewer if the file ends first</summary>
    static byte[] ReadUpTo(Stream stream, long offset, int count)
    {
        int    available = (int)Math.Clamp(stream.Length - offset, 0, count);
        byte[] buffer    = new byte[available];

        if(available == 0) return buffer;

        stream.Seek(offset, SeekOrigin.Begin);
        stream.EnsureRead(buffer, 0, available);

        return buffer;
    }

    /// <summary>
    ///     Reads the table of a variable bit rate track: its base rate in cells per second, then the cells where the
    ///     clock changes and, in 16.16 fixed point, how much faster it runs from there on (0 for the base rate); the
    ///     clock at the end of the track runs on past the index, up to the first change
    /// </summary>
    /// <returns>The base rate and the cell time runs, null if the clock never changes</returns>
    static (uint baseRate, BitstreamCellRun[] runs) ReadClockTable(Stream stream, long offset)
    {
        if(offset + 8 > stream.Length) return (0, null);

        byte[] head = new byte[8];
        stream.Seek(offset, SeekOrigin.Begin);
        stream.EnsureRead(head, 0, 8);

        uint baseRate = BitConverter.ToUInt32(head, 0);
        long count    = Math.Min(BitConverter.ToUInt32(head, 4), MAX_CLOCK_EVENTS);

        count = Math.Min(count, (stream.Length - offset - 8) / 8);

        if(baseRate == 0 || count <= 0) return (baseRate, null);

        byte[] events = new byte[count * 8];
        stream.EnsureRead(events, 0, events.Length);

        (uint cell, uint multiplier)[] changes = Enumerable.Range(0, (int)count)
                                                           .Select(i => (BitConverter.ToUInt32(events, i * 8),
                                                                         BitConverter.ToUInt32(events, i * 8 + 4)))
                                                           .OrderBy(static c => c.Item1)
                                                           .ToArray();

        double nominal = PICOSECONDS_PER_SECOND / baseRate;

        ulong Time(uint multiplier) => multiplier == 0
                                           ? (ulong)Math.Round(nominal)
                                           : (ulong)Math.Round(Math.Clamp(nominal * CLOCK_ONE / multiplier,
                                                                          nominal / 4,
                                                                          nominal * 4));

        List<BitstreamCellRun> runs = [];

        if(changes[0].cell > 0)
            runs.Add(new BitstreamCellRun
            {
                FirstCell = 0,
                CellTime  = Time(changes[^1].multiplier)
            });

        foreach((uint cell, uint multiplier) in changes)
        {
            BitstreamCellRun run = new()
            {
                FirstCell = cell,
                CellTime  = Time(multiplier)
            };

            if(runs.Count > 0 && runs[^1].FirstCell == cell)
                runs[^1] = run;
            else if(runs.Count == 0 || runs[^1].CellTime != run.CellTime) runs.Add(run);
        }

        return (baseRate, runs.ToArray());
    }

    /// <summary>
    ///     How the image stores a 48 tpi disk, as 86Box sees it with a 96 tpi drive: each odd track the same as the
    ///     even one before it ("doubled"), or empty ("blank"); null for a 96 tpi disk
    /// </summary>
    static string ThickLayout(Dictionary<int, Stored?[]> stored, int sides)
    {
        int  last    = stored.Keys.Max();
        bool doubled = false;
        bool blank   = false;

        if(last < 1) return null;

        // Some even track must hold cells
        if(!stored.Where(static s => s.Key % 2 == 0).Any(s => s.Value.Any(static t => t is { } side && !IsBlank(side))))
            return null;

        for(int position = 1; position <= last; position += 2)
        {
            stored.TryGetValue(position,     out Stored?[] odd);
            stored.TryGetValue(position - 1, out Stored?[] even);

            for(int h = 0; h < sides; h++)
            {
                Stored? o = odd?[h];
                Stored? e = even?[h];

                if(o is null) continue;

                if(IsBlank(o.Value))
                {
                    blank = true;

                    continue;
                }

                if(e is null || !Same(o.Value, e.Value)) return null;

                doubled = true;
            }
        }

        return doubled ? "doubled" : blank ? "blank" : null;
    }

    /// <summary>Whether a side has no cell set and no surface cell set: an unformatted, empty track</summary>
    static bool IsBlank(Stored side) =>
        side.Bits.All(static b => b == 0) && (side.Surface is null || side.Surface.All(static b => b == 0));

    /// <summary>Whether two sides are stored the same</summary>
    static bool Same(Stored a, Stored b) => a.Flags     == b.Flags     &&
                                            a.Extra     == b.Extra     &&
                                            a.Index     == b.Index     &&
                                            a.BitLength == b.BitLength &&
                                            a.BaseRate  == b.BaseRate  &&
                                            a.Bits.AsSpan().SequenceEqual(b.Bits) &&
                                            (a.Surface ?? []).AsSpan().SequenceEqual(b.Surface ?? []);

    /// <summary>
    ///     What a side's cells hold past its length, up to the room it has, if anything is set there: the bytes from
    ///     the one with its last cell, in hexadecimal. Kept to write the image back as it was.
    /// </summary>
    static string Tail(Stored side)
    {
        int first = (int)(side.BitLength / 8);
        int end   = Math.Min(side.Room, side.Bits.Length);

        if(first >= end) return null;

        byte[] tail = side.Bits[first..end];

        if(side.BitLength % 8 != 0) tail[0] &= (byte)(0xFF >> (int)(side.BitLength % 8));

        return tail.All(static b => b == 0) ? null : Convert.ToHexString(side.Bits[first..end]);
    }

    /// <summary>A side as a bitstream</summary>
    Track MakeTrack(Stored side, uint head, ushort track, DiskFlags flags, string thick, uint? pairOffset)
    {
        TrackEncoding encoding = EncodingOf(side.Flags);
        int           length   = (int)((side.BitLength + 7) / 8);
        byte[]        bits     = side.Bits[..length];

        if(side.BitLength % 8 != 0) bits[^1] &= (byte)(0xFF << (int)(8 - side.BitLength % 8));

        byte[] weak = null;

        if(side.Surface is not null)
        {
            weak = new byte[length];
            Array.Copy(side.Surface, weak, Math.Min(length, side.Surface.Length));

            if(side.BitLength % 8 != 0 && length > 0) weak[^1] &= (byte)(0xFF << (int)(8 - side.BitLength % 8));

            if(weak.All(static b => b == 0)) weak = null;
        }

        uint hz = (side.Flags & 7) == RATE_VARIABLE && side.BaseRate != 0
                      ? side.BaseRate
                      : CodeHz((side.Flags & 7) == RATE_VARIABLE
                                   ? NearestCode(side.BaseRate, encoding)
                                   : side.Flags & 7,
                               encoding);

        return new Track
        {
            Info = new BitstreamInfo
            {
                Head            = head,
                Track           = track,
                SubTrack        = 0,
                Construction    = BitstreamConstruction.Imported,
                Encoding        = ToFloppyEncoding(encoding, flags),
                Flags           = weak is null ? BitstreamFlags.None : BitstreamFlags.HasWeakMask,
                BitLength       = side.BitLength,
                NominalCellTime = (ulong)Math.Round(PICOSECONDS_PER_SECOND / hz),
                IndexCount      = 1,
                Agreement       = 0xFFFF,
                CellRunCount    = (uint)(side.CellTimes?.Length ?? 0)
            },
            Bits       = bits,
            Weak       = weak,
            Index      = side.BitLength == 0 ? 0 : side.Index % side.BitLength,
            CellTimes  = side.CellTimes,
            Provenance = MakeProvenance(_header.version, _header.flags, side.Flags, side.Extra, thick, side.Offset,
                                        pairOffset, Tail(side), side.Room < ArrayBytes(flags, side.Extra ?? 0)
                                                                    ? side.Room
                                                                    : null)
        };
    }
}