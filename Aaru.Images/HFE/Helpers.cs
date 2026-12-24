// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Helpers.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disc image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Contains helpers for HxC Floppy Emulator (HFE) images.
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
using System.Globalization;
using System.Linq;
using System.Text.Json;
using Aaru.Flux.Decoders;
using Aaru.Flux.Recovery;
using Aaru.Helpers;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;

namespace Aaru.Images;

public sealed partial class HFE
{
    /// <summary>Encoding of a track from HxC's number. Those with no equivalent are Unknown.</summary>
    static FloppyEncoding ToFloppyEncoding(HfeEncoding encoding) => encoding switch
                                                                    {
                                                                        HfeEncoding.IsoIbmMfm => FloppyEncoding.Mfm,
                                                                        HfeEncoding.AmigaMfm => FloppyEncoding.AmigaMfm,
                                                                        HfeEncoding.IsoIbmFm => FloppyEncoding.Fm,
                                                                        HfeEncoding.TycomFm => FloppyEncoding.Fm,
                                                                        HfeEncoding.HeathkitFm => FloppyEncoding.Fm,
                                                                        HfeEncoding.EmuFm => FloppyEncoding.EmuFm,
                                                                        HfeEncoding.ArburgData => FloppyEncoding
                                                                           .ArburgData,
                                                                        HfeEncoding.ArburgSystem => FloppyEncoding
                                                                           .ArburgSys,
                                                                        HfeEncoding.DecRx02M2fm => FloppyEncoding
                                                                           .M2fmDec,
                                                                        HfeEncoding.Aed6200pMfm => FloppyEncoding
                                                                           .Aed6200P,
                                                                        _ => FloppyEncoding.Unknown
                                                                    };

    /// <summary>HxC's number for an encoding. Those HxC does not have are Unknown.</summary>
    static HfeEncoding ToHfeEncoding(FloppyEncoding encoding) => encoding switch
                                                                 {
                                                                     FloppyEncoding.Mfm        => HfeEncoding.IsoIbmMfm,
                                                                     FloppyEncoding.AmigaMfm   => HfeEncoding.AmigaMfm,
                                                                     FloppyEncoding.Fm         => HfeEncoding.IsoIbmFm,
                                                                     FloppyEncoding.EmuFm      => HfeEncoding.EmuFm,
                                                                     FloppyEncoding.ArburgData => HfeEncoding.ArburgData,
                                                                     FloppyEncoding.ArburgSys => HfeEncoding.ArburgSystem,
                                                                     FloppyEncoding.M2fmDec => HfeEncoding.DecRx02M2fm,
                                                                     FloppyEncoding.Aed6200P => HfeEncoding.Aed6200pMfm,

                                                                     // HxC has no Atari encodings: FM and MFM cells
                                                                     FloppyEncoding.AtariFm  => HfeEncoding.IsoIbmFm,
                                                                     FloppyEncoding.AtariMfm => HfeEncoding.IsoIbmMfm,
                                                                     _ => HfeEncoding.Unknown
                                                                 };

    /// <summary>
    ///     The version of an HFE header: 1 and 2 (HxC's "Rev 2", the layout of version 1) under the signature
    ///     "HXCPICFE", 3 under "HXCHFEV3"; 0 if it is not an HFE header, or has no tracks, sides or bit rate
    /// </summary>
    static int HeaderVersion(Header header)
    {
        if(header.signature is null || header.numberOfTracks == 0 || header.numberOfSides is 0 or > 2 ||
           header.bitRate == 0)
            return 0;

        if(header.signature.SequenceEqual(_signature))
        {
            return header.formatRevision switch
                   {
                       REVISION_1 => 1,
                       REVISION_2 => 2,
                       _          => 0
                   };
        }

        return header.signature.SequenceEqual(_signatureV3) && header.formatRevision == REVISION_1 ? 3 : 0;
    }

    /// <summary>Cell time in picoseconds of the argument of a version 3 bit rate opcode</summary>
    static ulong OpcodeCellTime(byte divisor) => (divisor * 1_000_000_000_000UL + EMULATOR_CLOCK / 2) / EMULATOR_CLOCK;

    /// <summary>
    ///     The cells of a side of a version 3 track, read as HxC reads them: opcodes are bytes at a byte boundary whose
    ///     first four cells are set. An index opcode puts an index pulse at the next cell, a bit rate one changes the
    ///     cell time from the next cell, a skip one leaves out the first cells of the byte after it, and a random one
    ///     is eight cells, or those a skip left, of weak bits, stored as no flux.
    /// </summary>
    /// <param name="side">Bytes of the side, first cell in the most significant bit</param>
    /// <param name="headerCellTime">Cell time of the header's bit rate, in picoseconds</param>
    /// <param name="bitLength">Cells of the track</param>
    /// <param name="weak">Weak mask, <c>null</c> if the track has no random opcode</param>
    /// <param name="index">Cells at which index pulses fall, <c>null</c> if the track has no index opcode</param>
    /// <param name="runs">Cell time runs, <c>null</c> if the cell time does not change along the track</param>
    /// <param name="nominalCellTime">Cell time of the track: of its first cells, or the header's</param>
    /// <returns>The cells, most significant bit first</returns>
    static byte[] DecodeOpcodes(byte[] side, ulong headerCellTime, out uint bitLength, out byte[] weak,
                                out uint[] index, out BitstreamCellRun[] runs, out ulong nominalCellTime)
    {
        byte[]                 cells     = new byte[side.Length];
        byte[]                 mask      = new byte[side.Length];
        List<uint>             pulses    = [];
        List<BitstreamCellRun> rates     = [];
        bool                   anyWeak   = false;
        uint                   length    = 0;
        int                    skip      = 0;

        void Append(int value, int count, bool random)
        {
            for(int b = count - 1; b >= 0; b--)
            {
                if((value >> b & 1) != 0) cells[length >> 3] |= (byte)(0x80 >> (int)(length & 7));

                if(random) mask[length >> 3] |= (byte)(0x80 >> (int)(length & 7));

                length++;
            }
        }

        for(int i = 0; i < side.Length; i++)
        {
            byte b = side[i];

            if((b & OPCODE_MASK) != OPCODE_MASK)
            {
                Append(b, 8 - skip, false);
                skip = 0;

                continue;
            }

            switch(b)
            {
                case SETINDEX_OPCODE:
                    pulses.Add(length);

                    break;
                case SETBITRATE_OPCODE when i + 1 < side.Length:
                    // A divisor of 0 is ignored, as HxC does
                    if(side[++i] != 0)
                    {
                        // A change at the same cell replaces the one before
                        if(rates.Count > 0 && rates[^1].FirstCell == length) rates.RemoveAt(rates.Count - 1);

                        rates.Add(new BitstreamCellRun
                        {
                            FirstCell = length,
                            CellTime  = OpcodeCellTime(side[i])
                        });
                    }

                    break;
                case SKIPBITS_OPCODE when i + 1 < side.Length:
                    skip = side[++i] & 7;

                    break;
                case RAND_OPCODE:
                    Append(0, 8 - skip, true);
                    skip    = 0;
                    anyWeak = true;

                    break;

                // NOP, and opcodes HxC does not know, do nothing
            }
        }

        bitLength       = length;
        weak            = anyWeak ? mask[..(int)((length + 7) / 8)] : null;
        index           = pulses.Count > 0 ? pulses.Where(p => p < length).ToArray() : null;
        nominalCellTime = rates.Count > 0 && rates[0].FirstCell == 0 ? rates[0].CellTime : headerCellTime;

        if(index is { Length: 0 }) index = null;

        // Runs only when the cell time changes along the track, consecutive ones of the same time merged
        List<BitstreamCellRun> merged = [];

        foreach(BitstreamCellRun run in rates.Where(r => r.FirstCell < length))
        {
            ulong current = merged.Count > 0 ? merged[^1].CellTime : nominalCellTime;

            if(run.CellTime == current) continue;

            if(merged.Count == 0 && run.FirstCell > 0)
            {
                merged.Add(new BitstreamCellRun
                {
                    FirstCell = 0,
                    CellTime  = nominalCellTime
                });
            }

            merged.Add(run);
        }

        runs = merged.Count > 0 ? merged.ToArray() : null;

        return cells[..(int)((length + 7) / 8)];
    }

    /// <summary>Reverses the bit order of every byte: HFE stores the first cell in the least significant bit.</summary>
    static void ReverseBits(byte[] buffer)
    {
        for(int i = 0; i < buffer.Length; i++)
        {
            byte b = buffer[i];
            b         = (byte)((b & 0xF0) >> 4 | (b & 0x0F) << 4);
            b         = (byte)((b & 0xCC) >> 2 | (b & 0x33) << 2);
            buffer[i] = (byte)((b & 0xAA) >> 1 | (b & 0x55) << 1);
        }
    }

    /// <summary>Cells of a bitstream starting at a cell, wrapping at its end, most significant bit first.</summary>
    /// <summary>
    ///     A track's cells made <paramref name="target" /> long, as a drive writing the track would: cells added inside
    ///     its longest gap, so a field across the index still reads across the join of the end to the start, as it
    ///     does not when the track is only padded at its end. The gap is the longest stretch no field covers, as the
    ///     decoders of the track's encoding find them, else, for encodings none reads, the longest stretch whose cells
    ///     repeat every 16, a run of one byte. Each cell added is a 0 after a 1 that starts a run of one or two zeros,
    ///     so no run exceeds three and the encoding stays valid, spread through the middle of the gap. A track without
    ///     such a gap is padded at its end.
    /// </summary>
    /// <param name="bits">Cells, most significant bit first</param>
    /// <param name="length">Cells of the track</param>
    /// <param name="target">Cells it must have, not fewer than <paramref name="length" /></param>
    /// <returns>The cells, <paramref name="target" /> long</returns>
    internal static byte[] Fit(byte[] bits, uint length, uint target)
    {
        byte[] fitted = new byte[(target + 7) / 8];

        bool Cell(long i) => (bits[i % length >> 3] & 0x80 >> (int)(i % length & 7)) != 0;

        int add = (int)(target - length);

        (long gapStart, long gapLength) = FieldGap(bits, length) ?? PeriodicGap(bits, length);

        // Where the cells go: after a 1 that starts a run of one or two zeros, spread through the middle half of the
        // gap
        List<long> places = [];

        if(add > 0 && gapLength >= 64 + add * 32)
        {
            long from = gapStart + gapLength / 4;
            long step = gapLength / 2 / add;

            for(int k = 0; k < add; k++)
            {
                for(long i = from + k * step; i < gapStart + gapLength - 4; i++)
                {
                    if(!Cell(i) || Cell(i + 1)) continue;

                    if(Cell(i + 2) || Cell(i + 3))
                    {
                        places.Add((i + 1) % length);

                        break;
                    }
                }
            }
        }

        if(places.Count < add) places.Clear();

        places.Sort();

        long to = 0;
        int  p  = 0;

        for(long i = 0; i < length && to < target; i++)
        {
            if(p < places.Count && i == places[p])
            {
                to++;
                p++;
            }

            if(Cell(i)) fitted[to >> 3] |= (byte)(0x80 >> (int)(to & 7));

            to++;
        }

        return fitted;
    }

    /// <summary>
    ///     The longest stretch of a track no field covers, as the floppy decoders find them, wrapping the index
    /// </summary>
    static (long start, long length)? FieldGap(byte[] bits, uint length)
    {
        bool[] covered = new bool[length];
        bool   any     = false;

        foreach(IRecoverableDecoder decoder in FloppyDecoders.All())
        {
            foreach(RecoverableField field in decoder.Fields(bits, length))
            {
                long from = field.IdCell >= 0 ? Math.Min(field.IdCell, field.FirstCell) : field.FirstCell;
                long to   = field.DataCell + (long)field.Bytes.Length * field.ByteCells;

                for(long c = from; c < to && c - from < length; c++) covered[c % length] = true;

                any = true;
            }
        }

        if(!any) return null;

        // Longest run of uncovered cells, around the index too
        long bestStart = 0, bestLength = 0, start = -1;

        for(long i = 0; i < length * 2; i++)
        {
            if(covered[i % length])
            {
                start = -1;

                continue;
            }

            if(start < 0) start = i;

            if(i - start + 1 > bestLength && i - start + 1 <= length)
            {
                bestStart  = start;
                bestLength = i - start + 1;
            }
        }

        return (bestStart, bestLength);
    }

    /// <summary>The longest stretch of cells equal to those 16 after them, a run of one byte</summary>
    static (long start, long length) PeriodicGap(byte[] bits, uint length)
    {
        bool Cell(long i) => (bits[i >> 3] & 0x80 >> (int)(i & 7)) != 0;

        long gapStart = 0, gapLength = 0, runStart = 0;

        for(long i = 0; i + 16 < length; i++)
        {
            if(Cell(i) == Cell(i + 16))
            {
                if(i - runStart + 1 > gapLength)
                {
                    gapStart  = runStart;
                    gapLength = i - runStart + 1;
                }

                continue;
            }

            runStart = i + 1;
        }

        return (gapStart, gapLength);
    }

    static byte[] Rotate(byte[] bits, uint bitLength, uint first)
    {
        byte[] rotated = new byte[(bitLength + 7) / 8];

        for(uint i = 0; i < bitLength; i++)
        {
            uint source = (first + i) % bitLength;

            if((bits[source >> 3] & 0x80 >> (int)(source & 7)) != 0) rotated[i >> 3] |= (byte)(0x80 >> (int)(i & 7));
        }

        return rotated;
    }

    /// <summary>
    ///     The provenance of the bitstreams of an image read: its format, the meaning of its header and the header itself,
    ///     as a JSON object. Writing an HFE image from them restores that header.
    /// </summary>
    static string MakeProvenance(Header header, int padPattern, ushort firstTrackBlock) =>
        string.Format(CultureInfo.InvariantCulture,
                      "{{\"format\":\"HFE\",\"version\":{0},\"bitRate\":{1},\"rpm\":{2},\"interfaceMode\":{3}," +
                      "\"trackEncoding\":{4},\"singleStep\":{5},\"writeAllowed\":{6},\"header\":\"{7}\"," +
                      "\"firstTrackBlock\":{8}{9}}}",
                      HeaderVersion(header),
                      header.bitRate,
                      header.rpm,
                      (byte)header.interfaceMode,
                      (byte)header.trackEncoding,
                      header.singleStep != 0 ? "true" : "false",
                      header.writeAllowed != 0 ? "true" : "false",
                      Convert.ToHexString(Marshal.StructureToByteArrayLittleEndian(header)),
                      firstTrackBlock,
                      padPattern < 0
                          ? ""
                          : string.Format(CultureInfo.InvariantCulture, ",\"padPattern\":{0}", padPattern));

    /// <summary>The header of the HFE image a provenance string says the bitstream was imported from, if any.</summary>
    /// <param name="provenance">Provenance string</param>
    /// <param name="padPattern">
    ///     The two bytes, first in the low byte, that image filled the end of its tracks with, -1 if not known
    /// </param>
    /// <param name="firstTrackBlock">The block where that image's first track started, 0 if not known</param>
    static Header? HeaderFromProvenance(string provenance, out int padPattern, out ushort firstTrackBlock)
    {
        padPattern      = -1;
        firstTrackBlock = 0;

        if(string.IsNullOrEmpty(provenance)) return null;

        try
        {
            using JsonDocument document = JsonDocument.Parse(provenance);
            JsonElement        root     = document.RootElement;

            if(root.ValueKind != JsonValueKind.Object                                       ||
               !root.TryGetProperty("format", out JsonElement format)                       ||
               format.ValueKind != JsonValueKind.String || format.GetString() != "HFE"       ||
               !root.TryGetProperty("header", out JsonElement hex)                          ||
               hex.ValueKind != JsonValueKind.String)
                return null;

            byte[] bytes = Convert.FromHexString(hex.GetString() ?? "");

            if(bytes.Length != Marshal.SizeOf<Header>()) return null;

            Header header = Marshal.ByteArrayToStructureLittleEndian<Header>(bytes);

            if(root.TryGetProperty("padPattern", out JsonElement pad) && pad.TryGetUInt16(out ushort padValue))
                padPattern = padValue;

            if(root.TryGetProperty("firstTrackBlock", out JsonElement first) && first.TryGetUInt16(out ushort block))
                firstTrackBlock = block;

            return HeaderVersion(header) != 0 ? header : null;
        }
        catch(JsonException)
        {
            return null;
        }
        catch(FormatException)
        {
            return null;
        }
    }

    /// <summary>Whether any of the first cells of a mask is set</summary>
    static bool AnyCell(byte[] mask, uint length)
    {
        for(uint i = 0; i < length && i >> 3 < mask.Length; i += 8)
        {
            byte bits = mask[i >> 3];

            if(length - i < 8) bits &= (byte)(0xFF << (int)(8 - (length - i)));

            if(bits != 0) return true;
        }

        return false;
    }

    /// <summary>Cell time runs of a track turned to start at one of its cells</summary>
    /// <param name="runs">Runs, by increasing first cell</param>
    /// <param name="nominal">Cell time of the cells before the first run</param>
    /// <param name="length">Cells of the track</param>
    /// <param name="first">Cell that becomes the first</param>
    static BitstreamCellRun[] RotateRuns(BitstreamCellRun[] runs, ulong nominal, uint length, uint first)
    {
        ulong TimeAt(uint cell)
        {
            ulong time = nominal;

            foreach(BitstreamCellRun run in runs)
            {
                if(run.FirstCell > cell) break;

                time = run.CellTime;
            }

            return time;
        }

        List<BitstreamCellRun> rotated = [];

        IEnumerable<uint> starts = runs.Where(r => r.FirstCell < length)
                                       .Select(r => (r.FirstCell + length - first) % length)
                                       .Append(0u)
                                       .Distinct()
                                       .Order();

        foreach(uint start in starts)
        {
            ulong time = TimeAt((start + first) % length);

            if(rotated.Count > 0 && rotated[^1].CellTime == time) continue;

            rotated.Add(new BitstreamCellRun
            {
                FirstCell = start,
                CellTime  = time
            });
        }

        return rotated.ToArray();
    }

    /// <summary>Argument of a version 3 bit rate opcode for a cell time in picoseconds, the nearest HxC has</summary>
    static byte OpcodeDivisor(ulong cellTime) =>
        (byte)Math.Clamp((cellTime * EMULATOR_CLOCK + 500_000_000_000UL) / 1_000_000_000_000UL, 1UL, 255UL);

    /// <summary>
    ///     A side of a version 3 track, first cell in the most significant bit: the index and bit rate at its start, as
    ///     HxC writes them, then its cells. Index pulses and bit rate changes along it go before their cell, and weak
    ///     cells are random opcodes. Opcodes go at byte boundaries, so cells are put in place with skip opcodes, which
    ///     leave out the first cells of the byte after them: before a cell an opcode goes at, at the end of the track,
    ///     and in a byte whose first four cells are set, which would read as an opcode (FM and GCR have those). The
    ///     cells left out are no flux, so that byte is never an opcode.
    /// </summary>
    static byte[] EncodeVersion3(Track track)
    {
        uint       length = track.Info.BitLength;
        byte[]     bits   = track.Bits;
        byte[]     weak   = track.Weak;
        uint[]     index  = track.Index ?? [0];
        List<byte> side   = new((int)(length / 8 + 64));

        List<(uint cell, byte divisor)> rates = [(0, OpcodeDivisor(track.Info.NominalCellTime))];

        if(track.Runs is not null)
        {
            rates = track.Runs.Where(r => r.FirstCell < length)
                         .Select(static r => (r.FirstCell, OpcodeDivisor(r.CellTime)))
                         .ToList();
        }

        if(rates.Count == 0 || rates[0].cell != 0) rates.Insert(0, (0, OpcodeDivisor(track.Info.NominalCellTime)));

        bool Cell(uint i) => (bits[i >> 3] & 0x80 >> (int)(i & 7)) != 0;
        bool Weak(uint i) => weak is not null && (weak[i >> 3] & 0x80 >> (int)(i & 7)) != 0;

        int  pulse = 0, rate = 0;
        uint at    = 0;

        while(true)
        {
            while(pulse < index.Length && index[pulse] <= at)
            {
                if(index[pulse] == at) side.Add(SETINDEX_OPCODE);

                pulse++;
            }

            while(rate < rates.Count && rates[rate].cell <= at)
            {
                // The last change for a cell is the one that holds
                if(rate + 1 >= rates.Count || rates[rate + 1].cell > at)
                {
                    side.Add(SETBITRATE_OPCODE);
                    side.Add(rates[rate].divisor);
                }

                rate++;
            }

            if(at >= length) break;

            uint next = length;

            if(pulse < index.Length) next = Math.Min(next, index[pulse]);

            if(rate < rates.Count) next = Math.Min(next, rates[rate].cell);

            bool random = Weak(at);
            uint end    = at + 1;

            while(end < next && Weak(end) == random) end++;

            if(random)
            {
                for(; end - at >= 8; at += 8) side.Add(RAND_OPCODE);

                if(end > at)
                {
                    side.Add(SKIPBITS_OPCODE);
                    side.Add((byte)(8 - (end - at)));
                    side.Add(RAND_OPCODE);
                    at = end;
                }

                continue;
            }

            while(at < end)
            {
                uint count = Math.Min(8, end - at);
                int  value = 0;

                for(uint i = 0; i < count; i++) value = value << 1 | (Cell(at + i) ? 1 : 0);

                if(count == 8 && (value & OPCODE_MASK) != OPCODE_MASK)
                {
                    side.Add((byte)value);
                    at += 8;

                    continue;
                }

                // Fewer cells than a byte, or a byte that reads as an opcode: seven of its cells after one left out
                if(count == 8)
                {
                    count =   7;
                    value >>= 1;
                }

                side.Add(SKIPBITS_OPCODE);
                side.Add((byte)(8 - count));
                side.Add((byte)value);
                at += count;
            }
        }

        return side.ToArray();
    }

    /// <summary>
    ///     The version written: the one asked for; else 3 if a track needs it, else the version of the HFE image the
    ///     bitstreams were imported from, if they fit it, else 1
    /// </summary>
    int ChooseVersion()
    {
        if(_writeVersion != 0) return _writeVersion;

        if(_needsVersion3) return 3;

        int imported = HeaderFromProvenance(_tracks.Values.First().Provenance, out _, out _) is { } original
                           ? HeaderVersion(original)
                           : 1;

        return imported == 3 && _unfitForVersion3 ? 1 : imported;
    }
}