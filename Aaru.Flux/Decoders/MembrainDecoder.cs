// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : MembrainDecoder.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Flux decoding.
//
// --[ Description ] ----------------------------------------------------------
//
//     Decodes the MFM tracks of Membrain disks.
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
///     Decodes Membrain MFM tracks. Each field starts with one A1 sync byte with a missing clock, as IBM's, but alone.
///     The ID field is A1 FE, two bytes of address and a CRC: the cylinder in the five low bits of the first byte and
///     the three high bits of the second, the head in bit 4 of the second and the sector in its low nibble. The data
///     field is A1, a data mark (F8 normally, F9 to FB seen as well), 512 bytes and a CRC. Both CRCs are CRC-16 with
///     the polynomial 8005, most significant bit first and seeded with 0, over the sync byte, the mark and the field.
///     Layout from the facts of HxC Floppy Emulator's Membrain track format; no Membrain disk was found to check it
///     against.
/// </summary>
public sealed class MembrainDecoder : SectorScanDecoder
{
    /// <summary>A1 with a missing clock, then FE after a one bit</summary>
    const uint ID_SYNC = 0x4489_5554;
    /// <summary>A1 with a missing clock</summary>
    const ushort SYNC_A1 = 0x4489;
    /// <summary>The sync byte as the CRC covers it</summary>
    const byte A1 = 0xA1;
    /// <summary>ID mark</summary>
    const byte ID_MARK = 0xFE;
    /// <summary>Bytes of data of a sector</summary>
    const int DATA_BYTES = 512;
    /// <summary>Cells per byte</summary>
    const int BYTE_CELLS = 16;
    /// <summary>Most cells between an ID field and its data field</summary>
    const int MAX_ID_TO_DATA_CELLS = 64 * BYTE_CELLS;

    static readonly ushort[] _table = MakeTable();

    /// <inheritdoc />
    public override FloppyEncoding[] Encodings => [FloppyEncoding.Mfm];

    /// <inheritdoc />
    public override CellCode Code => CellCode.Mfm;

    /// <inheritdoc />
    public override CheckStrength Strength => CheckStrength.Crc16;

    /// <inheritdoc />
    protected override FloppyEncoding Encoding => FloppyEncoding.Mfm;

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

    /// <summary>CRC-16 of Membrain: polynomial 8005, most significant bit first, seeded with 0</summary>
    /// <param name="crc">CRC so far</param>
    /// <param name="bytes">Bytes</param>
    /// <returns>The CRC; 0 over a field and its stored CRC when right</returns>
    public static ushort Crc(ushort crc, ReadOnlySpan<byte> bytes)
    {
        foreach(byte b in bytes) crc = (ushort)(crc << 8 ^ _table[(crc >> 8 ^ b) & 0xFF]);

        return crc;
    }

    static bool Check(byte mark, byte[] bytes) => Crc(Crc(0, [A1, mark]), bytes) == 0;

    /// <inheritdoc />
    protected override IEnumerable<Found> Scan(Cells cells)
    {
        long   end       = cells.Length + (DATA_BYTES + 64) * (long)BYTE_CELLS;
        uint   register  = 0;
        long   skipTo    = 0;
        long   pendingAt = -1;
        int[]  address   = null;

        for(long c = 0; c < end; c++)
        {
            register = register << 1 | (cells[c] ? 1u : 0);

            long start = c - 31;

            if(start < skipTo || start < 0 || (ushort)(register >> 16) != SYNC_A1) continue;

            byte mark = cells.ReadBytes(start + BYTE_CELLS, 1)[0];

            if(register == ID_SYNC)
            {
                if(start >= cells.Length) break;

                byte[] id = cells.ReadBytes(start + 2 * BYTE_CELLS, 4);

                skipTo = start + 32;

                if(!Check(ID_MARK, id))
                {
                    pendingAt = -1;

                    continue;
                }

                pendingAt = start;
                address   = [(id[0] & 0x1F) << 3 | id[1] >> 5, id[1] >> 4 & 1, id[1] & 0x0F];

                continue;
            }

            if(mark is < 0xF8 or > 0xFB || pendingAt < 0 || start - pendingAt > MAX_ID_TO_DATA_CELLS) continue;

            long   data  = start + 2 * BYTE_CELLS;
            byte[] bytes = cells.ReadBytes(data, DATA_BYTES + 2);

            // F8 is this format's usual data mark: it is not a deleted one
            yield return new Found(address[0], address[1], address[2], 2, mark == 0xF8 ? (byte)0xFB : mark,
                                   pendingAt, start, data, BYTE_CELLS, bytes, Check(mark, bytes))
            {
                MarkBytes = [A1, mark]
            };

            pendingAt = -1;
            skipTo    = data + (DATA_BYTES + 2) * BYTE_CELLS;
        }
    }

    /// <inheritdoc />
    public override byte[] ReadField(byte[] bits, uint length, RecoverableField field, long available = 0) =>
        new Cells(bits, length, available).ReadBytes(field.DataCell, field.Bytes.Length);

    /// <inheritdoc />
    public override bool Verify(RecoverableField field, byte[] bytes) =>
        Check(field.MarkBytes?[1] ?? field.Mark, bytes);

    /// <inheritdoc />
    public override (int Offset, int Length) DataRange(RecoverableField field) =>
        (0, Math.Max(0, field.Bytes.Length - 2));
}