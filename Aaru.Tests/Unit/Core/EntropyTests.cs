// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : EntropyTests.cs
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
using FluentAssertions;
using NUnit.Framework;
using EntropyCalculator = Aaru.Core.Entropy;

namespace Aaru.Tests.Unit.Core;

[TestFixture]
[Category("Unit")]
public class EntropyTests
{
    static ulong[] NaiveCount(byte[] data)
    {
        ulong[] table = new ulong[256];

        foreach(byte b in data) table[b]++;

        return table;
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(7)]
    [TestCase(8)]
    [TestCase(9)]
    [TestCase(2048)]
    [TestCase(2352)]
    [TestCase(65537)]
    public void CountBytesMatchesNaiveLoop(int length)
    {
        byte[] data = new byte[length];
        new Random(length).NextBytes(data);

        ulong[] table = new ulong[256];
        EntropyCalculator.CountBytes(data, table);

        table.Should().Equal(NaiveCount(data));
    }

    [Test]
    public void CountBytesAllEqual()
    {
        byte[] data = new byte[4099];
        Array.Fill(data, (byte)0xE5);

        ulong[] table = new ulong[256];
        EntropyCalculator.CountBytes(data, table);

        table[0xE5].Should().Be(4099);
        table.Should().Equal(NaiveCount(data));
    }

    [Test]
    public void CountBytesAccumulates()
    {
        byte[] data = [1, 2, 3, 4, 5, 6, 7, 8, 9, 1];

        ulong[] table = new ulong[256];
        EntropyCalculator.CountBytes(data, table);
        EntropyCalculator.CountBytes(data, table);

        table[1].Should().Be(4);
        table[9].Should().Be(2);
    }

    [Test]
    public void EntropyOfEmptyIsZero() => EntropyCalculator.ComputeEntropy(new ulong[256], 0).Should().Be(0);

    [Test]
    public void EntropyOfConstantDataIsZero()
    {
        ulong[] table = new ulong[256];
        table[0] = 2048;

        EntropyCalculator.ComputeEntropy(table, 2048).Should().Be(0);
    }

    [Test]
    public void EntropyOfUniformDataIsEight()
    {
        ulong[] table = new ulong[256];
        Array.Fill(table, 16UL);

        EntropyCalculator.ComputeEntropy(table, 4096).Should().BeApproximately(8, 1e-12);
    }

    [Test]
    public void EntropyOfTwoValuesIsOneAndNotNaN()
    {
        ulong[] table = new ulong[256];
        table[0x00] = 512;
        table[0xFF] = 512;

        double entropy = EntropyCalculator.ComputeEntropy(table, 1024);

        double.IsNaN(entropy).Should().BeFalse();
        entropy.Should().BeApproximately(1, 1e-12);
    }
}