// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : AppleGcrEncoder.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Unit tests of flux decoding.
//
// --[ Description ] ----------------------------------------------------------
//
//     Encodes Apple GCR tracks for the decoder tests: nibbles, sectors and cells, from sector data.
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
using System.Linq;
using Aaru.Flux;

namespace Aaru.Tests.Unit.Flux;

/// <summary>
///     Builds the cells of Apple GCR tracks from sector data, the way the disks are written: disk bytes of eight cells,
///     self-sync bytes of ten, the Apple II 6-and-2 and 5-and-3 data fields and the Sony one. Independent of the
///     decoders: written from the layouts of the formats, so a decoder that reads what it makes reads the format.
/// </summary>
internal static class AppleGcrEncoder
{
    /// <summary>The disk bytes of the 64 values of 6 bits</summary>
    static readonly byte[] _six =
    [
        0x96, 0x97, 0x9A, 0x9B, 0x9D, 0x9E, 0x9F, 0xA6, 0xA7, 0xAB, 0xAC, 0xAD, 0xAE, 0xAF, 0xB2, 0xB3, 0xB4, 0xB5,
        0xB6, 0xB7, 0xB9, 0xBA, 0xBB, 0xBC, 0xBD, 0xBE, 0xBF, 0xCB, 0xCD, 0xCE, 0xCF, 0xD3, 0xD6, 0xD7, 0xD9, 0xDA,
        0xDB, 0xDC, 0xDD, 0xDE, 0xDF, 0xE5, 0xE6, 0xE7, 0xE9, 0xEA, 0xEB, 0xEC, 0xED, 0xEE, 0xEF, 0xF2, 0xF3, 0xF4,
        0xF5, 0xF6, 0xF7, 0xF9, 0xFA, 0xFB, 0xFC, 0xFD, 0xFE, 0xFF
    ];

    /// <summary>The disk bytes of the 32 values of 5 bits</summary>
    static readonly byte[] _five =
    [
        0xAB, 0xAD, 0xAE, 0xAF, 0xB5, 0xB6, 0xB7, 0xBA, 0xBB, 0xBD, 0xBE, 0xBF, 0xD6, 0xD7, 0xDA, 0xDB, 0xDD, 0xDE,
        0xDF, 0xEA, 0xEB, 0xED, 0xEE, 0xEF, 0xF5, 0xF6, 0xF7, 0xFA, 0xFB, 0xFD, 0xFE, 0xFF
    ];

    /// <summary>The user data of a sector of a test track</summary>
    internal static byte[] Data(int track, int sector, int size = 256) =>
        Enumerable.Range(0, size).Select(i => (byte)(i * 31 + sector * 17 + track * 5 + i / 7)).ToArray();

    /// <summary>The tag of a Sony sector of a test track</summary>
    internal static byte[] Tag(int track, int sector) =>
        Enumerable.Range(0, 12).Select(i => (byte)(0xC0 + sector + i + track)).ToArray();

    /// <summary>A disk byte: its eight cells, then the zero cells that follow it</summary>
    internal static void Nibble(List<bool> cells, int value, int zeros = 0)
    {
        for(int i = 7; i >= 0; i--) cells.Add((value >> i & 1) != 0);

        for(int i = 0; i < zeros; i++) cells.Add(false);
    }

    /// <summary>Self-sync bytes: FF and two zero cells each</summary>
    internal static void Sync(List<bool> cells, int count)
    {
        for(int i = 0; i < count; i++) Nibble(cells, 0xFF, 2);
    }

    static void Bytes(List<bool> cells, IEnumerable<byte> bytes)
    {
        foreach(byte b in bytes) Nibble(cells, b);
    }

    /// <summary>A value as two disk bytes of an address field: odd bits, then even bits</summary>
    static void FourAndFour(List<bool> cells, int value)
    {
        Nibble(cells, value >> 1 | 0xAA);
        Nibble(cells, value | 0xAA);
    }

    /// <summary>Disk bytes of the data field of an Apple II 6-and-2 sector, the check byte included</summary>
    internal static byte[] Encode62(byte[] data)
    {
        byte[] values = new byte[342];

        for(int i = 0; i < 256; i++)
        {
            values[86 + i] = (byte)(data[i] >> 2);

            int low = (data[i] & 1) << 1 | data[i] >> 1 & 1;
            values[i % 86] |= (byte)(low << 2 * (i / 86));
        }

        return Chain(values, _six);
    }

    /// <summary>Disk bytes of a data field from its values: each the XOR of two, the last value as check</summary>
    static byte[] Chain(byte[] values, byte[] table)
    {
        byte[] bytes = new byte[values.Length + 1];
        int    last  = 0;

        for(int i = 0; i < values.Length; i++)
        {
            bytes[i] = table[values[i] ^ last];
            last     = values[i];
        }

        bytes[^1] = table[last];

        return bytes;
    }

    /// <summary>Disk bytes of the data field of an Apple II 5-and-3 sector, the check byte included</summary>
    internal static byte[] Encode53(byte[] data)
    {
        byte[] v = new byte[410];

        for(int i = 0; i < 51; i++)
        {
            int b4 = data[253 - 5 * i] & 7;
            int b5 = data[254 - 5 * i] & 7;

            v[154 + i] = (byte)(data[250 - 5 * i] >> 3);
            v[205 + i] = (byte)(data[251 - 5 * i] >> 3);
            v[256 + i] = (byte)(data[252 - 5 * i] >> 3);
            v[307 + i] = (byte)(data[253 - 5 * i] >> 3);
            v[358 + i] = (byte)(data[254 - 5 * i] >> 3);

            v[153 - i] = (byte)((data[250 - 5 * i] & 7) << 2 | (b4 >> 2 & 1) << 1 | b5 >> 2 & 1);
            v[102 - i] = (byte)((data[251 - 5 * i] & 7) << 2 | (b4 >> 1 & 1) << 1 | b5 >> 1 & 1);
            v[51  - i] = (byte)((data[252 - 5 * i] & 7) << 2 | (b4 & 1) << 1 | b5 & 1);
        }

        v[409] = (byte)(data[255] >> 3);
        v[0]   = (byte)(data[255] & 7);

        return Chain(v, _five);
    }

    /// <summary>
    ///     Disk bytes of the data field of a Sony sector: the sector number, the 699 of tag and data, and the four
    ///     of the check
    /// </summary>
    internal static byte[] EncodeSony(int sector, byte[] tag, byte[] data)
    {
        byte[] payload = [..tag, ..data];
        byte[] bytes   = new byte[1 + 699 + 4];
        int    ca = 0, cb = 0, cc = 0;

        bytes[0] = _six[sector];

        for(int i = 0; i < 175; i++)
        {
            int va = payload[3 * i];
            int vb = payload[3 * i + 1];
            int vc = i != 174 ? payload[3 * i + 2] : 0;

            cc = (cc << 1 | cc >> 7) & 0xFF;
            int suma = ca + va + (cc & 1);
            ca = suma & 0xFF;
            va ^= cc;
            int sumb = cb + vb + (suma >> 8);
            cb =  sumb & 0xFF;
            vb ^= ca;

            if(i != 174) cc = (cc + vc + (sumb >> 8)) & 0xFF;

            vc ^= cb;

            Group(bytes, 1 + i * 4, va, vb, vc, i != 174 ? 4 : 3);
        }

        Group(bytes, 700, ca, cb, cc, 4);

        return bytes;
    }

    /// <summary>Three bytes as up to four disk bytes: the top bits of the three, then their low six bits</summary>
    static void Group(byte[] bytes, int at, int va, int vb, int vc, int count)
    {
        int[] values = [(va >> 2 & 0x30) | (vb >> 4 & 0x0C) | (vc >> 6 & 3), va & 0x3F, vb & 0x3F, vc & 0x3F];

        for(int i = 0; i < count; i++) bytes[at + i] = _six[values[i]];
    }

    /// <summary>An Apple II track: 16 sectors of 6-and-2, or 13 of 5-and-3, rotated so one crosses the index</summary>
    /// <param name="track">Track</param>
    /// <param name="sixAndTwo">6-and-2 (16 sectors) or 5-and-3 (13)</param>
    /// <param name="addressMark">Third byte of the address prologue</param>
    /// <param name="dataMark">Third byte of the data prologue</param>
    /// <param name="ruined">Sector whose data is damaged after its check was made, -1 if none</param>
    /// <param name="rotate">Cells the track is rotated by, from where it was made</param>
    /// <param name="dataSecond">Second byte of the data prologue</param>
    /// <param name="plainSync">Whether the sync bytes before the data field are FF with no zero cells</param>
    internal static (byte[] bits, uint length) AppleII(int track, bool sixAndTwo, byte addressMark, byte dataMark,
                                                        int ruined = -1, int rotate = 7000, byte dataSecond = 0xAA,
                                                        bool plainSync = false)
    {
        List<bool> cells   = [];
        int        sectors = sixAndTwo ? 16 : 13;

        Sync(cells, 40);

        for(int s = 0; s < sectors; s++)
        {
            int volume = 254;

            Bytes(cells, [0xD5, 0xAA, addressMark]);
            FourAndFour(cells, volume);
            FourAndFour(cells, track);
            FourAndFour(cells, s);
            FourAndFour(cells, volume ^ track ^ s);
            Bytes(cells, [0xDE, 0xAA, 0xEB]);
            if(plainSync)
                Bytes(cells, [0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF]);
            else
                Sync(cells, 6);

            Bytes(cells, [0xD5, dataSecond, dataMark]);

            byte[] field = sixAndTwo ? Encode62(Data(track, s)) : Encode53(Data(track, s));

            if(s == ruined) field[100] = (byte)(field[100] == 0xFF ? 0xFE : 0xFF);

            Bytes(cells, field);
            Bytes(cells, [0xDE, 0xAA, 0xEB]);
            Sync(cells, sixAndTwo ? 14 : 18);
        }

        return Rotate(cells, rotate);
    }

    /// <summary>
    ///     A track holding only address fields of Apple II sectors, no data fields, the rest sync bytes: what an
    ///     address prologue found by chance in another encoding's data looks like when its checksum passes
    /// </summary>
    internal static (byte[] bits, uint length) AddressesOnly(int track, int count)
    {
        List<bool> cells = [];

        Sync(cells, 40);

        for(int s = 0; s < count; s++)
        {
            Bytes(cells, [0xD5, 0xAA, 0x96]);
            FourAndFour(cells, 254);
            FourAndFour(cells, track);
            FourAndFour(cells, s);
            FourAndFour(cells, 254 ^ track ^ s);
            Bytes(cells, [0xDE, 0xAA, 0xEB]);
            Sync(cells, 400);
        }

        Sync(cells, 4000);

        return Rotate(cells, 0);
    }

    /// <summary>A Sony track of 12 sectors (the outer zone), tags and data, rotated by cells</summary>
    internal static (byte[] bits, uint length) Sony(int track, int head, int ruined = -1, int rotate = 9000)
    {
        List<bool> cells = [];

        Sync(cells, 36);

        for(int s = 0; s < 12; s++)
        {
            int side = (track >> 6 & 1) | head << 5;

            Bytes(cells, [0xD5, 0xAA, 0x96]);
            Bytes(cells, [_six[track & 0x3F], _six[s], _six[side], _six[0x22], _six[(track & 0x3F) ^ s ^ side ^ 0x22]]);
            Bytes(cells, [0xDE, 0xAA]);
            Sync(cells, 6);
            Bytes(cells, [0xD5, 0xAA, 0xAD]);

            byte[] field = EncodeSony(s, Tag(track, s), Data(track, s, 512));

            if(s == ruined) field[300] = (byte)(field[300] == 0xFF ? 0xFE : 0xFF);

            Bytes(cells, field);
            Bytes(cells, [0xDE, 0xAA]);
            Sync(cells, 6);
        }

        return Rotate(cells, rotate);
    }

    static (byte[] bits, uint length) Rotate(List<bool> cells, int rotate)
    {
        rotate %= cells.Count;

        List<bool> rotated = [..cells.Skip(rotate), ..cells.Take(rotate)];
        byte[]     bits    = new byte[(rotated.Count + 7) / 8];

        for(int i = 0; i < rotated.Count; i++)
            if(rotated[i])
                bits[i / 8] |= (byte)(0x80 >> i % 8);

        return (bits, (uint)rotated.Count);
    }

    /// <summary>Revolutions of cells as flux: a transition for each cell with one, with jitter</summary>
    internal static Revolution Flux(byte[] bits, uint length, double cellTime, int seed)
    {
        Random       random      = new(seed);
        List<double> transitions = [];

        for(int i = 0; i < length; i++)
        {
            if((bits[i >> 3] & 0x80 >> (i & 7)) == 0) continue;

            double u1 = 1.0 - random.NextDouble();
            double u2 = random.NextDouble();

            transitions.Add((i + 0.5) * cellTime +
                            Math.Sqrt(-2 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2) * 0.03 * cellTime);
        }

        return new Revolution { Transitions = transitions.ToArray(), Duration = length * cellTime };
    }
}