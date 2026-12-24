// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : SonyGcrDecoder.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Flux decoding.
//
// --[ Description ] ----------------------------------------------------------
//
//     Decodes Apple Sony GCR tracks: the 400K and 800K diskettes of the Macintosh and the Lisa.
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
///     Decodes Apple's 3.5" diskettes (Sony drives, 400K and 800K Macintosh, the Lisa's too). An address field is D5 AA
///     96, five disk bytes of 6 bits (the track's low six bits, the sector, the side with the track's high bit, the
///     format, and the XOR of the four) and DE AA. A data field is D5 AA AD, the sector number, 699 disk bytes that
///     hold the 12 tag bytes and the 512 of data, four for the check, and DE AA. Three bytes make four disk bytes: the
///     first carries the top two bits of the three, the others their six low bits. The bytes are not stored as they
///     are: each is XORed with one of three running registers that sums the bytes before it, so a wrong disk byte
///     spoils all the bytes after it, and the registers at the end are the check. The disk turns at five speeds, by
///     zones of 16 tracks with 12 to 8 sectors, so the cell time of a track depends on its zone: the engine finds it
///     per track.
/// </summary>
/// <remarks>
///     The layout and the sums are those of the Macintosh disk format as documented in Inside Macintosh and as the
///     existing Aaru <c>AppleSony</c> structures describe it.
/// </remarks>
public sealed class SonyGcrDecoder : AppleGcrDecoder
{
    /// <summary>Bytes a data field holds: 12 of tag and 512 of data</summary>
    const int PAYLOAD = 524;
    /// <summary>Disk bytes that carry them: three bytes in four, the last group two bytes in three</summary>
    const int DISK_BYTES = 699;
    /// <summary>Bytes of the tag</summary>
    const int TAG_BYTES = 12;
    /// <summary>Bytes of data</summary>
    const int SECTOR_BYTES = 512;

    /// <inheritdoc />
    public override FloppyEncoding[] Encodings => [FloppyEncoding.SonyGcr];

    /// <inheritdoc />
    public override CheckStrength Strength => CheckStrength.Crc16;

    /// <inheritdoc />
    protected override byte AddressMark => 0x96;

    /// <inheritdoc />
    protected override int DataBytes => SECTOR_BYTES;

    /// <inheritdoc />
    protected override int DataOffset => TAG_BYTES;

    /// <inheritdoc />
    protected override byte SizeCode => 2;

    /// <inheritdoc />
    protected override int FieldByteCells => 11;

    /// <inheritdoc />
    public override IReadOnlyDictionary<SectorTagType, byte[]> Tags(RecoverableField field) =>
        field.Bytes is { Length: >= PAYLOAD }
            ? new Dictionary<SectorTagType, byte[]>
            {
                [SectorTagType.AppleSonyTag] = field.Bytes.AsSpan(0, TAG_BYTES).ToArray()
            }
            : new Dictionary<SectorTagType, byte[]>();

    /// <inheritdoc />
    protected override bool ReadAddress(Cells cells, long cell, out AppleAddress address, out bool ok, out long end)
    {
        int[] values = new int[5];

        for(int i = 0; i < 5; i++)
        {
            int nibble = Nibble(cells, ref cell);

            values[i] = nibble < 0 ? -1 : _sixBitValues[nibble];

            if(values[i] >= 0) continue;

            address = default(AppleAddress);
            ok      = false;
            end     = cell;

            return false;
        }

        end = cell;

        // Track low bits, sector, side (bit 5) and track high bit (bit 0), format, check
        address = new AppleAddress(0,
                                   (ushort)(values[0] | (values[2] & 1) << 6),
                                   (byte)(values[2] >> 5 & 1),
                                   (ushort)values[1],
                                   (byte)values[3]);

        ok = (values[0] ^ values[1] ^ values[2] ^ values[3]) == values[4];

        return true;
    }

    /// <inheritdoc />
    protected override byte[] ReadData(Cells cells, long cell, byte extra, out bool ok, out long end)
    {
        // The sector number the field starts with
        int  sector = Nibble(cells, ref cell);
        bool valid  = sector >= 0 && _sixBitValues[sector] >= 0;
        int[] v     = new int[DISK_BYTES + 4];

        for(int i = 0; i < v.Length; i++)
        {
            int nibble = Nibble(cells, ref cell);
            v[i] = nibble < 0 ? -1 : _sixBitValues[nibble];

            if(v[i] >= 0) continue;

            valid = false;
            v[i]  = 0;
        }

        end = cell;

        byte[] bytes = new byte[PAYLOAD + 3];
        int    ck1   = 0, ck2 = 0, ck3 = 0;

        for(int group = 0, n = 0; n < PAYLOAD; group++)
        {
            int top = v[group * 4];
            int e1  = v[group * 4 + 1] | top << 2 & 0xC0;
            int e2  = v[group * 4 + 2] | top << 4 & 0xC0;
            int e3  = group * 4 + 3 < DISK_BYTES ? v[group * 4 + 3] | top << 6 & 0xC0 : 0;

            int s1 = Rotate(ref ck1);

            int p1 = (e1 ^ s1) & 0xFF;
            bytes[n++] = (byte)p1;
            Add1(ref ck1, ref ck3, p1, s1);

            int p2 = (e2 ^ ck3) & 0xFF;
            bytes[n++] = (byte)p2;
            Add2(ref ck2, ref ck3, p2);

            if(n >= PAYLOAD) break;

            int p3 = (e3 ^ ck2) & 0xFF;
            bytes[n++] = (byte)p3;
            Add3(ref ck1, ref ck2, p3);
        }

        // The four disk bytes of the check hold the three registers, third, second and first
        int t = v[DISK_BYTES];

        bytes[PAYLOAD]     = (byte)(v[DISK_BYTES + 1] | t << 2 & 0xC0);
        bytes[PAYLOAD + 1] = (byte)(v[DISK_BYTES + 2] | t << 4 & 0xC0);
        bytes[PAYLOAD + 2] = (byte)(v[DISK_BYTES + 3] | t << 6 & 0xC0);

        ok = valid && Matches(bytes);

        return bytes;
    }

    // The registers are values of up to nine bits: bit 8 holds the carry out of the last addition or rotation

    /// <summary>Rotates the first register left; the bit that goes out is also the carry into the first sum</summary>
    static int Rotate(ref int ck1)
    {
        ck1 = (ck1 & 0xFF) << 1;

        if((ck1 & 0x100) != 0) ck1++;

        return ck1;
    }

    static void Add1(ref int ck1, ref int ck3, int p, int rotated)
    {
        ck3 += p;

        if((rotated & 0x100) == 0) return;

        ck3++;
        ck1 &= 0xFF;
    }

    static void Add2(ref int ck2, ref int ck3, int p)
    {
        ck2 += p;

        if(ck3 <= 0xFF) return;

        ck2++;
        ck3 &= 0xFF;
    }

    static void Add3(ref int ck1, ref int ck2, int p)
    {
        ck1 += p;

        if(ck2 <= 0xFF) return;

        ck1++;
        ck2 &= 0xFF;
    }

    /// <summary>The registers after the bytes of a sector, in the order the field stores them</summary>
    internal static (byte a, byte b, byte c) Checksum(ReadOnlySpan<byte> payload)
    {
        int ck1 = 0, ck2 = 0, ck3 = 0;

        for(int n = 0; n < payload.Length;)
        {
            int s1 = Rotate(ref ck1);

            Add1(ref ck1, ref ck3, payload[n++], s1);
            Add2(ref ck2, ref ck3, payload[n++]);

            if(n >= payload.Length) break;

            Add3(ref ck1, ref ck2, payload[n++]);
        }

        return ((byte)ck3, (byte)ck2, (byte)ck1);
    }

    /// <summary>Whether the registers after the data are the ones stored</summary>
    static bool Matches(byte[] bytes)
    {
        (byte a, byte b, byte c) = Checksum(bytes.AsSpan(0, PAYLOAD));

        return bytes[PAYLOAD] == a && bytes[PAYLOAD + 1] == b && bytes[PAYLOAD + 2] == c;
    }

    /// <inheritdoc />
    public override bool Verify(RecoverableField field, byte[] bytes) => bytes.Length == PAYLOAD + 3 && Matches(bytes);
}