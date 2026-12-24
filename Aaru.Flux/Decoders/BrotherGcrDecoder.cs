// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : BrotherGcrDecoder.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Flux decoding.
//
// --[ Description ] ----------------------------------------------------------
//
//     Decodes the GCR of Brother word processor disks.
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
using Aaru.CommonTypes.Structs;
using Aaru.Flux.Recovery;

namespace Aaru.Flux.Decoders;

/// <summary>
///     Decodes the GCR of Brother word processors (WP-1, WP-2, WP-3400 and the like, 3.5" disks of 78 tracks and 12
///     sectors of 256 bytes on one side). Five bits of data are eight cells, the 32 words with no two zeros in a row
///     that start with a one, in ascending order. A sector is a header record and a data record, each after a sync of
///     more than twenty ones and a zero: the header is the words 1, the track, the sector and 18, the data record the
///     word 23, 256 bytes and a 24-bit check followed by three bits <c>010</c> and the words 24 and 26. The track and
///     the sector are each a pair of words, built from the number as <see cref="Pair" /> does. The 24-bit check is a
///     CRC with the polynomial 0x000201 over the 256 bytes that starts from the first byte, not from zero, and is
///     stored most significant byte first. The layout was worked out from SuperCard Pro dumps of a WP-3400 disk against
///     its sector image; the check was found by the user 202729 on Stack Overflow and is documented in the FluxEngine
///     project's Brother notes (GPL-2.0, read for the facts only).
/// </summary>
public sealed class BrotherGcrDecoder : IRecoverableDecoder
{
    /// <summary>Ones that make a sync; the drives write 53, no word makes more than twelve</summary>
    const int SYNC_MINIMUM = 24;
    /// <summary>Cells of a word</summary>
    const int WORD_CELLS = 8;
    /// <summary>Word that starts a header record</summary>
    const int HEADER_MARK = 1;
    /// <summary>Word that ends a header record</summary>
    const int HEADER_END = 18;
    /// <summary>Word that starts a data record</summary>
    const int DATA_MARK = 23;
    /// <summary>Words of a header record after its sync and zero: mark, track, sector, end</summary>
    const int HEADER_WORDS = 6;
    /// <summary>Words of a data record after its mark: 256 bytes, 24 bits of check, 3 bits of trailer</summary>
    const int DATA_WORDS = 415;
    /// <summary>Words of the trailer that follow the payload, 24 then 26</summary>
    const int TRAILER_WORDS = 2;
    /// <summary>Bytes of data of a sector</summary>
    const int DATA_BYTES = 256;
    /// <summary>Bytes of a data record that the field holds: data and check</summary>
    const int FIELD_BYTES = DATA_BYTES + 3;
    /// <summary>Most cells from the end of a header record to the sync of its data record</summary>
    const int MAX_GAP = 1500;
    /// <summary>Polynomial of the 24-bit CRC of a data record</summary>
    const uint CRC_POLYNOMIAL = 0x000201;
    /// <summary>Cells per byte, 12.8 really: 5 bits are 8 cells; only used to place cells of a byte</summary>
    const int BYTE_CELLS = 13;

    /// <summary>Word of eight cells to the number it stands for, -1 for those that are no code</summary>
    static readonly sbyte[] _decode = BuildDecode();

    static sbyte[] BuildDecode()
    {
        sbyte[] table = new sbyte[256];

        for(int i = 0; i < table.Length; i++) table[i] = -1;

        int number = 0;

        for(int word = 0x80; word < 0x100 && number < 32; word++)
        {
            // No two zeros in a row
            if((~word & ~word >> 1 & 0x7F) != 0) continue;

            table[word] = (sbyte)number++;
        }

        return table;
    }

    /// <summary>Track numbers or sector numbers to the pairs of words that record them, and back</summary>
    static readonly Dictionary<int, int> _numbers = BuildNumbers();

    static Dictionary<int, int> BuildNumbers()
    {
        Dictionary<int, int> numbers = [];

        for(int v = 0; v < 78; v++)
        {
            (int first, int second) = Pair(v);
            numbers[first << 5 | second] = v;
        }

        return numbers;
    }

    /// <summary>The pair of words that record a track or a sector number, as found on a real disk</summary>
    /// <param name="v">The number</param>
    /// <returns>The first and the second word, as numbers from 0 to 31</returns>
    internal static (int first, int second) Pair(int v) =>
        ((9 * v + 25 + (v >= 47 ? 18 : 0)) & 31, (16 - 9 * v + (v >= 16 ? 23 : 0)) & 31);

    /// <inheritdoc />
    public FloppyEncoding[] Encodings => [FloppyEncoding.BrotherGcr];

    /// <inheritdoc />
    public CheckStrength Strength => CheckStrength.Crc16;

    /// <inheritdoc />
    public CellCode Code => CellCode.Gcr;

    /// <inheritdoc />
    public (int Offset, int Length) DataRange(RecoverableField field) => (0, DATA_BYTES);

    /// <inheritdoc />
    public RecoverableField[] Fields(byte[] bits, uint length, long available = 0)
    {
        if(length == 0) return [];

        Cells                   cells       = new(bits, length, available);
        List<RecoverableField>  fields      = [];
        Dictionary<string, int> occurrences = [];

        foreach(Record record in Records(cells))
        {
            string key = $"{record.Track}/0/{record.Sector}/1";
            occurrences.TryGetValue(key, out int n);
            occurrences[key] = n + 1;

            fields.Add(new RecoverableField($"{key}#{n}", record.HeaderSync, record.DataCell, BYTE_CELLS, DATA_MARK,
                                            record.Data, record.DataOk)
            {
                IdCell = record.HeaderSync
            });
        }

        return fields.ToArray();
    }

    /// <inheritdoc />
    public byte[] ReadField(byte[] bits, uint length, RecoverableField field, long available = 0) =>
        ReadData(new Cells(bits, length, available), field.DataCell, out _);

    /// <inheritdoc />
    public bool Verify(RecoverableField field, byte[] bytes) => CrcOk(bytes);

    /// <inheritdoc />
    public ErrorNumber Decode(BitstreamInfo info, byte[] bits, uint[] indexOffsets, byte[] weakMask,
                              out FloppyTrackInfo track, out FloppySectorInfo[] sectors, out byte[] data)
    {
        track   = default(FloppyTrackInfo);
        sectors = [];
        data    = [];

        if(bits is null || info.BitLength == 0) return ErrorNumber.InvalidArgument;

        Cells                  cells  = new(bits, info.BitLength);
        List<FloppySectorInfo> found  = [];
        List<byte>             buffer = [];

        foreach(Record record in Records(cells))
        {
            if(record.HeaderSync >= info.BitLength) continue;

            FloppySectorFlags flags = FloppySectorFlags.None;

            if(!record.DataOk) flags |= FloppySectorFlags.DataCrcError;

            long end = record.DataCell + (DATA_WORDS + TRAILER_WORDS + 1) * WORD_CELLS;

            if(end > info.BitLength) flags |= FloppySectorFlags.DataWrapsIndex;

            if(weakMask is not null && GcrCells.Weak(weakMask, info.BitLength, record.HeaderSync, end))
                flags |= FloppySectorFlags.Weak;

            found.Add(new FloppySectorInfo
            {
                BitOffset     = (uint)record.HeaderSync,
                DataBitOffset = (uint)record.DataCell,
                Offset        = (uint)buffer.Count,
                Length        = DATA_BYTES,
                IdCylinder    = (ushort)record.Track,
                IdHead        = (byte)info.Head,
                IdSector      = (ushort)record.Sector,
                IdSizeCode    = 1,
                Flags         = flags,
                Status        = record.DataOk ? SectorStatus.Dumped : SectorStatus.Errored
            });

            buffer.AddRange(record.Data.AsSpan(0, DATA_BYTES).ToArray());
        }

        if(found.Count == 0) return ErrorNumber.NoData;

        double cellTime = info.NominalCellTime > 0 ? info.NominalCellTime / 1000.0 : 0;

        track = new FloppyTrackInfo
        {
            Head         = info.Head,
            Track        = info.Track,
            SubTrack     = info.SubTrack,
            Encoding     = FloppyEncoding.BrotherGcr,
            SectorCount  = (ushort)found.Count,
            DataRateKbps = cellTime > 0 ? (ushort)Math.Round(1e6 / cellTime) : (ushort)0,
            Rpm          = cellTime > 0 ? (ushort)Math.Round(60e9 / (info.BitLength * cellTime)) : (ushort)0
        };

        sectors = found.ToArray();
        data    = buffer.ToArray();

        return ErrorNumber.NoError;
    }

    /// <summary>A header record and the data record after it</summary>
    readonly record struct Record(long HeaderSync, long DataCell, int Track, int Sector, byte[] Data, bool DataOk);

    /// <summary>The word of eight cells from a cell, -1 if it is no code</summary>
    static int Word(Cells cells, long cell)
    {
        int word = 0;

        for(int i = 0; i < WORD_CELLS; i++) word = word << 1 | (cells[cell + i] ? 1 : 0);

        return _decode[word];
    }

    /// <summary>
    ///     The bytes of a data record whose mark starts at a cell: 256 of data and the 3 of check, as the 5-bit
    ///     numbers of its words pack
    /// </summary>
    /// <param name="cells">Cells</param>
    /// <param name="cell">First cell of the mark word</param>
    /// <param name="ok">Whether every word is a code and the trailer is there</param>
    /// <returns>The bytes</returns>
    static byte[] ReadData(Cells cells, long cell, out bool ok)
    {
        ok = Word(cells, cell) == DATA_MARK;

        byte[] bytes = new byte[FIELD_BYTES];
        long   bits  = 0;
        int    count = 0;
        int    next  = 0;

        for(int i = 1; i <= DATA_WORDS; i++)
        {
            int number = Word(cells, cell + i * WORD_CELLS);

            if(number < 0)
            {
                ok     = false;
                number = 0;
            }

            bits  = bits << 5 | (uint)number;
            count += 5;

            while(count >= 8 && next < FIELD_BYTES)
            {
                bytes[next++] =  (byte)(bits >> (count - 8));
                count         -= 8;
            }

            bits &= (1L << count) - 1;
        }

        // The three bits left after the 24 of check, and the two words after the payload
        if(count != 3 || bits != 0b010 || Word(cells, cell + (DATA_WORDS + 1) * WORD_CELLS) != 24 ||
           Word(cells, cell + (DATA_WORDS + 2) * WORD_CELLS) != 26)
            ok = false;

        if(!CrcOk(bytes)) ok = false;

        return bytes;
    }

    /// <summary>Whether the 24 bits after the data are the CRC of the data</summary>
    static bool CrcOk(byte[] bytes)
    {
        if(bytes.Length < FIELD_BYTES) return false;

        // The register starts as the first byte; each following byte is shifted in after eight steps of the polynomial
        uint crc = bytes[0];

        for(int i = 1; i < DATA_BYTES; i++)
        {
            for(int bit = 0; bit < 8; bit++) crc = (crc & 0x800000) != 0 ? crc << 1 ^ CRC_POLYNOMIAL : crc << 1;

            crc = (crc ^ bytes[i]) & 0xFFFFFF;
        }

        return crc == (uint)(bytes[DATA_BYTES] << 16 | bytes[DATA_BYTES + 1] << 8 | bytes[DATA_BYTES + 2]);
    }

    /// <summary>Every sector of the track whose header record has a data record after it, with both read</summary>
    static IEnumerable<Record> Records(Cells cells)
    {
        long c = 0;

        while(c < cells.Length && GcrCells.NextSync(cells, c, cells.Length, SYNC_MINIMUM, out long sync, out long end))
        {
            // The sync is its ones and a zero, then the words
            long start = end + 1;

            if(Word(cells, start) != HEADER_MARK || Word(cells, start + (HEADER_WORDS - 1) * WORD_CELLS) != HEADER_END)
            {
                c = end;

                continue;
            }

            int[] header = new int[HEADER_WORDS];
            bool  valid  = true;

            for(int i = 0; i < HEADER_WORDS; i++)
            {
                header[i] = Word(cells, start + i * WORD_CELLS);

                if(header[i] < 0) valid = false;
            }

            int track  = -1;
            int sector = -1;

            if(valid)
            {
                if(!_numbers.TryGetValue(header[1] << 5 | header[2], out track)) valid = false;

                if(!_numbers.TryGetValue(header[3] << 5 | header[4], out sector)) valid = false;
            }

            long headerEnd = start + HEADER_WORDS * WORD_CELLS;

            if(!valid)
            {
                c = end;

                continue;
            }

            if(!GcrCells.NextSync(cells, headerEnd, headerEnd + MAX_GAP, SYNC_MINIMUM, out _, out long dataEnd))
            {
                c = end;

                continue;
            }

            long   dataStart = dataEnd + 1;
            byte[] bytes     = ReadData(cells, dataStart, out bool ok);

            if(Word(cells, dataStart) != DATA_MARK)
            {
                c = end;

                continue;
            }

            yield return new Record(sync, dataStart, track, sector, bytes, ok);

            c = dataStart + (DATA_WORDS + TRAILER_WORDS + 1) * WORD_CELLS;
        }
    }
}