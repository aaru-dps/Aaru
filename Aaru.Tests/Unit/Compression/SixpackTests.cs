// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : SixpackTests.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Aaru unit testing.
//
// --[ License ] --------------------------------------------------------------
//
//     This program is free software: you can redistribute it and/or modify
//     it under the terms of the GNU General Public License as
//     published by the Free Software Foundation, either version 3 of the
//     License, or (at your option) any later version.
//
//     This program is distributed in the hope that it will be useful,
//     but WITHOUT ANY WARRANTY; without even the implied warranty of
//     MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
//     GNU General Public License for more details.
//
//     You should have received a copy of the GNU General Public License
//     along with this program.  If not, see <http://www.gnu.org/licenses/>.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Aaru.Compression;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Compression;

[TestFixture]
[Category("Unit")]
public class SixpackTests
{
    const int MIN_COPY        = 3;
    const int MAX_COPY        = 64;
    const int CODES_PER_RANGE = MAX_COPY - MIN_COPY + 1;
    const int FIRST_CODE      = 257;
    const int MAX_CHAR        = FIRST_CODE + 6 * CODES_PER_RANGE - 1;
    const int SUCC_MAX        = MAX_CHAR + 1;
    const int TWICE_MAX       = 2 * MAX_CHAR + 1;
    const int MAX_DISTANCE    = 21839;

    static readonly int[] _copyBits = [4, 6, 8, 10, 12, 14];
    static readonly int[] _copyMin  = [0, 16, 80, 336, 1360, 5456];

    static byte[] Decode(byte[] source, int size)
    {
        byte[] destination = new byte[size];
        int    decoded     = Sixpack.DecodeBuffer(source, source.Length, destination);

        decoded.Should().Be(size);

        return destination;
    }

    /// <summary>SIXPACK encoder with the same adaptive model, greedy longest match search</summary>
    static byte[] Encode(byte[] data)
    {
        List<bool> bits  = [];
        int[]      left  = new int[MAX_CHAR  + 1];
        int[]      right = new int[MAX_CHAR  + 1];
        int[]      up    = new int[TWICE_MAX + 1];
        int[]      freq  = new int[TWICE_MAX + 1];

        for(int i = 2; i <= TWICE_MAX; i++)
        {
            up[i]   = i / 2;
            freq[i] = 1;
        }

        for(int i = 1; i <= MAX_CHAR; i++)
        {
            left[i]  = 2 * i;
            right[i] = 2 * i + 1;
        }

        void UpdateFreq(int a, int b)
        {
            do
            {
                freq[up[a]] = freq[a] + freq[b];
                a           = up[a];

                if(a != 1) b = left[up[a]] == a ? right[up[a]] : left[up[a]];
            } while(a != 1);

            if(freq[1] != 2000) return;

            for(int i = 1; i <= TWICE_MAX; i++) freq[i] >>= 1;
        }

        void UpdateModel(int code)
        {
            int a = code + SUCC_MAX;
            freq[a]++;

            if(up[a] == 1) return;

            int ua = up[a];
            UpdateFreq(a, left[ua] == a ? right[ua] : left[ua]);

            do
            {
                int uua = up[ua];
                int b   = left[uua] == ua ? right[uua] : left[uua];

                if(freq[a] > freq[b])
                {
                    if(left[uua] == ua)
                        right[uua] = a;
                    else
                        left[uua] = a;

                    int c;

                    if(left[ua] == a)
                    {
                        left[ua] = b;
                        c        = right[ua];
                    }
                    else
                    {
                        right[ua] = b;
                        c         = left[ua];
                    }

                    up[b] = ua;
                    up[a] = uua;
                    UpdateFreq(b, c);
                    a = b;
                }

                a  = up[a];
                ua = up[a];
            } while(ua != 1);
        }

        void EmitChar(int code)
        {
            List<bool> path = [];
            int        a    = code + SUCC_MAX;

            do
            {
                path.Add(right[up[a]] == a);
                a = up[a];
            } while(a != 1);

            for(int i = path.Count - 1; i >= 0; i--) bits.Add(path[i]);

            UpdateModel(code);
        }

        int pos = 0;

        while(pos < data.Length)
        {
            int bestLength   = 0;
            int bestDistance = 0;

            for(int distance = MIN_COPY; distance <= Math.Min(pos, MAX_DISTANCE + MAX_COPY); distance++)
            {
                int length = 0;

                while(length < MAX_COPY            &&
                      length < distance            &&
                      pos + length < data.Length   &&
                      distance - length - 1 <= MAX_DISTANCE &&
                      data[pos + length] == data[pos - distance + length])
                    length++;

                if(distance - length > MAX_DISTANCE || length <= bestLength) continue;

                bestLength   = length;
                bestDistance = distance;
            }

            if(bestLength < MIN_COPY)
            {
                EmitChar(data[pos++]);

                continue;
            }

            int extra = bestDistance - bestLength;
            int index = 5;

            while(extra < _copyMin[index]) index--;

            EmitChar(FIRST_CODE + index * CODES_PER_RANGE + bestLength - MIN_COPY);

            for(int i = 0; i < _copyBits[index]; i++) bits.Add((extra - _copyMin[index] >> i & 1) == 1);

            pos += bestLength;
        }

        EmitChar(256);

        byte[] encoded = new byte[(bits.Count + 7) / 8];

        for(int i = 0; i < bits.Count; i++)
            if(bits[i])
                encoded[i / 8] |= (byte)(0x80 >> i % 8);

        return encoded;
    }

    [Test]
    public void Literals()
    {
        byte[] source = Convert.FromHexString("64D41BB57C3DE75F940D6D9075F3339D40");

        Encoding.ASCII.GetString(Decode(source, 24)).Should().Be("TOBEORNOTTOBEORTOBEORNOT");
    }

    [Test]
    public void OnlyTerminator()
    {
        byte[] source      = Encode([]);
        byte[] destination = new byte[16];

        Sixpack.DecodeBuffer(source, source.Length, destination).Should().Be(0);
    }

    [Test]
    public void ShortCopies()
    {
        byte[] data = Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat("XPACK diskette ", 40)));

        Decode(Encode(data), data.Length).Should().Equal(data);
    }

    [Test]
    public void AllDistanceRanges()
    {
        byte[] data = new byte[24000];
        uint   seed = 1;

        for(int i = 0; i < data.Length; i++)
        {
            seed    = seed * 1103515245 + 12345;
            data[i] = (byte)(seed >> 16);
        }

        // Repeat earlier runs from every distance range, the longest close to the limit
        int[] distances = [10, 50, 200, 1000, 4000, 20000];
        int   pos       = 20000;

        foreach(int distance in distances)
        {
            Array.Copy(data, pos - distance, data, pos, 40);
            pos += 600;
        }

        Decode(Encode(data), data.Length).Should().Equal(data);
    }

    [Test]
    public void FrequenciesAreHalved()
    {
        byte[] data = new byte[6000];
        uint   seed = 2;

        for(int i = 0; i < data.Length; i++)
        {
            seed    = seed * 1103515245 + 12345;
            data[i] = (byte)('A' + (seed >> 16) % 4);
        }

        Decode(Encode(data), data.Length).Should().Equal(data);
    }

    [Test]
    public void OutputLargerThanDestinationFails()
    {
        byte[] source      = Convert.FromHexString("64D41BB57C3DE75F940D6D9075F3339D40");
        byte[] destination = new byte[10];

        Sixpack.DecodeBuffer(source, source.Length, destination).Should().Be(-1);
    }

    [Test]
    public void MissingTerminatorFails()
    {
        byte[] source      = Convert.FromHexString("64D41BB57C3DE75F940D6D9075F3339D40");
        byte[] destination = new byte[65536];

        Sixpack.DecodeBuffer(source, source.Length - 4, destination).Should().Be(-1);
    }

    [Test]
    public void NullBuffersFail()
    {
        Sixpack.DecodeBuffer(null, 0, new byte[1]).Should().Be(-1);
        Sixpack.DecodeBuffer([0], 1, null).Should().Be(-1);
    }
}