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

    /// <summary>The provenance of the bitstreams of an image read: its format and header, as a JSON object.</summary>
    static string MakeProvenance(Header header) =>
        string.Format(CultureInfo.InvariantCulture,
                      "{{\"format\":\"HFE\",\"version\":{0},\"bitRate\":{1},\"rpm\":{2},\"interfaceMode\":{3}," +
                      "\"trackEncoding\":{4},\"singleStep\":{5},\"writeAllowed\":{6}}}",
                      header.formatRevision + 1,
                      header.bitRate,
                      header.rpm,
                      (byte)header.interfaceMode,
                      (byte)header.trackEncoding,
                      header.singleStep != 0 ? "true" : "false",
                      header.writeAllowed != 0 ? "true" : "false");
}