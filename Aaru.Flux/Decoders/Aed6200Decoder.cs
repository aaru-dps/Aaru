// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Aed6200Decoder.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Flux decoding.
//
// --[ Description ] ----------------------------------------------------------
//
//     Decodes the tracks of the AED 6200P: MFM with its own address marks.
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

using System.Collections.Generic;
using Aaru.CommonTypes.Enums;
using Aaru.Flux.Recovery;

namespace Aaru.Flux.Decoders;

/// <summary>
///     Decodes AED 6200P tracks: MFM cells, an ID field after a C6 mark and a data field after one of C0 to C3, each
///     mark a byte with clock cells missing instead of IBM's A1 syncs. The ID field is the mark, the cylinder, the low
///     byte of the size, the sector, the high byte of the size and a CRC-16; the data field is the mark, the data and
///     a CRC-16, both CRCs initialised as IBM's. The layout, which has no head and no size code, is as HxC Floppy
///     Emulator's AED 6200P track documents it and as the disk DSKA0229 holds it: 77 tracks of one side, 32 sectors of
///     256 bytes.
/// </summary>
public sealed class Aed6200Decoder : IbmDecoder
{
    /// <summary>The ID mark, C6, with its clock before bit 3 missing</summary>
    const byte AED_ID_MARK = 0xC6;
    /// <summary>Clock cells of the ID mark: the byte's clock bits, as written</summary>
    public const byte ID_MARK_CLOCK = 0x08;
    /// <summary>Highest size of a data field taken, in bytes</summary>
    const int MAX_SIZE = 16384;

    /// <summary>
    ///     The data marks, C0 to C3, and their clock cells; every one has the clocks before bits 3 and 5 missing
    /// </summary>
    public static readonly (byte mark, byte clock)[] DataMarks =
        [(0xC0, 0x0B), (0xC1, 0x0A), (0xC2, 0x08), (0xC3, 0x08)];

    static readonly ushort _idMark = Cells(AED_ID_MARK, ID_MARK_CLOCK);

    static readonly ushort[] _dataMarks = [Cells(0xC0, 0x0B), Cells(0xC1, 0x0A), Cells(0xC2, 0x08), Cells(0xC3, 0x08)];

    /// <summary>The 16 cells of a byte with the clock bits given: clock in the even cells, data in the odd</summary>
    static ushort Cells(byte data, byte clock)
    {
        int word = 0;

        for(int i = 7; i >= 0; i--) word = word << 2 | (clock >> i & 1) << 1 | data >> i & 1;

        return (ushort)word;
    }

    /// <inheritdoc />
    public override FloppyEncoding[] Encodings => [FloppyEncoding.Aed6200P];

    /// <inheritdoc />
    public override CellCode Code => CellCode.Mfm;

    /// <inheritdoc />
    protected override FloppyEncoding Encoding => FloppyEncoding.Aed6200P;

    /// <inheritdoc />
    protected override byte[] MarkSync => [];

    /// <inheritdoc />
    protected override bool IsIdMark(byte value) => value == AED_ID_MARK;

    /// <inheritdoc />
    protected override bool IsDataMark(byte value) => value is >= 0xC0 and <= 0xC3;

    /// <inheritdoc />
    protected override bool IsDeletedMark(byte value) => false;

    /// <inheritdoc />
    protected override bool HasSizeCode => false;

    /// <inheritdoc />
    protected override (int cylinder, int head, int sector, int sizeCode) Address(byte[] id)
    {
        // The size code that holds the data, as the images that have one store it
        int size = Size(id);
        int code = 0;

        while(code < 7 && 128 << code < size) code++;

        return (id[0], 0, id[2], code);
    }

    /// <summary>Bytes of data of a sector, from the size in its ID field</summary>
    static int Size(byte[] id) => System.Math.Min(id[3] << 8 | id[1], MAX_SIZE);

    /// <inheritdoc />
    protected override int DataLength(Decoders.Cells cells, long mark, byte[] prefix, byte value, byte[] id) =>
        Size(id);

    /// <inheritdoc />
    protected override IEnumerable<(long sync, long mark, byte value, byte[] crcPrefix)> FindMarks(
        Decoders.Cells cells)
    {
        // Past the end by the longest field, so fields that wrap the index are read whole
        long end      = cells.Length + (MAX_SIZE + 64) * 16L;
        uint register = 0;
        long skipTo   = 0;

        for(long c = 0; c < end; c++)
        {
            register = register << 1 | (cells[c] ? 1u : 0);

            // The 16 cells ending here start at c - 15
            long start = c - 15;

            if(start < skipTo || start < 0) continue;

            ushort word = (ushort)register;
            byte   mark = 0;

            if(word == _idMark)
                mark = AED_ID_MARK;
            else
            {
                for(int i = 0; i < _dataMarks.Length; i++)
                {
                    if(word != _dataMarks[i]) continue;

                    mark = DataMarks[i].mark;

                    break;
                }
            }

            if(mark == 0) continue;

            // Without a sync to tell it from data that has the pattern by chance, an ID mark counts if its CRC is right
            if(mark == AED_ID_MARK && Crc16([], mark, cells.ReadBytes(start + BYTE_CELLS, IdBytes)) != 0) continue;

            yield return (start, start, mark, []);

            skipTo = start + 16;
        }
    }
}