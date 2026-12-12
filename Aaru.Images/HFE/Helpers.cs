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
using Aaru.Localization;


using System;
using System.Globalization;
using System.Linq;
using System.Text.Json;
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