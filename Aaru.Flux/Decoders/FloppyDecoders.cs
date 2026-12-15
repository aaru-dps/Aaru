// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FloppyDecoders.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Flux decoding.
//
// --[ Description ] ----------------------------------------------------------
//
//     The floppy decoders there are: the one place that lists them.
//
// --[ License ] --------------------------------------------------------------
//
//     This library is free software; you can redistribute it and/or modify
//     it under the terms of the GNU Lesser General Public License as
//     published by the Free Software Foundation; either version 2.1 of the
//     License, or (at your option) any later version.
//
//     This library is distributed in the hope that it will be useful, but
//     WITHOUT ANY WARRANTY; without even the implied warranty of
//     MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU
//     Lesser General Public License for more details.
//
//     You should have received a copy of the GNU Lesser General Public
//     License along with this library; if not, see <http://www.gnu.org/licenses/>.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/

using System.Linq;
using Aaru.CommonTypes.Enums;
using Aaru.Flux.Recovery;

namespace Aaru.Flux.Decoders;

/// <summary>
///     The decoders of floppy tracks. Everything that decodes, probes or shows a track asks for them here, so a new
///     encoding is added in one place.
/// </summary>
public static class FloppyDecoders
{
    /// <summary>A new instance of every decoder, in the order they are tried on a track</summary>
    /// <returns>The decoders</returns>
    public static IRecoverableDecoder[] All() =>
    [
        new AtariMfmDecoder(), new AtariFmDecoder(), new IbmMfmDecoder(), new IbmFmDecoder(), new AmigaDecoder(),
        new Aed6200Decoder(), new IntelM2fmDecoder(), new HpM2fmDecoder(), new AppleGcr62Decoder(),
        new AppleGcr53Decoder(), new SonyGcrDecoder(), new CommodoreGcrDecoder(), new VictorGcrDecoder(),
        new BrotherGcrDecoder(), new EmuFmDecoder(), new ArburgDataDecoder(), new ArburgSystemDecoder(),
        new NorthStarFmDecoder(), new NorthStarMfmDecoder(), new MicropolisDecoder(),
        new TekdosDecoder(), new HeathH17Decoder(), new ZilogMczDecoder(), new TycomDecoder(),
        new MembrainDecoder(), new CenturionDecoder(), new QuickDiskMo5Decoder(),
        new DecRx02Decoder(), new CompucorpDecoder(), new MicralNDecoder(), new FamicomDiskDecoder()
    ];

    /// <summary>
    ///     A new instance of every decoder, in the order they are tried on a bitstream that states its encoding: the
    ///     decoders of that encoding first. FM and MFM are read by many decoders, each of its own format, in an order
    ///     that matters, so a bitstream stating them (or nothing) gets the usual order.
    /// </summary>
    /// <param name="encoding">Encoding the bitstream states</param>
    /// <returns>The decoders</returns>
    public static IRecoverableDecoder[] For(FloppyEncoding encoding)
    {
        IRecoverableDecoder[] all = All();

        if(encoding is FloppyEncoding.Unknown or FloppyEncoding.Fm or FloppyEncoding.Mfm) return all;

        return all.OrderBy(d => d.Encodings.Contains(encoding) ? 0 : 1).ToArray();
    }
}