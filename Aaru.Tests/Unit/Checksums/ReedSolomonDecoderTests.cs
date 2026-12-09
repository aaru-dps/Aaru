// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : ReedSolomonDecoderTests.cs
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
using Aaru.Checksums;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Checksums;

/// <summary>
///     Corpus-free tests of the generic Reed-Solomon coder with codes that correct more than one symbol, with errors,
///     erasures and both mixed, up to the limit of each code.
/// </summary>
[TestFixture]
[Category("Unit")]
public class ReedSolomonDecoderTests
{
    uint _state;

    [SetUp]
    public void SetUp() => _state = 0x12345678;

    int Next(int limit)
    {
        _state = _state * 1664525 + 1013904223;

        return (int)((_state >> 8) % (uint)limit);
    }

    /// <summary>Builds a codeword with the parity in the lowest positions, as the coder defines it</summary>
    int[] RandomCodeword(ReedSolomon reedSolomon, int n, int k)
    {
        var data = new int[k];

        for(var i = 0; i < k; i++) data[i] = Next(n + 1);

        reedSolomon.encode_rs(data, out int[] parity).Should().Be(0);

        var codeword = new int[n];
        Array.Copy(parity, 0, codeword, 0,     n - k);
        Array.Copy(data,   0, codeword, n - k, k);

        return codeword;
    }

    /// <summary>Changes the given number of different symbols, returning where they are</summary>
    List<int> Corrupt(int[] codeword, int n, int count, List<int> avoid)
    {
        List<int> positions = [];

        while(positions.Count < count)
        {
            int position = Next(n);

            if(positions.Contains(position) || avoid.Contains(position)) continue;

            codeword[position] ^= 1 + Next(n);
            positions.Add(position);
        }

        return positions;
    }

    [TestCase(15,  11,  4)]
    [TestCase(15,  9,   4)]
    [TestCase(255, 253, 8)]
    [TestCase(255, 239, 8)]
    [TestCase(255, 223, 8)]
    [TestCase(1023, 1003, 10)]
    public void CorrectsErrorsAndErasuresUpToTheLimit(int n, int k, int m)
    {
        ReedSolomon reedSolomon = new();
        reedSolomon.InitRs(n, k, m);

        int parity = n - k;

        for(var erasures = 0; erasures <= parity; erasures++)
        {
            for(var errors = 0; errors <= (parity - erasures) / 2; errors++)
            {
                int[] expected = RandomCodeword(reedSolomon, n, k);
                var   received = (int[])expected.Clone();

                List<int> erased   = Corrupt(received, n, erasures, []);
                List<int> wrong    = Corrupt(received, n, errors, erased);
                var       erasPos  = new int[parity];

                erased.CopyTo(erasPos);

                int corrected = reedSolomon.eras_dec_rs(received, erasPos, erasures);

                corrected.Should().Be(erasures + errors, "there are {0} erasures and {1} errors", erasures, errors);
                received.Should().Equal(expected, "there are {0} erasures and {1} errors", erasures, errors);

                erasPos[..corrected].Should().BeEquivalentTo([..erased, ..wrong]);
            }
        }
    }

    [Test]
    public void UntouchedCodewordNeedsNoCorrection()
    {
        ReedSolomon reedSolomon = new();
        reedSolomon.InitRs(255, 223, 8);

        int[] expected = RandomCodeword(reedSolomon, 255, 223);
        var   received = (int[])expected.Clone();

        reedSolomon.eras_dec_rs(received, out _, 0).Should().Be(0);
        received.Should().Equal(expected);
    }

    [Test]
    public void SymbolsOutOfRangeAreRejected()
    {
        ReedSolomon reedSolomon = new();
        reedSolomon.InitRs(255, 223, 8);

        var data = new int[223];
        data[5] = 256;

        reedSolomon.encode_rs(data, out _).Should().Be(-1);

        var codeword = new int[255];
        codeword[7] = -1;

        reedSolomon.eras_dec_rs(codeword, out _, 0).Should().Be(-1);
    }

    [Test]
    public void LengthMustMatchTheField()
    {
        ReedSolomon reedSolomon = new();

        Action shortened = () => reedSolomon.InitRs(26, 24, 8);

        shortened.Should().Throw<ArgumentOutOfRangeException>();
    }
}