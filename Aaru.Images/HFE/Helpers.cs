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
                      header.formatRevision + 1,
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

            return header.signature.SequenceEqual(_signature) && header.formatRevision == REVISION_1 ? header : null;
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
}