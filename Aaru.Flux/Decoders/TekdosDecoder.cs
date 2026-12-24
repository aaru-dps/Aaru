// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : TekdosDecoder.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Flux decoding.
//
// --[ Description ] ----------------------------------------------------------
//
//     Decodes the hard-sectored tracks of Tektronix TEKDOS 8-inch disks.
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
///     Decodes the tracks of the Tektronix TEKDOS 8" disks, 32 hard sectors of single density: FM, zeros, the sync byte
///     FB, the track number, the sector number, 128 bytes of data and a CRC-16 (polynomial 0x1021, seeded with zero)
///     over the track number, the sector number and the data. Layout found on a dump of a TEKDOS 3.1 disk (the corpus's
///     <c>md1dd_8_hard_sector_tekdos</c> SuperCard Pro image): no document of it was found, the CRC verifies on every
///     sector read. The sectors are interleaved 3 apart on the track.
/// </summary>
public sealed class TekdosDecoder : HardSectorDecoder
{
    /// <summary>The sync byte</summary>
    const byte SYNC = 0xFB;

    /// <summary>Bytes of data of a sector</summary>
    const int DATA_BYTES = 128;

    /// <inheritdoc />
    public override FloppyEncoding[] Encodings => [FloppyEncoding.Fm];

    /// <inheritdoc />
    public override CellCode Code => CellCode.Fm;

    /// <inheritdoc />
    public override CheckStrength Strength => CheckStrength.Crc16;

    /// <inheritdoc />
    protected override FloppyEncoding Encoding => FloppyEncoding.Fm;

    /// <inheritdoc />
    protected override int PreambleBits => 48;

    /// <inheritdoc />
    protected override Sector? Read(Cells cells, long start, int ordinal, long limit)
    {
        if(cells.ReadBytes(start, 1)[0] != SYNC) return null;

        long   data  = start + BYTE_CELLS;
        byte[] bytes = cells.ReadBytes(data, 2 + DATA_BYTES + 2);

        if(bytes[1] > 63) return null;

        return new Sector($"{bytes[0]}/{NO_HEAD}/{bytes[1]}/0", SYNC, start, -1, data, bytes, Check(bytes));
    }

    static bool Check(byte[] bytes) => bytes.Length == 2 + DATA_BYTES + 2 && FloppyCrc.Update(0, bytes) == 0;

    /// <inheritdoc />
    public override bool Verify(RecoverableField field, byte[] bytes) => Check(bytes);

    /// <inheritdoc />
    public override (int Offset, int Length) DataRange(RecoverableField field) =>
        (2, Math.Max(0, field.Bytes.Length - 4));
}