// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : AmigaDecoder.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Flux decoding.
//
// --[ Description ] ----------------------------------------------------------
//
//     Decodes AmigaDOS MFM tracks.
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
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Flux.Recovery;

namespace Aaru.Flux.Decoders;

/// <summary>
///     Decodes AmigaDOS tracks: MFM cells, sectors that each start with two A1 syncs and hold their header and data as
///     the odd bits of every long word, then the even ones, with XOR checksums
/// </summary>
public sealed class AmigaDecoder : IRecoverableDecoder
{
    /// <summary>Two A1 with the clock between bits 4 and 5 missing</summary>
    const uint SYNC = 0x4489_4489;
    /// <summary>Cells of the two syncs</summary>
    const int SYNC_CELLS = 32;
    /// <summary>Bytes of a sector after its syncs: info, label, header checksum, data checksum, data</summary>
    const int SECTOR_BYTES = 4 + 16 + 4 + 4 + 512;
    /// <summary>Cells per byte</summary>
    const int BYTE_CELLS = 16;
    /// <summary>Where the data is in a sector's bytes</summary>
    const int DATA_OFFSET = 28;
    /// <summary>Where the label is in a sector's bytes</summary>
    const int LABEL_OFFSET = 4;
    /// <summary>Bytes of the label of a sector: operating system recovery information</summary>
    const int LABEL_BYTES = 16;
    /// <summary>Bytes of data of a sector</summary>
    const int DATA_BYTES = 512;
    /// <summary>The bits of a long word that carry data, in its odd and in its even half</summary>
    const uint DATA_BITS = 0x5555_5555;

    /// <inheritdoc />
    public FloppyEncoding[] Encodings => [FloppyEncoding.AmigaMfm];

    /// <inheritdoc />
    public CheckStrength Strength => CheckStrength.Xor32;

    /// <inheritdoc />
    public CellCode Code => CellCode.Mfm;

    /// <inheritdoc />
    public (int Offset, int Length) DataRange(RecoverableField field) => (DATA_OFFSET, DATA_BYTES);

    /// <inheritdoc />
    public IReadOnlyDictionary<SectorTagType, byte[]> Tags(RecoverableField field) =>
        field.Bytes is { Length: >= SECTOR_BYTES }
            ? new Dictionary<SectorTagType, byte[]>
            {
                [SectorTagType.AmigaSectorLabel] = field.Bytes.AsSpan(LABEL_OFFSET, LABEL_BYTES).ToArray()
            }
            : new Dictionary<SectorTagType, byte[]>();

    /// <inheritdoc />
    public RecoverableField[] Fields(byte[] bits, uint length, long available = 0)
    {
        if(length == 0) return [];

        Cells                   cells       = new(bits, length, available);
        List<RecoverableField>  fields      = [];
        Dictionary<string, int> occurrences = [];

        foreach((long sync, byte[] bytes, bool headerOk, bool dataOk) in Sectors(cells))
        {
            // Without a header that passes its check, the sector has no address to be read by
            if(!headerOk) continue;

            string key = Key(bytes);
            occurrences.TryGetValue(key, out int n);
            occurrences[key] = n + 1;

            fields.Add(new RecoverableField($"{key}#{n}", sync, sync + SYNC_CELLS, BYTE_CELLS, 0, bytes, dataOk)
            {
                IdCell = sync
            });
        }

        return fields.ToArray();
    }

    /// <inheritdoc />
    public byte[] ReadField(byte[] bits, uint length, RecoverableField field, long available = 0) =>
        Read(new Cells(bits, length, available), field.DataCell);

    /// <inheritdoc />
    public bool Verify(RecoverableField field, byte[] bytes) => HeaderOk(bytes) && DataOk(bytes);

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

        foreach((long sync, byte[] bytes, bool headerOk, bool dataOk) in Sectors(cells))
        {
            if(sync >= info.BitLength) break;

            uint             value  = Long(bytes, 0);
            FloppySectorFlags flags = FloppySectorFlags.None;

            if(!headerOk) flags |= FloppySectorFlags.IdCrcError;

            if(!dataOk) flags |= FloppySectorFlags.DataCrcError;

            long end = sync + SYNC_CELLS + SECTOR_BYTES * BYTE_CELLS;

            if(end > info.BitLength) flags |= FloppySectorFlags.DataWrapsIndex;

            if(weakMask is not null && Weak(weakMask, info.BitLength, sync, end)) flags |= FloppySectorFlags.Weak;

            found.Add(new FloppySectorInfo
            {
                BitOffset     = (uint)sync,
                DataBitOffset = (uint)sync,
                Offset        = (uint)buffer.Count,
                Length        = DATA_BYTES,
                IdCylinder    = (ushort)((value >> 16 & 0xFF) >> 1),
                IdHead        = (byte)(value >> 16 & 1),
                IdSector      = (ushort)(value >> 8 & 0xFF),
                IdSizeCode    = 2,
                Flags         = flags,
                Status        = headerOk && dataOk ? SectorStatus.Dumped : SectorStatus.Errored
            });

            buffer.AddRange(bytes.AsSpan(DATA_OFFSET, DATA_BYTES).ToArray());
        }

        if(found.Count == 0) return ErrorNumber.NoData;

        double cellTime = info.NominalCellTime > 0 ? info.NominalCellTime / 1000.0 : 0;

        track = new FloppyTrackInfo
        {
            Head         = info.Head,
            Track        = info.Track,
            SubTrack     = info.SubTrack,
            Encoding     = FloppyEncoding.AmigaMfm,
            SectorCount  = (ushort)found.Count,
            DataRateKbps = cellTime > 0 ? (ushort)Math.Round(1e6 / (2 * cellTime)) : (ushort)0,
            Rpm          = cellTime > 0 ? (ushort)Math.Round(60e9 / (info.BitLength * cellTime)) : (ushort)0
        };

        sectors = found.ToArray();
        data    = buffer.ToArray();

        return ErrorNumber.NoError;
    }

    /// <summary>
    ///     Every sector of the track: where its syncs start, its bytes in the order of the sector (info, label, header
    ///     checksum, data checksum, data), and whether its header and its data pass their checksums
    /// </summary>
    static IEnumerable<(long sync, byte[] bytes, bool headerOk, bool dataOk)> Sectors(Cells cells)
    {
        // Past the end by a sector, so sectors that wrap the index are read whole: AmigaDOS writes a track at once,
        // starting anywhere
        long end      = cells.Length + (SYNC_CELLS + SECTOR_BYTES * BYTE_CELLS);
        uint register = 0;
        long skipTo   = 0;

        for(long c = 0; c < end; c++)
        {
            register = register << 1 | (cells[c] ? 1u : 0);

            long sync = c - (SYNC_CELLS - 1);

            if(register != SYNC || sync < skipTo || sync < 0) continue;

            // More syncs than two: the sector starts after the last
            long data = sync + SYNC_CELLS;

            while(cells.Word(data) == 0x4489) data += 16;

            byte[] bytes = Read(cells, data);

            yield return (data - SYNC_CELLS, bytes, HeaderOk(bytes), DataOk(bytes));

            skipTo = data + 64;
        }
    }

    /// <summary>A sector's bytes, from where its info starts</summary>
    static byte[] Read(Cells cells, long cell)
    {
        byte[] bytes = new byte[SECTOR_BYTES];

        // Info, then the four longs of the label, each block its odd halves and then its even ones
        Put(bytes, 0, cells, cell,        1);
        Put(bytes, 4, cells, cell + 64,   4);
        Put(bytes, 20, cells, cell + 320, 1);
        Put(bytes, 24, cells, cell + 384, 1);
        Put(bytes, DATA_OFFSET, cells, cell + 448, DATA_BYTES / 4);

        return bytes;
    }

    /// <summary>
    ///     A block of long words stored as their odd bits, then their even bits: <paramref name="count" /> raw longs of
    ///     odd halves from <paramref name="cell" />, as many of even halves after them
    /// </summary>
    static void Put(byte[] bytes, int offset, Cells cells, long cell, int count)
    {
        for(int i = 0; i < count; i++)
        {
            uint odd   = Raw(cells, cell + i * 32);
            uint even  = Raw(cells, cell + (count + i) * 32);
            uint value = (odd & DATA_BITS) << 1 | even & DATA_BITS;

            bytes[offset + i * 4]     = (byte)(value >> 24);
            bytes[offset + i * 4 + 1] = (byte)(value >> 16);
            bytes[offset + i * 4 + 2] = (byte)(value >> 8);
            bytes[offset + i * 4 + 3] = (byte)value;
        }
    }

    /// <summary>The 32 cells from one, the first in the most significant bit</summary>
    static uint Raw(Cells cells, long cell) => (uint)cells.Word(cell) << 16 | cells.Word(cell + 16);

    /// <summary>A long word of a sector's bytes, most significant byte first</summary>
    static uint Long(byte[] bytes, int offset) =>
        (uint)(bytes[offset] << 24 | bytes[offset + 1] << 16 | bytes[offset + 2] << 8 | bytes[offset + 3]);

    /// <summary>
    ///     The checksum of long words: the XOR of their cells as stored, each in its odd and its even half, the clocks
    ///     taken out
    /// </summary>
    static uint Checksum(byte[] bytes, int offset, int count)
    {
        uint sum = 0;

        for(int i = 0; i < count; i++)
        {
            uint value = Long(bytes, offset + i * 4);
            sum ^= value >> 1 & DATA_BITS ^ value & DATA_BITS;
        }

        return sum;
    }

    /// <summary>Whether the info and label pass the header checksum</summary>
    static bool HeaderOk(byte[] bytes) => bytes.Length >= SECTOR_BYTES && Checksum(bytes, 0, 5) == Long(bytes, 20);

    /// <summary>Whether the data passes the data checksum</summary>
    static bool DataOk(byte[] bytes) =>
        bytes.Length >= SECTOR_BYTES && Checksum(bytes, DATA_OFFSET, DATA_BYTES / 4) == Long(bytes, 24);

    /// <summary>The address of a sector, cylinder/head/sector/size, from its info</summary>
    static string Key(byte[] bytes)
    {
        uint value = Long(bytes, 0);
        int  track = (int)(value >> 16 & 0xFF);

        return $"{track >> 1}/{track & 1}/{value >> 8 & 0xFF}/2";
    }

    /// <summary>Whether any cell of a span is weak, the span wrapping at the end of the track</summary>
    static bool Weak(byte[] mask, uint length, long from, long to)
    {
        for(long c = from; c < to; c++)
        {
            long i = c % length;

            if((mask[i >> 3] & 0x80 >> (int)(i & 7)) != 0) return true;
        }

        return false;
    }
}