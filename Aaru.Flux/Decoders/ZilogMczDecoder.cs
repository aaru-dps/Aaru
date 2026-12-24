// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : ZilogMczDecoder.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Flux decoding.
//
// --[ Description ] ----------------------------------------------------------
//
//     Decodes the hard-sectored tracks of Zilog MCZ 8-inch disks.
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

using System;
using Aaru.CommonTypes.Enums;
using Aaru.Flux.Recovery;

namespace Aaru.Flux.Decoders;

/// <summary>
///     Decodes Zilog MCZ tracks, 77 tracks of 32 hard sectors on 8" disks: FM, 16 bytes of zeros, a byte of sector
///     address whose first bit is the start bit (a one, which ends the preamble), a byte of track address, 128 bytes of
///     data, 4 bytes of forward and backward linkage for file maintenance, and 2 bytes of CRC. Layout from the Zilog
///     Z-80 Development System ZDS 1/40 Hardware Reference Manual (May 1979), 6.7.1 Data Format. The manual does not
///     give the CRC's polynomial or which bytes it covers: CRC-16 with polynomial 0x1021 seeded with zero over the
///     track, the data and the linkage, or over the sector address too, is taken, as the Tektronix disks of the same
///     controller family have it. No MCZ disk was available to verify it. The 132 bytes the image keeps are the data
///     and
///     the linkage.
/// </summary>
public sealed class ZilogMczDecoder : HardSectorDecoder
{
    /// <summary>Bytes of data and linkage of a sector</summary>
    const int DATA_BYTES = 128 + 4;

    /// <inheritdoc />
    public override FloppyEncoding[] Encodings => [FloppyEncoding.Fm];

    /// <inheritdoc />
    public override CellCode Code => CellCode.Fm;

    /// <inheritdoc />
    public override CheckStrength Strength => CheckStrength.Crc16;

    /// <inheritdoc />
    protected override FloppyEncoding Encoding => FloppyEncoding.Fm;

    /// <inheritdoc />
    protected override int PreambleBits => 64;

    /// <inheritdoc />
    protected override Sector? Read(Cells cells, long start, int ordinal, long limit)
    {
        byte[] bytes = cells.ReadBytes(start, 2 + DATA_BYTES + 2);
        int    sector = bytes[0] & 0x7F;

        if(sector > 63) return null;

        return new Sector($"{bytes[1]}/{NO_HEAD}/{sector}/0", bytes[0], start, -1, start, bytes, Check(bytes));
    }

    static bool Check(byte[] bytes) =>
        bytes.Length == 2 + DATA_BYTES + 2 &&
        (FloppyCrc.Update(0, bytes[1..]) == 0 || FloppyCrc.Update(0, bytes) == 0);

    /// <inheritdoc />
    public override bool Verify(RecoverableField field, byte[] bytes) => Check(bytes);

    /// <inheritdoc />
    public override (int Offset, int Length) DataRange(RecoverableField field) =>
        (2, Math.Max(0, field.Bytes.Length - 4));
}