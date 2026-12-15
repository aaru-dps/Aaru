// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : EmuFmDecoder.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Flux decoding.
//
// --[ Description ] ----------------------------------------------------------
//
//     Decodes the FM tracks of E-mu Emulator I, Emulator II and SP-1200 disks.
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
using System.Collections.Generic;
using Aaru.CommonTypes.Enums;
using Aaru.Flux.Recovery;

namespace Aaru.Flux.Decoders;

/// <summary>
///     Decodes the FM tracks of E-mu's samplers: the Emulator I, the Emulator II and the SP-1200. The cells are 3.2 µs,
///     not the 4 µs of IBM's FM, and every byte is recorded least significant bit first. A track holds one sector: an
///     ID field, FA 96 (with all their clocks) and the track number, then a data field, FA 96 and 3584 bytes. Both
///     fields end with a CRC-16 of the polynomial 8005, seeded with 0, over the bits after FA 96 as recorded, and are
///     preceded by zeros. The Emulator I records the physical track in the ID field, the Emulator II and the SP-1200
///     twice the cylinder plus the head; the ID is kept as recorded. Layout from the facts of HxC Floppy Emulator's
///     E-mu track format, checked against the Gotek fixtures DSKA0014 to DSKA0016, their HFE images and flux.
/// </summary>
public sealed class EmuFmDecoder : SectorScanDecoder
{
    /// <summary>Cells per byte</summary>
    const int BYTE_CELLS = 16;
    /// <summary>Bytes of data of the sector</summary>
    const int DATA_BYTES = 3584;
    /// <summary>Bytes of the ID field after its sync: the track number and the CRC</summary>
    const int ID_BYTES = 3;
    /// <summary>Most cells between an ID field and its data field: 18 bytes are written, some slack is given</summary>
    const int MAX_ID_TO_DATA_CELLS = 48 * BYTE_CELLS;
    /// <summary>Cells of the sync searched for: a zero byte, FA and 96</summary>
    const int SYNC_CELLS = 3 * BYTE_CELLS;
    /// <summary>Sync bytes, as the format names them</summary>
    const byte SYNC_1 = 0xFA;
    const byte SYNC_2 = 0x96;

    static readonly ushort[] _table = MakeTable();

    /// <summary>00 FA 96 in FM cells, least significant bit of each byte first, every clock present</summary>
    static readonly ulong _sync = FmCells([0x00, SYNC_1, SYNC_2]);

    /// <inheritdoc />
    public override FloppyEncoding[] Encodings => [FloppyEncoding.EmuFm];

    /// <inheritdoc />
    public override CellCode Code => CellCode.Fm;

    /// <inheritdoc />
    public override CheckStrength Strength => CheckStrength.Crc16;

    /// <inheritdoc />
    protected override FloppyEncoding Encoding => FloppyEncoding.EmuFm;

    /// <inheritdoc />
    protected override bool HasSizeCode => false;

    /// <inheritdoc />
    protected override bool ReadsDoubledCells => true;

    static ushort[] MakeTable()
    {
        ushort[] table = new ushort[256];

        for(int i = 0; i < 256; i++)
        {
            int crc = i << 8;

            for(int b = 0; b < 8; b++) crc = (crc & 0x8000) != 0 ? crc << 1 ^ 0x8005 : crc << 1;

            table[i] = (ushort)crc;
        }

        return table;
    }

    static ulong FmCells(byte[] bytes)
    {
        ulong cells = 0;

        foreach(byte b in bytes)
        {
            for(int i = 0; i < 8; i++) cells = cells << 2 | 2UL | (ulong)(b >> i & 1);
        }

        return cells;
    }

    /// <summary>A byte with its bits in the opposite order</summary>
    /// <param name="b">The byte</param>
    /// <returns>The byte reversed</returns>
    public static byte Reverse(byte b)
    {
        int r = 0;

        for(int i = 0; i < 8; i++) r |= (b >> i & 1) << 7 - i;

        return (byte)r;
    }

    /// <summary>
    ///     CRC of E-mu's fields: polynomial 8005, most significant bit first, seeded with 0, over the bits in the order
    ///     they are recorded, so over each byte reversed
    /// </summary>
    /// <param name="bytes">Bytes, as the samplers hold them (least significant bit recorded first)</param>
    /// <returns>The CRC, its high byte recorded first, most significant bit first</returns>
    public static ushort Crc(ReadOnlySpan<byte> bytes)
    {
        ushort crc = 0;

        foreach(byte b in bytes) crc = (ushort)(crc << 8 ^ _table[(crc >> 8 ^ Reverse(b)) & 0xFF]);

        return crc;
    }

    /// <summary>The bytes of a field as the samplers hold them, its CRC as recorded, from their cells</summary>
    static byte[] Read(Cells cells, long cell, int count)
    {
        byte[] bytes = cells.ReadBytes(cell, count);

        for(int i = 0; i < count - 2; i++) bytes[i] = Reverse(bytes[i]);

        return bytes;
    }

    /// <summary>Whether a field read by <see cref="Read" /> checks: its CRC as recorded follows the bytes</summary>
    static bool Check(byte[] bytes) =>
        bytes.Length >= 2 && Crc(bytes.AsSpan(0, bytes.Length - 2)) == (bytes[^2] << 8 | bytes[^1]);

    /// <inheritdoc />
    protected override IEnumerable<Found> Scan(Cells cells)
    {
        const ulong mask = (1UL << SYNC_CELLS) - 1;

        long  end      = cells.Length + (DATA_BYTES + 2 + 8) * (long)BYTE_CELLS;
        ulong register = 0;
        long  skipTo   = 0;
        long  idAt     = -1;
        int   track    = 0;

        for(long c = 0; c < end; c++)
        {
            register = (register << 1 | (cells[c] ? 1UL : 0)) & mask;

            long start = c - (SYNC_CELLS - 1);

            if(register != _sync || start < skipTo || start < 0) continue;

            // The field starts at FA: the zero before it is only searched for, to tell the sync from data
            long field = start + BYTE_CELLS;
            long after = start + SYNC_CELLS;

            // A data field follows its ID field closely; anything else may be an ID field
            if(idAt >= 0 && field - idAt <= MAX_ID_TO_DATA_CELLS)
            {
                byte[] bytes = Read(cells, after, DATA_BYTES + 2);

                yield return new Found(track, HardSectorDecoder.NO_HEAD, 1, SizeCodeOf(DATA_BYTES), SYNC_1, idAt,
                                       field, after, BYTE_CELLS, bytes, Check(bytes))
                {
                    MarkBytes = [SYNC_1, SYNC_2]
                };

                idAt   = -1;
                skipTo = after + (DATA_BYTES + 2) * BYTE_CELLS;

                continue;
            }

            if(start >= cells.Length) break;

            byte[] id = Read(cells, after, ID_BYTES);

            if(!Check(id))
            {
                idAt = -1;

                continue;
            }

            idAt   = field;
            track  = id[0];
            skipTo = after + ID_BYTES * BYTE_CELLS;
        }
    }

    /// <inheritdoc />
    public override byte[] ReadField(byte[] bits, uint length, RecoverableField field, long available = 0) =>
        Read(new Cells(bits, length, available), field.DataCell, field.Bytes.Length);

    /// <inheritdoc />
    public override bool Verify(RecoverableField field, byte[] bytes) => Check(bytes);

    /// <inheritdoc />
    public override (int Offset, int Length) DataRange(RecoverableField field) =>
        (0, Math.Max(0, field.Bytes.Length - 2));
}