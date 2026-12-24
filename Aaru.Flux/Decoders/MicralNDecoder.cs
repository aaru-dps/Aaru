// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : MicralNDecoder.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Flux decoding.
//
// --[ Description ] ----------------------------------------------------------
//
//     Decodes the hard-sectored tracks of R2E Micral N disks.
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
///     Decodes the tracks of the R2E Micral N's hard-sectored disks: 32 sectors of 128 bytes, FM at 250 kbit/s. After
///     its hole, a sector has zero bytes, the sync byte FF, two bytes taken to be the sector and the track numbers, the
///     data and a checksum: each data byte added to it with the signed overflow of the addition as a carry. Layout from
///     the facts of HxC Floppy Emulator's Micral N track format, which notes that the meaning of the two bytes after
///     the sync is a guess (the boot ROM does not use them); no Micral N disk was found to check it against.
/// </summary>
public sealed class MicralNDecoder : HardSectorDecoder
{
    /// <summary>The sync byte</summary>
    const byte SYNC = 0xFF;
    /// <summary>Bytes of data of a sector</summary>
    const int DATA_BYTES = 128;
    /// <summary>Sectors of a track</summary>
    const int SECTORS = 32;

    /// <inheritdoc />
    public override FloppyEncoding[] Encodings => [FloppyEncoding.Fm];

    /// <inheritdoc />
    public override CellCode Code => CellCode.Fm;

    /// <inheritdoc />
    public override CheckStrength Strength => CheckStrength.Bits8;

    /// <inheritdoc />
    protected override FloppyEncoding Encoding => FloppyEncoding.Fm;

    /// <inheritdoc />
    protected override int PreambleBits => 64;

    /// <summary>The checksum of the data: each byte added with the signed overflow of the addition as a carry</summary>
    /// <param name="data">The data</param>
    /// <returns>The checksum</returns>
    public static byte Checksum(ReadOnlySpan<byte> data)
    {
        int sum = 0;

        foreach(byte b in data)
        {
            int overflow = ~(b ^ sum) & ((b + sum) ^ b) & 0x80;

            sum = (sum + b + (overflow != 0 ? 1 : 0)) & 0xFF;
        }

        return (byte)sum;
    }

    static bool Check(byte[] bytes) =>
        bytes.Length == 2 + DATA_BYTES + 1 && Checksum(bytes.AsSpan(2, DATA_BYTES)) == bytes[^1];

    /// <inheritdoc />
    protected override Sector? Read(Cells cells, long start, int ordinal, long limit)
    {
        if(cells.ReadBytes(start, 1)[0] != SYNC) return null;

        long   data  = start + BYTE_CELLS;
        byte[] bytes = cells.ReadBytes(data, 2 + DATA_BYTES + 1);

        if(bytes[0] >= SECTORS) return null;

        return new Sector($"{bytes[1]}/{NO_HEAD}/{bytes[0]}/0", SYNC, start, -1, data, bytes, Check(bytes));
    }

    /// <inheritdoc />
    public override bool Verify(RecoverableField field, byte[] bytes) => Check(bytes);

    /// <inheritdoc />
    public override (int Offset, int Length) DataRange(RecoverableField field) =>
        (2, Math.Max(0, field.Bytes.Length - 3));
}