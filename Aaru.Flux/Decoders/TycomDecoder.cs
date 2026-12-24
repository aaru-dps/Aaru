// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : TycomDecoder.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Flux decoding.
//
// --[ Description ] ----------------------------------------------------------
//
//     Decodes the FM tracks of Tycom disks.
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

using Aaru.CommonTypes.Enums;

namespace Aaru.Flux.Decoders;

/// <summary>
///     Decodes Tycom FM tracks: IBM 3740 FM with the usual address marks (FE for the ID field, F8 to FB for the data
///     field, both with the C7 clock), but an ID field of the cylinder, the sector and the CRC only, with no head nor
///     size code, and 128 bytes of data in every sector. The CRC is the IBM one, CCITT seeded with FFFF over the mark
///     and the field. Layout from the facts of HxC Floppy Emulator's Tycom track format; no Tycom disk was found to
///     check it against (the Gotek fixture DSKA0231, whose HFE header says Tycom, is an Apple II disk).
/// </summary>
public sealed class TycomDecoder : IbmFmDecoder
{
    /// <summary>Bytes of data of every sector</summary>
    const int DATA_BYTES = 128;

    /// <inheritdoc />
    protected override int IdBytes => 4;

    /// <inheritdoc />
    protected override bool HasSizeCode => false;

    /// <inheritdoc />
    protected override (int cylinder, int head, int sector, int sizeCode) Address(byte[] id) => (id[0], 0, id[1], 0);

    /// <inheritdoc />
    protected override int DataLength(Cells cells, long mark, byte[] prefix, byte value, byte[] id) => DATA_BYTES;
}