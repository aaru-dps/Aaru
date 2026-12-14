// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : CenturionDecoder.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Flux decoding.
//
// --[ Description ] ----------------------------------------------------------
//
//     Decodes the MFM tracks of Centurion minicomputer disks.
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

using System;
using System.Collections.Generic;
using Aaru.CommonTypes.Enums;
using Aaru.Flux.Recovery;

namespace Aaru.Flux.Decoders;

/// <summary>
///     Decodes the MFM tracks of the Centurion minicomputers' disks. A sector starts with a mark of 32 cells (a byte with
///     a missing clock, then A1 with IBM's missing clock), then the cylinder, the sector and a CRC. After a gap of zero
///     bytes, a one bit syncs the data field: a key byte (0 when the data is plain), the size of the data in two bytes
///     most significant first, the data and a CRC over the size and the data. Both CRCs are CRC-16/XMODEM (CCITT seeded
///     with 0). Layout from the facts of HxC Floppy Emulator's Centurion track format, which knows only key 0; no
///     Centurion disk was found to check it against.
/// </summary>
public sealed class CenturionDecoder : SectorScanDecoder
{
    /// <summary>The 32 cells of the sector mark</summary>
    const uint SECTOR_MARK = 0x9122_4489;
    /// <summary>The last 32 cells of the zero bytes and the one bit that sync the data field</summary>
    const uint DATA_SYNC = 0xAAAA_AAA9;
    /// <summary>Cells per byte</summary>
    const int BYTE_CELLS = 16;
    /// <summary>Cells skipped after the ID field before looking for the data sync, over the write splice</summary>
    const int SPLICE_CELLS = 400;
    /// <summary>Most cells after the splice where the data sync is looked for</summary>
    const int MAX_GAP_CELLS = 128 * BYTE_CELLS;
    /// <summary>Largest size of data a field is taken to have</summary>
    const int MAX_DATA_BYTES = 8192;

    /// <inheritdoc />
    public override FloppyEncoding[] Encodings => [FloppyEncoding.Mfm];

    /// <inheritdoc />
    public override CellCode Code => CellCode.Mfm;

    /// <inheritdoc />
    public override CheckStrength Strength => CheckStrength.Crc16;

    /// <inheritdoc />
    protected override FloppyEncoding Encoding => FloppyEncoding.Mfm;

    /// <inheritdoc />
    protected override bool HasSizeCode => false;

    static bool Check(byte[] bytes) => bytes.Length > 4 && FloppyCrc.Update(0, bytes) == 0;

    /// <inheritdoc />
    protected override IEnumerable<Found> Scan(Cells cells)
    {
        foreach(long mark in Find(cells, SECTOR_MARK, MAX_GAP_CELLS + SPLICE_CELLS))
        {
            if(mark >= cells.Length) break;

            byte[] id = cells.ReadBytes(mark + 32, 4);

            if(FloppyCrc.Update(0, id) != 0) continue;

            long sync = FindData(cells, mark + 32 + 4 * BYTE_CELLS + SPLICE_CELLS);

            if(sync < 0) continue;

            long   key  = sync + 32;
            long   data = key  + BYTE_CELLS;
            byte[] size = cells.ReadBytes(data, 2);
            int    n    = size[0] << 8 | size[1];

            // A key other than 0 is data this decoder cannot read
            if(cells.ReadBytes(key, 1)[0] != 0 || n is 0 or > MAX_DATA_BYTES) continue;

            byte[] bytes = cells.ReadBytes(data, 2 + n + 2);

            yield return new Found(id[0], HardSectorDecoder.NO_HEAD, id[1], SizeCodeOf(n), 0xFB, mark, sync, data,
                                   BYTE_CELLS, bytes, Check(bytes));
        }
    }

    /// <summary>Where the last 32 cells of the data sync start, after a cell; -1 if not near it</summary>
    static long FindData(Cells cells, long from)
    {
        uint register = 0;

        for(long c = from; c < from + MAX_GAP_CELLS; c++)
        {
            register = register << 1 | (cells[c] ? 1u : 0);

            if(c - from >= 31 && register == DATA_SYNC) return c - 31;
        }

        return -1;
    }

    /// <inheritdoc />
    public override byte[] ReadField(byte[] bits, uint length, RecoverableField field, long available = 0) =>
        new Cells(bits, length, available).ReadBytes(field.DataCell, field.Bytes.Length);

    /// <inheritdoc />
    public override bool Verify(RecoverableField field, byte[] bytes) => Check(bytes);

    /// <inheritdoc />
    public override (int Offset, int Length) DataRange(RecoverableField field) =>
        (2, Math.Max(0, field.Bytes.Length - 4));
}