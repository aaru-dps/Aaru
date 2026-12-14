// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : M2fmDecoder.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Flux decoding.
//
// --[ Description ] ----------------------------------------------------------
//
//     Decodes the M2FM tracks of Intel and Hewlett-Packard 8" double density disks.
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
///     Decodes M2FM tracks, "modified modified FM": cells of a clock and a data bit each, the clock written only where
///     the cell has no data bit and the cell before had neither a clock nor a data bit, which makes runs of up to five
///     cells between transitions. Address marks are bytes with an extra clock bit, no sync bytes before them. The
///     controllers that write it, Intel's iSBC 202 and Hewlett-Packard's, differ in marks, ID fields and CRC.
/// </summary>
public abstract class M2fmDecoder : IbmDecoder
{
    /// <summary>Runs of an M2FM cell code: two to five cells between transitions</summary>
    public static readonly CellCode M2fmCode = new(EncodingFamily.Mfm, [2, 3, 4, 5], [1, 6]);

    /// <summary>
    ///     The 16 cells of an ID mark as Intel and HP write it: data 0E, clock 70 (iSBC 202 manual, 1977)
    /// </summary>
    protected const ushort ID_WORD = 0x2A54;

    /// <summary>The 16 cells of an FF byte, which syncs the marks</summary>
    const ushort SYNC_FF = 0x5555;
    /// <summary>The 16 cells of a 00 byte, after a clock or after a data bit</summary>
    const ushort SYNC_00 = 0x2222;
    /// <summary>The 16 cells of a 00 byte, in the other phase</summary>
    const ushort SYNC_00_ALT = 0x8888;

    /// <summary>The 16 cells of a byte with the clock bits given: clock in the even cells, data in the odd</summary>
    public static ushort Cells(byte data, byte clock)
    {
        int word = 0;

        for(int i = 7; i >= 0; i--) word = word << 2 | (clock >> i & 1) << 1 | data >> i & 1;

        return (ushort)word;
    }

    /// <inheritdoc />
    public override CellCode Code => M2fmCode;

    /// <inheritdoc />
    protected override byte[] MarkSync => [];

    /// <summary>The cells of the data marks the controller writes, and the mark each stands for</summary>
    protected abstract (ushort word, byte mark)[] DataWords { get; }

    /// <inheritdoc />
    protected override IEnumerable<(long sync, long mark, byte value, byte[] crcPrefix)> FindMarks(Cells cells)
    {
        // Past the end by the longest field, so fields that wrap the index are read whole
        long end      = cells.Length + (1024 + 64) * 16L;
        ulong register = 0;
        long  skipTo   = 0;

        for(long c = 0; c < end; c++)
        {
            register = (register << 1 | (cells[c] ? 1u : 0)) & 0xFFFF_FFFF;

            // The 16 cells ending here start at c - 15
            long start = c - 15;

            if(start < skipTo || start < 0) continue;

            ushort word   = (ushort)register;
            ushort before = (ushort)(register >> 16);
            byte   mark   = 0;

            // Marks follow the sync bytes of the gap, FF (or the 00 of the gap itself): a mark's cells somewhere else
            // are data that has them by chance
            if(before is not (SYNC_FF or SYNC_00 or SYNC_00_ALT)) continue;

            if(word == ID_WORD)
                mark = ID_MARK;
            else
            {
                foreach((ushort data, byte value) in DataWords)
                {
                    if(word != data) continue;

                    mark = value;

                    break;
                }
            }

            if(mark == 0) continue;

            // Nothing syncs the mark: an ID mark counts if its CRC is right, as data that has the pattern by chance
            // does not pass it
            if(mark == ID_MARK && Crc16([], mark, cells.ReadBytes(start + BYTE_CELLS, IdBytes)) != 0) continue;

            yield return (start, start, mark, []);

            skipTo = start + 16;
        }
    }
}

/// <summary>
///     Decodes Intel M2FM tracks, as the iSBC 202 controller of the MDS 800, Series II and III development systems
///     writes them: an ID field of mark 0E, track, 0, sector, 0 and CRC, a data field of mark 0B (08 deleted), 128
///     bytes and CRC, 52 sectors on a track. The CRC is CCITT, as IBM's but seeded with 0, over the mark and the
///     field (Intel iSBC 202 Hardware Reference Manual, 1977; the seed from the disk-image tools that read these
///     disks).
/// </summary>
public sealed class IntelM2fmDecoder : M2fmDecoder
{
    static readonly (ushort word, byte mark)[] _dataWords =
        [(Cells(0x0B, 0x70), DATA_MARK), (Cells(0x08, 0x72), DELETED_DATA_MARK)];

    /// <inheritdoc />
    public override FloppyEncoding[] Encodings => [FloppyEncoding.M2fmIntel];

    /// <inheritdoc />
    protected override FloppyEncoding Encoding => FloppyEncoding.M2fmIntel;

    /// <inheritdoc />
    protected override (ushort word, byte mark)[] DataWords => _dataWords;

    /// <summary>The byte of data bits an address mark is: the CRC covers it</summary>
    public static byte MarkByte(byte mark) =>
        mark switch
        {
            ID_MARK           => 0x0E,
            DELETED_DATA_MARK => 0x08,
            _                 => 0x0B
        };

    /// <inheritdoc />
    protected override byte RecordedMark(byte value) => MarkByte(value);

    /// <inheritdoc />
    protected override ushort Crc16(byte[] prefix, byte mark, byte[] field) =>
        FloppyCrc.Update(FloppyCrc.Update(0, MarkByte(mark)), field);
}

/// <summary>
///     Decodes Hewlett-Packard M2FM tracks (the 9885, 9895 and 7902 drives): the Intel ID mark, data marks 0A and 0F
///     (deleted), an ID field of cylinder, sector and CRC, 256 bytes of data and CRC. The CRC does not cover the mark,
///     is seeded with FFFF and runs over each byte least significant bit first. From the layout the disk-image tools
///     that read these disks use; no HP disk was available to check it against.
/// </summary>
public sealed class HpM2fmDecoder : M2fmDecoder
{
    static readonly (ushort word, byte mark)[] _dataWords =
        [(Cells(0x0A, 0x70), DATA_MARK), (Cells(0x0F, 0x70), DELETED_DATA_MARK)];

    /// <inheritdoc />
    public override FloppyEncoding[] Encodings => [FloppyEncoding.M2fmIntel];

    /// <inheritdoc />
    protected override FloppyEncoding Encoding => FloppyEncoding.M2fmIntel;

    /// <inheritdoc />
    protected override (ushort word, byte mark)[] DataWords => _dataWords;

    /// <inheritdoc />
    protected override int IdBytes => 4;

    /// <inheritdoc />
    protected override (int cylinder, int head, int sector, int sizeCode) Address(byte[] id) => (id[0], 0, id[1], 1);

    /// <inheritdoc />
    protected override int DataLength(Cells cells, long mark, byte[] prefix, byte value, byte[] id) => 256;

    /// <inheritdoc />
    protected override byte RecordedMark(byte value) => value == DELETED_DATA_MARK ? (byte)0x0F : (byte)0x0A;

    /// <inheritdoc />
    protected override ushort Crc16(byte[] prefix, byte mark, byte[] field)
    {
        ushort crc = 0xFFFF;

        foreach(byte b in field) crc = FloppyCrc.Update(crc, Reverse(b));

        return crc;
    }

    /// <summary>A byte with its bits in the opposite order</summary>
    public static byte Reverse(byte value)
    {
        int reversed = 0;

        for(int i = 0; i < 8; i++) reversed = reversed << 1 | value >> i & 1;

        return (byte)reversed;
    }
}