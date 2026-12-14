// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : AppleGcr53Decoder.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Flux decoding.
//
// --[ Description ] ----------------------------------------------------------
//
//     Decodes Apple II 5-and-3 tracks: DOS 3.2 disks, 13 sectors of 256 bytes.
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
///     Decodes Apple II 5-and-3 tracks, as DOS 3.2 and earlier write them. The address field is the 6-and-2 one but for
///     its third prologue byte, B5. The data field is D5 AA AD, 410 disk bytes of 5 bits, a check byte and DE AA EB;
///     each disk byte is the XOR of two consecutive values and the check byte is the last one. The first value and the
///     next 153 hold the low three bits of the 256 bytes (the first of byte 255, then three values for every five
///     bytes, the five bits of each carrying 3+2 bits of them), the last 256 their top five bits, in five groups of 51.
/// </summary>
public sealed class AppleGcr53Decoder : AppleGcrDecoder
{
    /// <summary>Values of the data field</summary>
    const int VALUES = 410;
    /// <summary>Bytes of a sector</summary>
    const int SECTOR_BYTES = 256;
    /// <summary>Groups of five bytes</summary>
    const int GROUPS = 51;

    /// <summary>The disk bytes of the 32 values of 5 bits</summary>
    static readonly byte[] _bytes =
    [
        0xAB, 0xAD, 0xAE, 0xAF, 0xB5, 0xB6, 0xB7, 0xBA, 0xBB, 0xBD, 0xBE, 0xBF, 0xD6, 0xD7, 0xDA, 0xDB, 0xDD, 0xDE,
        0xDF, 0xEA, 0xEB, 0xED, 0xEE, 0xEF, 0xF5, 0xF6, 0xF7, 0xFA, 0xFB, 0xFD, 0xFE, 0xFF
    ];

    static readonly sbyte[] _values = Inverse(_bytes);

    /// <inheritdoc />
    public override FloppyEncoding[] Encodings => [FloppyEncoding.AppleGcr53];

    /// <inheritdoc />
    public override CheckStrength Strength => CheckStrength.Bits8;

    /// <inheritdoc />
    protected override byte AddressMark => 0xB5;

    /// <inheritdoc />
    protected override int DataBytes => SECTOR_BYTES;

    /// <inheritdoc />
    protected override int DataOffset => 0;

    /// <inheritdoc />
    protected override byte SizeCode => 1;

    /// <inheritdoc />
    protected override int FieldByteCells => 13;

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
        AppleGcr62Decoder.ReadAddress4And4(cells, cell, out address, out ok, out end);

    /// <inheritdoc />
    protected override byte[] ReadData(Cells cells, long cell, byte extra, out bool ok, out long end)
    {
        byte[] v     = new byte[VALUES];
        bool   valid = true;
        byte   carry = 0;

        for(int i = 0; i < VALUES; i++)
        {
            int value = _values[Math.Max(0, Nibble(cells, ref cell))];

            if(value < 0)
            {
                valid = false;
                value = 0;
            }

            carry ^= (byte)value;
            v[i]  =  carry;
        }

        int stored = _values[Math.Max(0, Nibble(cells, ref cell))];

        end = cell;

        byte[] bytes = new byte[SECTOR_BYTES + 2];

        for(int i = 0; i < GROUPS; i++)
        {
            int b1 = v[3 * GROUPS - i];
            int b2 = v[2 * GROUPS - i];
            int b3 = v[GROUPS     - i];
            int b4 = (b1 & 2) << 1 | b2 & 2 | (b3 & 2) >> 1;
            int b5 = (b1 & 1) << 2 | (b2 & 1) << 1 | b3 & 1;

            bytes[250 - 5 * i] = (byte)(v[154 + i] << 3 | b1 >> 2 & 7);
            bytes[251 - 5 * i] = (byte)(v[205 + i] << 3 | b2 >> 2 & 7);
            bytes[252 - 5 * i] = (byte)(v[256 + i] << 3 | b3 >> 2 & 7);
            bytes[253 - 5 * i] = (byte)(v[307 + i] << 3 | b4);
            bytes[254 - 5 * i] = (byte)(v[358 + i] << 3 | b5);
        }

        bytes[255] = (byte)(v[409] << 3 | v[0] & 7);

        bytes[SECTOR_BYTES]     = (byte)Math.Max(stored, 0);
        bytes[SECTOR_BYTES + 1] = extra;
        ok                      = valid && stored >= 0 && Matches(bytes);

        return bytes;
    }

    /// <summary>Whether the stored check is the last value: the top five bits of the last byte</summary>
    static bool Matches(byte[] bytes) => bytes[SECTOR_BYTES] == bytes[SECTOR_BYTES - 1] >> 3;

    /// <inheritdoc />
    public override bool Verify(RecoverableField field, byte[] bytes) =>
        bytes.Length == SECTOR_BYTES + 2 && Matches(bytes);
}