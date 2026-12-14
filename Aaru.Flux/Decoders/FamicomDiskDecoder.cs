// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FamicomDiskDecoder.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Flux decoding.
//
// --[ Description ] ----------------------------------------------------------
//
//     Decodes the sides of Famicom Disk System disks.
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
///     Decodes a side of a Famicom Disk System disk: one spiral track of MFM at about 96.4 kbit/s, each byte least
///     significant bit first, read from one start to one end. A side is a run of blocks, each after a gap of zero bits
///     ended by a single one bit (the gap end mark, 0x80 as the controller sees it): block 1 the disk information (56
///     bytes), block 2 the file amount (2 bytes), then a file header (block 3, 16 bytes) and its file data (block 4,
///     one byte and the size the header gives) for every file. Each block, its type byte first, ends in a CRC-16 of
///     polynomial 0x8408 least significant bit first, seeded from the gap end mark, stored least significant byte
///     first. The blocks are the sectors, numbered in the order they are found. Layout from the facts of the FDS
///     technical reference and of the FDSemu client and NintendulatorNRS readers of FDSStick dumps.
/// </summary>
public sealed class FamicomDiskDecoder : SectorScanDecoder
{
    /// <summary>Zero bits a gap has at least before its end mark: real gaps have hundreds, IBM ones under 100</summary>
    const int MIN_GAP_BITS = 256;
    /// <summary>Cells per byte</summary>
    const int BYTE_CELLS = 16;
    /// <summary>Cells before the data counted as the block's sync: the last 32 zero bits of its gap</summary>
    const int SYNC_CELLS = 64;
    /// <summary>Block type of the disk information</summary>
    public const byte DISK_INFO_BLOCK = 1;
    /// <summary>Block type of the file amount</summary>
    public const byte FILE_AMOUNT_BLOCK = 2;
    /// <summary>Block type of a file header</summary>
    public const byte FILE_HEADER_BLOCK = 3;
    /// <summary>Block type of a file's data</summary>
    public const byte FILE_DATA_BLOCK = 4;
    /// <summary>Bytes of the disk information block, its type included</summary>
    public const int DISK_INFO_SIZE = 56;
    /// <summary>Bytes of the file amount block, its type included</summary>
    public const int FILE_AMOUNT_SIZE = 2;
    /// <summary>Bytes of a file header block, its type included</summary>
    public const int FILE_HEADER_SIZE = 16;
    /// <summary>Offset of the file size in a file header block</summary>
    const int FILE_SIZE_OFFSET = 13;

    /// <inheritdoc />
    public override FloppyEncoding[] Encodings => [FloppyEncoding.Mfm];

    /// <inheritdoc />
    public override CellCode Code => CellCode.Mfm;

    /// <inheritdoc />
    public override CheckStrength Strength => CheckStrength.Crc16;

    /// <inheritdoc />
    protected override FloppyEncoding Encoding => FloppyEncoding.Mfm;

    /// <inheritdoc />
    protected override bool HasSizeCode => false;

    /// <summary>The CRC of a block as the Famicom Disk System computes it, from the gap end mark on</summary>
    /// <param name="block">The block, its type byte first</param>
    /// <returns>The CRC, as stored: low byte first</returns>
    public static ushort Crc(ReadOnlySpan<byte> block)
    {
        // The register starts with the end mark's one bit in it; bytes go in least significant bit first
        uint crc = 0x8000;

        foreach(byte b in block)
        {
            crc |= (uint)b << 16;

            for(int i = 0; i < 8; i++)
            {
                if((crc & 1) != 0) crc ^= 0x10810;

                crc >>= 1;
            }
        }

        // Two zero bytes push the last data bits through
        for(int i = 0; i < 16; i++)
        {
            if((crc & 1) != 0) crc ^= 0x10810;

            crc >>= 1;
        }

        return (ushort)crc;
    }

    /// <summary>Whether a block and the two bytes of its CRC after it check</summary>
    /// <param name="bytes">The block, its type byte first, and its CRC</param>
    /// <returns><c>true</c> if they check</returns>
    public static bool Check(ReadOnlySpan<byte> bytes) =>
        bytes.Length > 2 && Crc(bytes[..^2]) == (bytes[^2] | bytes[^1] << 8);

    /// <summary>Size of a block of a type, its type byte included</summary>
    /// <param name="type">Block type</param>
    /// <param name="fileSize">Size given by the file header before it, for file data; -1 if not known</param>
    /// <returns>The size, -1 if the type is not one of a side's blocks or its size is not known</returns>
    public static int BlockSize(byte type, int fileSize) => type switch
                                                            {
                                                                DISK_INFO_BLOCK   => DISK_INFO_SIZE,
                                                                FILE_AMOUNT_BLOCK => FILE_AMOUNT_SIZE,
                                                                FILE_HEADER_BLOCK => FILE_HEADER_SIZE,
                                                                FILE_DATA_BLOCK when fileSize >= 0 => 1 + fileSize,
                                                                _ => -1
                                                            };

    /// <summary>File size a valid file header block gives</summary>
    /// <param name="header">The block, its type byte first</param>
    /// <returns>The size of the file data after it</returns>
    public static int FileSize(ReadOnlySpan<byte> header) =>
        header[FILE_SIZE_OFFSET] | header[FILE_SIZE_OFFSET + 1] << 8;

    /// <summary>Reverses the bits of a byte</summary>
    static byte Reverse(byte b)
    {
        b = (byte)(b >> 4 | b << 4);
        b = (byte)((b & 0xCC) >> 2 | (b & 0x33) << 2);

        return (byte)((b & 0xAA) >> 1 | (b & 0x55) << 1);
    }

    /// <summary>Bytes, least significant bit first, from their MFM cells</summary>
    static byte[] ReadBytes(Cells cells, long cell, int count)
    {
        byte[] bytes = cells.ReadBytes(cell, count);

        for(int i = 0; i < bytes.Length; i++) bytes[i] = Reverse(bytes[i]);

        return bytes;
    }

    /// <inheritdoc />
    protected override IEnumerable<Found> Scan(Cells cells)
    {
        int  block       = 0;
        int  fileSize    = -1;
        long alternating = 0;

        for(long c = 1; c + 1 < cells.Length; c++)
        {
            bool cell     = cells[c];
            bool previous = cells[c - 1];

            if(cell != previous)
            {
                alternating++;

                continue;
            }

            // A gap of zero bits is 10 pairs; its end mark's one bit, after a zero, is 01: two zero cells in a row
            long run = alternating;
            alternating = 0;

            if(cell || !cells[c + 1] || run < MIN_GAP_BITS * 2) continue;

            long data = c + 2;
            byte type = ReadBytes(cells, data, 1)[0];
            int  size = BlockSize(type, type == FILE_DATA_BLOCK ? fileSize : -1);

            if(size < 0) continue;

            // Past the end of the side there is nothing to read
            if(data + (long)(size + 2) * BYTE_CELLS > cells.Length) yield break;

            byte[] bytes = ReadBytes(cells, data, size + 2);
            bool   valid = Check(bytes);

            fileSize = type == FILE_HEADER_BLOCK && valid ? FileSize(bytes) : -1;

            yield return new Found(HardSectorDecoder.NO_CYLINDER, HardSectorDecoder.NO_HEAD, block++, SizeCodeOf(size),
                                   type, -1, data - SYNC_CELLS, data, BYTE_CELLS, bytes, valid);

            c = data + (long)(size + 2) * BYTE_CELLS;
        }
    }

    /// <inheritdoc />
    public override byte[] ReadField(byte[] bits, uint length, RecoverableField field, long available = 0) =>
        ReadBytes(new Cells(bits, length, available), field.DataCell, field.Bytes.Length);

    /// <inheritdoc />
    public override bool Verify(RecoverableField field, byte[] bytes) => Check(bytes);

    /// <inheritdoc />
    public override (int Offset, int Length) DataRange(RecoverableField field) =>
        (0, Math.Max(0, field.Bytes.Length - 2));
}