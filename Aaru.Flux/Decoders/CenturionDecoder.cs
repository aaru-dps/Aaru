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
using System.Linq;
using Aaru.CommonTypes.Enums;
using Aaru.Flux.Recovery;

namespace Aaru.Flux.Decoders;

/// <summary>
///     Decodes the MFM tracks of the Centurion minicomputers' disks. A sector starts with a mark of 32 cells (a byte
///     with a missing clock, then A1 with IBM's missing clock), then the cylinder, the sector and a CRC. After a gap of
///     zero bytes, a one bit syncs the data field: a key byte (0 when the data is plain), the size of the data in two
///     bytes most significant first, the data and a CRC over the size and the data. Both CRCs are CRC-16/XMODEM (CCITT
///     seeded with 0). Layout from the facts of HxC Floppy Emulator's Centurion track format, which knows only key 0,
///     and the "Format on Disk" page of the CenturionComputer project (Nakazoto, GitHub). Sector numbers count slots
///     of 400 bytes: a longer record covers the numbers of the slots after it. Checked on that project's captures of
///     three Centurion disks (KryoFlux streams, SuperCard Pro and HFE): every record's CRC good, and the 1507 sectors
///     of the single-sided disk equal to its decoded sectors. The gap before the data sync is shorter on some disks
///     than the format page says (427 cells were seen), so the sync is looked for from 320 cells after the ID field.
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
    const int SPLICE_CELLS = 320;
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

    /// <summary>
    ///     The fields of the track. A record longer than a slot covers the slots after it, whose sector marks it may
    ///     leave in place: a field that does not check, whose mark is inside a record that does, is not a sector.
    /// </summary>
    protected override IEnumerable<Found> Scan(Cells cells)
    {
        List<Found> found = ScanAll(cells).ToList();

        return found.Where(f => f.Valid ||
                                !found.Any(g => g.Valid &&
                                                f.IdCell >= g.DataCell &&
                                                f.IdCell < g.DataCell + (long)g.Bytes.Length * BYTE_CELLS))
                    .ToList();
    }

    /// <summary>Every sector mark of the track whose ID checks, with its data field</summary>
    IEnumerable<Found> ScanAll(Cells cells)
    {
        foreach(long mark in Find(cells, SECTOR_MARK, MAX_GAP_CELLS + SPLICE_CELLS))
        {
            if(mark >= cells.Length) break;

            byte[] id = cells.ReadBytes(mark + 32, 4);

            if(FloppyCrc.Update(0, id) != 0) continue;

            // The write splice may leave a one after some zeros before the real sync: the first sync whose field
            // checks is taken, or else the first that holds a plausible field
            long   from     = mark + 32 + 4 * BYTE_CELLS + SPLICE_CELLS;
            long   limit    = from + MAX_GAP_CELLS;
            long   sync     = -1;
            byte[] bytes    = null;
            long   fallback = -1;
            byte[] fallBack = null;

            for(long at = FindData(cells, from, limit); at >= 0; at = FindData(cells, at + 2, limit))
            {
                // The zeros before the next sector mark end in a one too: a slot with no data field reaches it
                if(Word32(cells, at + 28) == SECTOR_MARK) break;

                byte[] candidate = Field(cells, at);

                if(candidate is null) continue;

                if(Check(candidate))
                {
                    sync  = at;
                    bytes = candidate;

                    break;
                }

                if(fallback >= 0) continue;

                fallback = at;
                fallBack = candidate;
            }

            if(sync < 0)
            {
                sync  = fallback;
                bytes = fallBack;
            }

            if(sync < 0) continue;

            int size = bytes.Length - 4;

            yield return new Found(id[0], HardSectorDecoder.NO_HEAD, id[1], SizeCodeOf(size), 0xFB, mark, sync,
                                   sync + 32 + BYTE_CELLS, BYTE_CELLS, bytes, Check(bytes));
        }
    }

    static uint Word32(Cells cells, long cell)
    {
        uint word = 0;

        for(int i = 0; i < 32; i++) word = word << 1 | (cells[cell + i] ? 1u : 0);

        return word;
    }

    /// <summary>The bytes of a data field whose sync ends at a cell: size, data and CRC</summary>
    /// <returns>The bytes, or <c>null</c> if they are not plausible</returns>
    static byte[] Field(Cells cells, long sync)
    {
        long   key  = sync + 32;
        long   data = key  + BYTE_CELLS;
        byte[] size = cells.ReadBytes(data, 2);
        int    n    = size[0] << 8 | size[1];

        // A key other than 0 is data this decoder cannot read
        if(cells.ReadBytes(key, 1)[0] != 0 || n is 0 or > MAX_DATA_BYTES) return null;

        return cells.ReadBytes(data, 2 + n + 2);
    }

    /// <summary>Where the last 32 cells of the data sync start, from a cell to another; -1 if not there</summary>
    static long FindData(Cells cells, long from, long limit)
    {
        uint register = 0;

        for(long c = from; c < limit; c++)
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