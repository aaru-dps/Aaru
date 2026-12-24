// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : VictorGcrDecoder.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Flux decoding.
//
// --[ Description ] ----------------------------------------------------------
//
//     Decodes Victor 9000 and Sirius 1 GCR tracks.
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
///     Decodes Victor 9000 and Sirius 1 GCR tracks: 80 tracks of 12 to 19 sectors of 512 bytes in nine speed zones, the
///     drive changing its speed (and the cell time) with the zone. Every sector is a header block and a data block of
///     the same 4-to-5 GCR cells the Commodore drives use, each after a sync of ones: the header block is <c>07, track,
///     sector, track + sector</c>, the data block <c>08</c>, 512 bytes and the 16-bit sum of those bytes, low byte
///     first. The cell time of a track comes from its flux. Layout as in the Victor 9000 Technical Reference (Victor
///     Business Products, 1982), checked on dumps of real disks. The head is bit 7 of the track byte, and the second
///     side has fewer sectors per track (18 to 11, from zone 1): that is how MAME's victor9k_dsk.cpp documents the
///     format; no double-sided dump was found to check it on.
/// </summary>
public sealed class VictorGcrDecoder : IRecoverableDecoder
{
    /// <summary>Ones that make a sync; Victor drives write many more, no code makes more than eight</summary>
    const int SYNC_MINIMUM = 10;
    /// <summary>Id of a header block</summary>
    const byte HEADER_ID = 0x07;
    /// <summary>Id of a data block</summary>
    const byte DATA_ID = 0x08;
    /// <summary>Bytes of a header block</summary>
    const int HEADER_BYTES = 4;
    /// <summary>Bytes of data of a sector</summary>
    const int DATA_BYTES = 512;
    /// <summary>Bytes of a data block that the check covers: id, data, sum</summary>
    const int BLOCK_BYTES = 1 + DATA_BYTES + 2;
    /// <summary>Most cells from the end of a header block to the sync of its data block</summary>
    const int MAX_GAP = 2000;

    /// <inheritdoc />
    public FloppyEncoding[] Encodings => [FloppyEncoding.VictorGcr];

    /// <inheritdoc />
    public CheckStrength Strength => CheckStrength.Crc16;

    /// <inheritdoc />
    public CellCode Code => CellCode.Gcr;

    /// <inheritdoc />
    public (int Offset, int Length) DataRange(RecoverableField field) => (1, DATA_BYTES);

    /// <inheritdoc />
    public RecoverableField[] Fields(byte[] bits, uint length, long available = 0)
    {
        if(length == 0) return [];

        Cells                   cells       = new(bits, length, available);
        List<RecoverableField>  fields      = [];
        Dictionary<string, int> occurrences = [];

        foreach(Block block in Blocks(cells))
        {
            if(!block.HeaderOk) continue;

            string key = $"{block.Header[1] & 0x7F}/{block.Header[1] >> 7}/{block.Header[2]}/2";
            occurrences.TryGetValue(key, out int n);
            occurrences[key] = n + 1;

            fields.Add(new RecoverableField($"{key}#{n}", block.HeaderSync, block.DataCell, GcrCells.BYTE_CELLS,
                                            DATA_ID, block.Data, block.DataOk)
            {
                IdCell = block.HeaderSync
            });
        }

        return fields.ToArray();
    }

    /// <inheritdoc />
    public byte[] ReadField(byte[] bits, uint length, RecoverableField field, long available = 0) =>
        GcrCells.Bytes(new Cells(bits, length, available), field.DataCell, BLOCK_BYTES, out _);

    /// <inheritdoc />
    public bool Verify(RecoverableField field, byte[] bytes) => DataOk(bytes);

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

        foreach(Block block in Blocks(cells))
        {
            if(!block.HeaderOk || block.HeaderSync >= info.BitLength) continue;

            FloppySectorFlags flags = FloppySectorFlags.None;

            if(!block.DataOk) flags |= FloppySectorFlags.DataCrcError;

            long end = block.DataCell + BLOCK_BYTES * GcrCells.BYTE_CELLS;

            if(end > info.BitLength) flags |= FloppySectorFlags.DataWrapsIndex;

            if(weakMask is not null && GcrCells.Weak(weakMask, info.BitLength, block.HeaderSync, end))
                flags |= FloppySectorFlags.Weak;

            found.Add(new FloppySectorInfo
            {
                BitOffset     = (uint)block.HeaderSync,
                DataBitOffset = (uint)block.DataCell,
                Offset        = (uint)buffer.Count,
                Length        = DATA_BYTES,
                IdCylinder    = (ushort)(block.Header[1] & 0x7F),
                IdHead        = (byte)(block.Header[1] >> 7),
                IdSector      = block.Header[2],
                IdSizeCode    = 2,
                Flags         = flags,
                Status        = block.DataOk ? SectorStatus.Dumped : SectorStatus.Errored
            });

            buffer.AddRange(block.Data.AsSpan(1, DATA_BYTES).ToArray());
        }

        if(found.Count == 0) return ErrorNumber.NoData;

        double cellTime = info.NominalCellTime > 0 ? info.NominalCellTime / 1000.0 : 0;

        track = new FloppyTrackInfo
        {
            Head         = info.Head,
            Track        = info.Track,
            SubTrack     = info.SubTrack,
            Encoding     = FloppyEncoding.VictorGcr,
            SectorCount  = (ushort)found.Count,
            DataRateKbps = cellTime > 0 ? (ushort)Math.Round(1e6 / cellTime) : (ushort)0,
            Rpm          = cellTime > 0 ? (ushort)Math.Round(60e9 / (info.BitLength * cellTime)) : (ushort)0
        };

        sectors = found.ToArray();
        data    = buffer.ToArray();

        return ErrorNumber.NoError;
    }

    /// <summary>A header block and the data block after it</summary>
    readonly record struct Block(long HeaderSync, long DataCell, byte[] Header, byte[] Data, bool HeaderOk,
                                 bool DataOk);

    /// <summary>Every header block of the track that has a data block after it, with both read</summary>
    static IEnumerable<Block> Blocks(Cells cells)
    {
        long c = 0;

        while(c < cells.Length &&
              GcrCells.NextSync(cells, c, cells.Length, SYNC_MINIMUM, out long sync, out long start))
        {
            byte[] header = GcrCells.Bytes(cells, start, HEADER_BYTES, out _);

            if(header[0] != HEADER_ID)
            {
                c = start;

                continue;
            }

            long headerEnd = start + HEADER_BYTES * GcrCells.BYTE_CELLS;
            bool headerOk  = (byte)(header[1] + header[2]) == header[3];

            if(!GcrCells.NextSync(cells, headerEnd, headerEnd + MAX_GAP, SYNC_MINIMUM, out _, out long dataStart))
            {
                c = start;

                continue;
            }

            byte[] block = GcrCells.Bytes(cells, dataStart, BLOCK_BYTES, out _);

            if(block[0] != DATA_ID)
            {
                c = start;

                continue;
            }

            yield return new Block(sync, dataStart, header, block, headerOk, DataOk(block));

            c = dataStart + BLOCK_BYTES * GcrCells.BYTE_CELLS;
        }
    }

    /// <summary>Whether a data block, its id and sum included, passes the check: the 16-bit sum of its data</summary>
    static bool DataOk(byte[] block)
    {
        if(block.Length < BLOCK_BYTES || block[0] != DATA_ID) return false;

        ushort sum = 0;

        for(int i = 1; i <= DATA_BYTES; i++) sum += block[i];

        return sum == (block[DATA_BYTES + 1] | block[DATA_BYTES + 2] << 8);
    }
}