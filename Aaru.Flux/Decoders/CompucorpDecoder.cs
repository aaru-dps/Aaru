// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : CompucorpDecoder.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Flux decoding.
//
// --[ Description ] ----------------------------------------------------------
//
//     Decodes the hard-sectored tracks of Compucorp word processor disks.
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
using Aaru.CommonTypes.Enums;
using Aaru.Flux.Recovery;

namespace Aaru.Flux.Decoders;

/// <summary>
///     Decodes the tracks of the Compucorp 655, 665 and 675 word processors' disks: 5.25", 16 hard sectors, MFM at 250
///     kbit/s and 300 rpm, written by a Z80 SIO in synchronous mode, so every byte is recorded least significant bit
///     first. A sector has a header block (zeros, the sync byte A5, the track, the sector, three bytes of a disk
///     identifier made when the disk is formatted, and a CRC) and, a short gap later, a data block (zeros, A5, 256 bytes
///     and a CRC). The CRC is the SIO's CRC-16 (polynomial 8005, least significant bit first, seeded with 0) over the
///     bytes after the sync, stored low byte first.
/// </summary>
/// <remarks>
///     Layout found on the corpus's KryoFlux dumps of Compucorp disks (<c>md1dd_hard_sector_compucorp_*</c>, the
///     Internet Archive's <c>backup_202205</c>), where every CRC checks; the sync byte, the header's fields and the
///     sector size agree with the disk driver and formatter of the Compucorp 655/665 operating system (Zebra source,
///     Internet Archive <c>disk-10.1-files-zebra-source</c>). The disk identifier of the header is not kept.
/// </remarks>
public sealed class CompucorpDecoder : HardSectorDecoder
{
    /// <summary>The sync byte of both blocks; the same in either bit order</summary>
    const byte SYNC = 0xA5;
    /// <summary>Bytes of the header after the sync: track, sector, disk identifier and CRC</summary>
    const int HEADER_BYTES = 5 + 2;
    /// <summary>Bytes of data of a sector</summary>
    const int DATA_BYTES = 256;
    /// <summary>Most bytes between the end of the header and the data block's sync</summary>
    const int MAX_GAP_BYTES = 64;

    /// <inheritdoc />
    public override FloppyEncoding[] Encodings => [FloppyEncoding.Mfm];

    /// <inheritdoc />
    public override CellCode Code => CellCode.Mfm;

    /// <inheritdoc />
    public override CheckStrength Strength => CheckStrength.Crc16;

    /// <inheritdoc />
    protected override FloppyEncoding Encoding => FloppyEncoding.Mfm;

    /// <inheritdoc />
    protected override int PreambleBits => 32;

    /// <summary>Bytes recorded least significant bit first</summary>
    static byte[] ReadReversed(Cells cells, long cell, int count)
    {
        byte[] bytes = cells.ReadBytes(cell, count);

        for(int i = 0; i < bytes.Length; i++) bytes[i] = HpM2fmDecoder.Reverse(bytes[i]);

        return bytes;
    }

    /// <summary>The SIO's CRC-16: polynomial 8005 least significant bit first, seeded with 0; 0 over a block</summary>
    /// <param name="bytes">Bytes, the stored CRC included</param>
    /// <returns>The CRC</returns>
    public static ushort Crc(ReadOnlySpan<byte> bytes)
    {
        int crc = 0;

        foreach(byte b in bytes)
        {
            crc ^= b;

            for(int i = 0; i < 8; i++) crc = (crc & 1) != 0 ? crc >> 1 ^ 0xA001 : crc >> 1;
        }

        return (ushort)crc;
    }

    /// <inheritdoc />
    protected override Sector? Read(Cells cells, long start, int ordinal, long limit)
    {
        if(cells.ReadBytes(start, 1)[0] != SYNC) return null;

        byte[] header = ReadReversed(cells, start + BYTE_CELLS, HEADER_BYTES);

        if(Crc(header) != 0) return null;

        long headerEnd = start + (1 + HEADER_BYTES) * BYTE_CELLS;
        long gapEnd    = Math.Min(limit, headerEnd + MAX_GAP_BYTES * BYTE_CELLS);
        long sync      = FindSync(cells, headerEnd, gapEnd, PreambleBits);

        // The write splice after the header may leave a few transitions between runs of zeros
        while(sync >= 0 && cells.ReadBytes(sync, 1)[0] != SYNC) sync = FindSync(cells, sync + 2, gapEnd, PreambleBits);

        if(sync < 0) return null;

        long   data  = sync + BYTE_CELLS;
        byte[] bytes = ReadReversed(cells, data, DATA_BYTES + 2);

        return new Sector($"{header[0]}/{NO_HEAD}/{header[1]}/1", SYNC, sync, start, data, bytes, Crc(bytes) == 0);
    }

    /// <inheritdoc />
    public override byte[] ReadField(byte[] bits, uint length, RecoverableField field, long available = 0) =>
        ReadReversed(new Cells(bits, length, available), field.DataCell, field.Bytes.Length);

    /// <inheritdoc />
    public override bool Verify(RecoverableField field, byte[] bytes) =>
        bytes.Length == DATA_BYTES + 2 && Crc(bytes) == 0;

    /// <inheritdoc />
    public override (int Offset, int Length) DataRange(RecoverableField field) =>
        (0, Math.Max(0, field.Bytes.Length - 2));
}