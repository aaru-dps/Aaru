// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : QuickDiskMo5Decoder.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Flux decoding.
//
// --[ Description ] ----------------------------------------------------------
//
//     Decodes the Quick Disk of the Thomson MO5.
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
///     Decodes the Quick Disk of the Thomson MO5 (the QDD drive): a single spiral track of MFM at about 101.6 kbit/s,
///     read from one start to one end as a track. Each sector has a header block, five SYN bytes (16) then A5 and the
///     sector number in two bytes, most significant first, with no check of its own; then a data block, five SYN bytes,
///     5A, 128 bytes of data and a checksum, the sum of the 5A and the data. Layout from the facts of HxC Floppy
///     Emulator's QD MO5 track format; no MO5 Quick Disk capture was found to check it against.
/// </summary>
public sealed class QuickDiskMo5Decoder : SectorScanDecoder
{
    /// <summary>MFM cells of two SYN bytes after a zero bit</summary>
    const uint SYN_SYN = 0xA914_A914;
    /// <summary>MFM cells of a SYN byte and the header mark A5 after a zero bit</summary>
    const uint SYN_HEADER = 0xA914_4491;
    /// <summary>MFM cells of a SYN byte and the data mark 5A after a zero bit</summary>
    const uint SYN_DATA = 0xA914_9144;
    /// <summary>Mark of a data block</summary>
    const byte DATA_MARK = 0x5A;
    /// <summary>Bytes of data of a sector</summary>
    const int DATA_BYTES = 128;
    /// <summary>Cells per byte</summary>
    const int BYTE_CELLS = 16;
    /// <summary>Most cells between a header and its data block</summary>
    const int MAX_HEADER_TO_DATA_CELLS = 104 * BYTE_CELLS;

    /// <inheritdoc />
    public override FloppyEncoding[] Encodings => [FloppyEncoding.Mfm];

    /// <inheritdoc />
    public override CellCode Code => CellCode.Mfm;

    /// <inheritdoc />
    public override CheckStrength Strength => CheckStrength.Bits8;

    /// <inheritdoc />
    protected override FloppyEncoding Encoding => FloppyEncoding.Mfm;

    /// <summary>Whether the bytes of a data block, its mark first and its checksum last, check</summary>
    static bool Check(byte[] bytes)
    {
        if(bytes.Length != 1 + DATA_BYTES + 1) return false;

        int sum = 0;

        for(int i = 0; i < bytes.Length - 1; i++) sum += bytes[i];

        return (byte)sum == bytes[^1];
    }

    /// <summary>Whether five SYN bytes end at a cell with the mark word that starts 16 cells before it</summary>
    static bool Synced(Cells cells, long word) =>
        word >= 64 && Word32(cells, word - 64) == SYN_SYN && Word32(cells, word - 32) == SYN_SYN;

    static uint Word32(Cells cells, long cell)
    {
        uint word = 0;

        for(int i = 0; i < 32; i++) word = word << 1 | (cells[cell + i] ? 1u : 0);

        return word;
    }

    /// <inheritdoc />
    protected override IEnumerable<Found> Scan(Cells cells)
    {
        foreach(long word in Find(cells, SYN_HEADER, 0))
        {
            if(!Synced(cells, word)) continue;

            long   header = word - 64;
            byte[] number = cells.ReadBytes(word + 2 * BYTE_CELLS, 2);
            long   data   = FindData(cells, word + 4 * BYTE_CELLS);

            if(data < 0) continue;

            byte[] bytes = cells.ReadBytes(data + BYTE_CELLS, 1 + DATA_BYTES + 1);

            yield return new Found(HardSectorDecoder.NO_CYLINDER, HardSectorDecoder.NO_HEAD, number[0] << 8 | number[1],
                                   0, 0xFB, header, data - 64, data + BYTE_CELLS, BYTE_CELLS, bytes, Check(bytes))
            {
                MarkBytes = [DATA_MARK]
            };
        }
    }

    /// <summary>Where the word of the last SYN byte and the data mark starts, after a cell; -1 if not near</summary>
    static long FindData(Cells cells, long from)
    {
        uint register = 0;

        for(long c = from; c < from + MAX_HEADER_TO_DATA_CELLS; c++)
        {
            register = register << 1 | (cells[c] ? 1u : 0);

            if(c - from >= 31 && register == SYN_DATA && Synced(cells, c - 31)) return c - 31;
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
        (1, Math.Max(0, field.Bytes.Length - 2));
}