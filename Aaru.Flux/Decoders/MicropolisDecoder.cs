// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : MicropolisDecoder.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Flux decoding.
//
// --[ Description ] ----------------------------------------------------------
//
//     Decodes the hard-sectored tracks of Micropolis and Vector Graphic Dual-Mode disks.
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
///     Decodes Micropolis tracks, 16 hard sectors on 5.25" MetaFloppy disks (48 and 100 tracks per inch), which the
///     Vector Graphic Dual-Mode controller writes too: MFM, about 40 bytes of zeros, the sync byte FF, the track and
///     sector numbers, 266 bytes of data (10 bytes the operating system may use, then 256), and a checksum, the sum of
///     all bytes from the track number with carry. The sector number the header holds is the one after the hole. The
///     Vector Graphic controller adds 4 ECC bytes and a validity byte after the checksum: they are not read. Layout and
///     checksum from the Micropolis Floppy Disk Controller Technical Information Manual (Vector Graphic, Rev A
///     11/21/80), 1.1.1 Disk Data Format, and the Vector Graphic Dual-Mode Disk Controller Board Engineering
///     Documentation (Rev 2.0, 2/1/81), 1.6.2.
/// </summary>
public sealed class MicropolisDecoder : HardSectorDecoder
{
    /// <summary>The sync byte</summary>
    const byte SYNC = 0xFF;

    /// <summary>Bytes of data of a sector, the 10 free ones included</summary>
    const int DATA_BYTES = 266;

    /// <summary>Size code of the sector, 266 bytes needing a 512 byte one</summary>
    const byte SIZE_CODE = 2;

    /// <inheritdoc />
    public override FloppyEncoding[] Encodings => [FloppyEncoding.Mfm];

    /// <inheritdoc />
    public override CellCode Code => CellCode.Mfm;

    /// <inheritdoc />
    public override CheckStrength Strength => CheckStrength.Bits8;

    /// <inheritdoc />
    protected override FloppyEncoding Encoding => FloppyEncoding.Mfm;

    /// <inheritdoc />
    protected override int PreambleBits => 96;

    /// <inheritdoc />
    protected override Sector? Read(Cells cells, long start, int ordinal, long limit)
    {
        if(cells.ReadBytes(start, 1)[0] != SYNC) return null;

        long   data  = start + BYTE_CELLS;
        byte[] bytes = cells.ReadBytes(data, 2 + DATA_BYTES + 1);

        // Sectors are 0 to 15; a number far past that is noise after a run of zeros
        if(bytes[1] > 31) return null;

        return new Sector($"{bytes[0]}/{NO_HEAD}/{bytes[1]}/{SIZE_CODE}", SYNC, start, -1, data, bytes,
                          Check(bytes));
    }

    static bool Check(byte[] bytes) =>
        bytes.Length == 2 + DATA_BYTES + 1 && SumWithCarry(bytes.AsSpan(0, bytes.Length - 1)) == bytes[^1];

    /// <inheritdoc />
    public override bool Verify(RecoverableField field, byte[] bytes) => Check(bytes);

    /// <inheritdoc />
    public override (int Offset, int Length) DataRange(RecoverableField field) =>
        (2, Math.Max(0, field.Bytes.Length - 3));
}