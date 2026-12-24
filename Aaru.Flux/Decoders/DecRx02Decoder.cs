// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : DecRx02Decoder.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Flux decoding.
//
// --[ Description ] ----------------------------------------------------------
//
//     Decodes the tracks of DEC RX02 disks, FM headers and M2FM double density data.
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
///     Decodes DEC RX02 tracks. Every ID field is FM (4 µs bit cells on the 8" disk at 360 rpm): FE with the C7 clock,
///     track, 0, sector (1 to 26), 0 and the IBM CRC. The data mark says the density of the data field: FB (F8 deleted)
///     for 128 bytes of FM, as the RX01 writes; FD (F9 deleted) for 256 bytes of DEC's modified MFM at twice the rate
///     (2 µs bit cells), right after the mark. That modified MFM is MFM but for one rule: a run of exactly four one
///     bits between zeros, 011110, is recorded as the cells 0 10 00 10 00 10 instead of MFM's 0 01 01 01 01 00 (the
///     first cell being the data cell of the leading zero). The CRC is IBM's over the mark, the data and the CRC, in
///     either density. The track is read as cells of the double density (1 µs), each FM cell two of them.
/// </summary>
/// <remarks>
///     From DEC's RX02 Floppy Disk System User's Guide (EK-RX02-UG-001) and Technical Manual (EK-0RX02-TM-001), with
///     the cell rule as Eric Smith quotes it (cctalk, January 2016) and as HxC Floppy Emulator's RX02 track format
///     decodes it, whose alignment of the double density cells after the mark is followed here. No flux of an RX02 disk
///     was found: the decoder is tested on tracks written by an encoder of these facts.
/// </remarks>
public sealed class DecRx02Decoder : SectorScanDecoder
{
    /// <summary>Cells of the track per FM cell</summary>
    const int FM_SCALE = 2;
    /// <summary>Cells of an FM byte at the track's cells</summary>
    const int FM_BYTE_CELLS = 16 * FM_SCALE;
    /// <summary>Cells of a double density byte</summary>
    const int MFM_BYTE_CELLS = 16;
    /// <summary>Most cells between an ID field and its data field</summary>
    const int MAX_ID_TO_DATA_CELLS = 64 * FM_BYTE_CELLS;
    /// <summary>ID mark</summary>
    const byte ID_MARK = 0xFE;
    /// <summary>Data mark of a single density sector</summary>
    const byte SD_MARK = 0xFB;
    /// <summary>Data mark of a deleted single density sector</summary>
    const byte SD_DELETED = 0xF8;
    /// <summary>Data mark of a double density sector</summary>
    const byte DD_MARK = 0xFD;
    /// <summary>Data mark of a deleted double density sector</summary>
    const byte DD_DELETED = 0xF9;
    /// <summary>Clock of the marks</summary>
    const byte MARK_CLOCK = 0xC7;

    /// <summary>The DEC cells of 011110, from the data cell of the first zero</summary>
    static readonly bool[] _dec = Pattern("01000100010");
    /// <summary>The MFM cells of 011110, from the data cell of the first zero</summary>
    static readonly bool[] _mfm = Pattern("00101010100");

    static readonly ushort _idWord        = FmWord(ID_MARK);
    static readonly ushort _sdWord        = FmWord(SD_MARK);
    static readonly ushort _sdDeletedWord = FmWord(SD_DELETED);
    static readonly ushort _ddWord        = FmWord(DD_MARK);
    static readonly ushort _ddDeletedWord = FmWord(DD_DELETED);

    /// <inheritdoc />
    public override FloppyEncoding[] Encodings => [FloppyEncoding.M2fmDec];

    /// <inheritdoc />
    public override CellCode Code => CellCode.Mfm;

    /// <inheritdoc />
    public override CheckStrength Strength => CheckStrength.Crc16;

    /// <inheritdoc />
    protected override FloppyEncoding Encoding => FloppyEncoding.M2fmDec;

    static bool[] Pattern(string cells)
    {
        bool[] pattern = new bool[cells.Length];

        for(int i = 0; i < cells.Length; i++) pattern[i] = cells[i] == '1';

        return pattern;
    }

    /// <summary>The 16 FM cells of a mark: clock C7 in the even cells, data in the odd ones</summary>
    static ushort FmWord(byte data)
    {
        int word = 0;

        for(int i = 7; i >= 0; i--) word = word << 2 | (MARK_CLOCK >> i & 1) << 1 | data >> i & 1;

        return (ushort)word;
    }

    /// <summary>FM bytes at the track's cells: the data cell of each bit two FM cells after its clock</summary>
    /// <param name="cells">The cells</param>
    /// <param name="cell">Cell of the clock of the first bit</param>
    /// <param name="count">Bytes</param>
    /// <returns>The bytes</returns>
    public static byte[] ReadFm(Cells cells, long cell, int count)
    {
        byte[] bytes = new byte[count];

        for(int b = 0; b < count; b++)
        {
            int value = 0;

            for(int i = 0; i < 8; i++)
                value = value << 1 | (cells[cell + b * FM_BYTE_CELLS + i * 2 * FM_SCALE + FM_SCALE] ? 1 : 0);

            bytes[b] = (byte)value;
        }

        return bytes;
    }

    /// <summary>
    ///     Bytes of DEC's modified MFM: the cells are read, every 011110 recorded the DEC way is put back as MFM, and
    ///     the MFM is decoded. The data cell before the first is taken as a zero.
    /// </summary>
    /// <param name="cells">The cells</param>
    /// <param name="cell">Cell of the clock of the first bit</param>
    /// <param name="count">Bytes</param>
    /// <returns>The bytes</returns>
    public static byte[] ReadDec(Cells cells, long cell, int count)
    {
        // a[0] is the data cell before the field, then the field's cells: data cells are at even indexes
        bool[] a = new bool[count * MFM_BYTE_CELLS + 1];

        for(int i = 1; i < a.Length; i++) a[i] = cells[cell + i - 1];

        Replace(a, _dec, _mfm);

        byte[] bytes = new byte[count];

        for(int b = 0; b < count; b++)
        {
            int value = 0;

            for(int i = 0; i < 8; i++) value = value << 1 | (a[2 + b * MFM_BYTE_CELLS + i * 2] ? 1 : 0);

            bytes[b] = (byte)value;
        }

        return bytes;
    }

    /// <summary>
    ///     Replaces, from the start, every occurrence of a pattern of 11 cells that starts at a data cell (an even
    ///     index) with another; two may share the zero that ends one and starts the next
    /// </summary>
    /// <param name="a">The cells, data cells at even indexes</param>
    /// <param name="from">The pattern to find</param>
    /// <param name="to">What it is replaced with</param>
    public static void Replace(bool[] a, bool[] from, bool[] to)
    {
        for(int off = 0; off + from.Length <= a.Length;)
        {
            bool match = true;

            for(int i = 0; i < from.Length && match; i++) match = a[off + i] == from[i];

            if(!match)
            {
                off += 2;

                continue;
            }

            Array.Copy(to, 0, a, off, to.Length);
            off += from.Length - 1;
        }
    }

    static bool Check(byte mark, byte[] bytes) => FloppyCrc.Update(FloppyCrc.Compute(mark), bytes) == 0;

    /// <summary>
    ///     The FM marks of the track: the cell of the clock of their first bit and their data byte. An FM cell is two
    ///     cells, one with the transition if any and one without, so the marks are looked for in either phase.
    /// </summary>
    static IEnumerable<(long start, byte mark)> Marks(Cells cells)
    {
        long  end    = cells.Length + 4 * MAX_ID_TO_DATA_CELLS;
        uint[] phase = new uint[2];

        for(long c = 0; c < end; c++)
        {
            int p = (int)(c & 1);

            phase[p] = phase[p] << 1 | (cells[c] ? 1u : 0);

            // The other phase must be empty over the mark
            if((ushort)phase[1 - p] != 0) continue;

            ushort word = (ushort)phase[p];
            byte   mark;

            if(word == _idWord)
                mark = ID_MARK;
            else if(word == _ddWord)
                mark = DD_MARK;
            else if(word == _ddDeletedWord)
                mark = DD_DELETED;
            else if(word == _sdWord)
                mark = SD_MARK;
            else if(word == _sdDeletedWord)
                mark = SD_DELETED;
            else
                continue;

            yield return (c - 30, mark);
        }
    }

    /// <summary>
    ///     The fields of the track, only if one of them is of double density: a track of single density only is the
    ///     RX01's, IBM 3740 FM, which the IBM FM decoder reads
    /// </summary>
    protected override IEnumerable<Found> Scan(Cells cells)
    {
        List<Found> found = ScanAll(cells).ToList();

        return found.Any(static f => f.ByteCells == MFM_BYTE_CELLS) ? found : [];
    }

    /// <summary>The fields of the track, of either density</summary>
    IEnumerable<Found> ScanAll(Cells cells)
    {
        long  idAt   = -1;
        int[] id     = null;
        long  skipTo = 0;

        foreach((long start, byte mark) in Marks(cells))
        {
            if(start < skipTo) continue;

            if(mark == ID_MARK)
            {
                if(start >= cells.Length) yield break;

                byte[] field = ReadFm(cells, start + FM_BYTE_CELLS, 6);

                idAt = Check(ID_MARK, field) ? start : -1;
                id   = [field[0], field[1], field[2], field[3]];

                continue;
            }

            if(idAt < 0 || start - idAt > MAX_ID_TO_DATA_CELLS) continue;

            long   data = start + FM_BYTE_CELLS;
            byte[] bytes;
            int    byteCells;

            if(mark is SD_MARK or SD_DELETED)
            {
                bytes     = ReadFm(cells, data, 128 + 2);
                byteCells = FM_BYTE_CELLS;
            }
            else
            {
                byteCells = MFM_BYTE_CELLS;
                bytes     = ReadDec(cells, data, 256 + 2);

                // The double density cells follow the mark's in the phase its clock cells have; where a drive's
                // cells are shifted from it, the CRC tells the shift
                if(!Check(mark, bytes))
                {
                    foreach(long shift in (long[])[-1, 1, -2, 2])
                    {
                        byte[] shifted = ReadDec(cells, data + shift, 256 + 2);

                        if(!Check(mark, shifted)) continue;

                        data  += shift;
                        bytes =  shifted;

                        break;
                    }
                }
            }

            bool deleted = mark is SD_DELETED or DD_DELETED;

            yield return new Found(id[0], id[1], id[2], id[3], deleted ? SD_DELETED : SD_MARK, idAt, start, data,
                                   byteCells, bytes, Check(mark, bytes))
            {
                MarkBytes = [mark]
            };

            idAt   = -1;
            skipTo = data + (long)bytes.Length * byteCells;
        }
    }

    /// <inheritdoc />
    public override byte[] ReadField(byte[] bits, uint length, RecoverableField field, long available = 0)
    {
        Cells cells = new(bits, length, available);

        return field.ByteCells == FM_BYTE_CELLS
                   ? ReadFm(cells, field.DataCell, field.Bytes.Length)
                   : ReadDec(cells, field.DataCell, field.Bytes.Length);
    }

    /// <inheritdoc />
    public override bool Verify(RecoverableField field, byte[] bytes) =>
        Check(field.MarkBytes?[0] ?? field.Mark, bytes);

    /// <inheritdoc />
    public override (int Offset, int Length) DataRange(RecoverableField field) =>
        (0, Math.Max(0, field.Bytes.Length - 2));
}