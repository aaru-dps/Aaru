// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : AppleGcr62Decoder.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Flux decoding.
//
// --[ Description ] ----------------------------------------------------------
//
//     Decodes Apple II 6-and-2 tracks: DOS 3.3, ProDOS and Pascal disks, 16 sectors of 256 bytes.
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
using Aaru.Flux.Recovery;

namespace Aaru.Flux.Decoders;

/// <summary>
///     Decodes Apple II 6-and-2 tracks. An address field is D5 AA 96, the volume, track, sector and their XOR, each as
///     two disk bytes (odd bits, then even bits: 4-and-4), and DE AA EB. A data field is D5 AA AD, 342 disk bytes, a
///     check byte and DE AA EB: each disk byte is the XOR of two consecutive 6-bit values, the first 86 values hold the
///     low two bits of the 256 bytes, three to a value and in reverse order, the other 256 their top six bits, and the
///     check byte is the last value. DOS 3.3 and ProDOS order of the sectors is the mapping's business: the sector
///     number is the physical one.
/// </summary>
public sealed class AppleGcr62Decoder : AppleGcrDecoder
{
    /// <summary>Values of the data field: 86 of the low bits and 256 of the top bits</summary>
    const int VALUES = 342;
    /// <summary>Values that hold the low two bits</summary>
    const int AUXILIARY = 86;
    /// <summary>Bytes of a sector</summary>
    const int SECTOR_BYTES = 256;

    /// <inheritdoc />
    public override FloppyEncoding[] Encodings => [FloppyEncoding.AppleGcr62];

    /// <inheritdoc />
    public override CheckStrength Strength => CheckStrength.Bits8;

    /// <inheritdoc />
    protected override byte AddressMark => 0x96;

    /// <inheritdoc />
    protected override int DataBytes => SECTOR_BYTES;

    /// <inheritdoc />
    protected override int DataOffset => 0;

    /// <inheritdoc />
    protected override byte SizeCode => 1;

    /// <inheritdoc />
    protected override int FieldByteCells => 11;

    /// <inheritdoc />
    protected override bool LearnMarks => true;

    /// <inheritdoc />
    protected override byte Extra(AppleAddress address) => address.Volume;

    /// <inheritdoc />
    public override IReadOnlyDictionary<SectorTagType, byte[]> Tags(RecoverableField field) =>
        field.Bytes is { Length: > SECTOR_BYTES + 1 }
            ? new Dictionary<SectorTagType, byte[]>
            {
                [SectorTagType.AppleIIVolume] = [field.Bytes[^1]],
                [SectorTagType.FloppyDataMark] = [0xD5, 0xAA, field.Mark]
            }
            : new Dictionary<SectorTagType, byte[]>();

    /// <inheritdoc />
    protected override bool ReadAddress(Cells cells, long cell, out AppleAddress address, out bool ok, out long end) =>
        ReadAddress4And4(cells, cell, out address, out ok, out end);

    /// <summary>Reads the 4-and-4 address field of the Apple II formats</summary>
    internal static bool ReadAddress4And4(Cells cells, long cell, out AppleAddress address, out bool ok, out long end)
    {
        int[] values = new int[4];

        for(int i = 0; i < 4; i++)
        {
            int odd  = Nibble(cells, ref cell);
            int even = Nibble(cells, ref cell);

            values[i] = FourAndFour(odd, even);

            if(values[i] >= 0) continue;

            address = default(AppleAddress);
            ok      = false;
            end     = cell;

            return false;
        }

        end     = cell;
        address = new AppleAddress((byte)values[0], (ushort)values[1], 0, (ushort)values[2], 0);
        ok      = (values[0] ^ values[1] ^ values[2]) == values[3];

        return true;
    }

    /// <inheritdoc />
    protected override byte[] ReadData(Cells cells, long cell, byte extra, out bool ok, out long end)
    {
        byte[] values = new byte[VALUES];
        bool   valid  = true;
        byte   carry  = 0;

        for(int i = 0; i < VALUES; i++)
        {
            int value = _sixBitValues[Math.Max(0, Nibble(cells, ref cell))];

            if(value < 0)
            {
                valid = false;
                value = 0;
            }

            carry     ^= (byte)value;
            values[i] =  carry;
        }

        int stored = _sixBitValues[Math.Max(0, Nibble(cells, ref cell))];

        end = cell;

        byte[] bytes = new byte[SECTOR_BYTES + 2];

        for(int i = 0; i < SECTOR_BYTES; i++)
        {
            int low = values[i % AUXILIARY] >> 2 * (i / AUXILIARY) & 3;

            bytes[i] = (byte)(values[AUXILIARY + i] << 2 | (low & 1) << 1 | low >> 1);
        }

        bytes[SECTOR_BYTES]     = (byte)Math.Max(stored, 0);
        bytes[SECTOR_BYTES + 1] = extra;
        ok                      = valid && stored >= 0 && Matches(bytes);

        return bytes;
    }

    /// <summary>Whether the stored check is the last value</summary>
    static bool Matches(byte[] bytes) => bytes[SECTOR_BYTES] == bytes[SECTOR_BYTES - 1] >> 2;

    /// <inheritdoc />
    public override bool Verify(RecoverableField field, byte[] bytes) =>
        bytes.Length == SECTOR_BYTES + 2 && Matches(bytes);
}