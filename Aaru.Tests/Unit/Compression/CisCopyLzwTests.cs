// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : CisCopyLzwTests.cs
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
using System.Text;
using Aaru.Compression;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Compression;

[TestFixture]
[Category("Unit")]
public class CisCopyLzwTests
{
    static byte[] Decode(byte[] source, int size)
    {
        byte[] destination = new byte[size];
        int    decoded     = CisCopyLzw.DecodeBuffer(source, source.Length, destination);

        decoded.Should().Be(size);

        return destination;
    }

    /// <summary>Encoder mirroring the one in CCOPY.EXE, with an exact dictionary instead of its hash table</summary>
    static byte[] Encode(byte[] data)
    {
        List<bool>                  bits       = [];
        Dictionary<(int prefix, byte suffix), int> dictionary = [];
        int                         next       = 0x100;
        int                         width      = 9;

        void Emit(int code)
        {
            switch(next)
            {
                case 0x101:
                    width = 9;

                    break;
                case 0x201:
                    width = 10;

                    break;
                case 0x401:
                    width = 11;

                    break;
                case 0x801:
                    width = 12;

                    break;
            }

            for(int i = width - 1; i >= 0; i--) bits.Add((code >> i & 1) == 1);
        }

        int current = data[0];

        for(int i = 1; i < data.Length; i++)
        {
            if(dictionary.TryGetValue((current, data[i]), out int code))
            {
                current = code;

                continue;
            }

            Emit(current);
            dictionary[(current, data[i])] = next++;

            if(next > 0xFFF)
            {
                next = 0x100;
                dictionary.Clear();
            }

            current = data[i];
        }

        Emit(current);

        byte[] encoded = new byte[(bits.Count + 7) / 8];

        for(int i = 0; i < bits.Count; i++)
            if(bits[i])
                encoded[i / 8] |= (byte)(0x80 >> i % 8);

        return encoded;
    }

    [Test]
    public void Literals()
    {
        byte[] source = Convert.FromHexString("2A13C8445279489C4F2A402050484C0E0B07");

        Encoding.ASCII.GetString(Decode(source, 24)).Should().Be("TOBEORNOTTOBEORTOBEORNOT");
    }

    [Test]
    public void CodeNotYetInDictionary()
    {
        byte[] source = Convert.FromHexString("30C02030281C120B068100");

        Encoding.ASCII.GetString(Decode(source, 40)).Should().Be(new string('a', 40));
    }

    [Test]
    public void WiderCodes()
    {
        byte[] data = new byte[1200];
        uint   seed = 1;

        for(int i = 0; i < data.Length; i++)
        {
            seed    = seed * 1103515245 + 12345;
            data[i] = (byte)('A' + (seed >> 16) % 8);
        }

        Decode(Encode(data), data.Length).Should().Equal(data);
    }

    [Test]
    public void DictionaryRestarts()
    {
        byte[] data = new byte[9216];
        uint   seed = 2;

        for(int i = 0; i < data.Length; i++)
        {
            seed    = seed * 1103515245 + 12345;
            data[i] = (byte)(seed >> 16);
        }

        Decode(Encode(data), data.Length).Should().Equal(data);
    }

    [Test]
    public void OutputLargerThanDestinationIsTruncated()
    {
        byte[] source = Convert.FromHexString("30C02030281C120B068100");

        Decode(source, 10).Should().Equal(Encoding.ASCII.GetBytes(new string('a', 10)));
    }

    [Test]
    public void FirstCodeNotLiteralFails()
    {
        byte[] destination = new byte[16];

        CisCopyLzw.DecodeBuffer([0xFF, 0x80, 0x00], 3, destination).Should().Be(-1);
    }

    [Test]
    public void CodeBeyondDictionaryFails()
    {
        // 'A' then code 0x1FF while the next free code is 0x100
        byte[] destination = new byte[16];

        CisCopyLzw.DecodeBuffer([0x20, 0xFF, 0xC0, 0x00], 4, destination).Should().Be(-1);
    }
}