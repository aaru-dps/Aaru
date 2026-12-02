// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : SoundTests.cs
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
using System.Buffers.Binary;
using System.Linq;
using System.Text;
using Aaru.Core;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Dumping;

[TestFixture]
public class SoundTests
{
    [Test]
    public void TaDaIsAValidPcmWave()
    {
        byte[] wave = Sound.CreateTaDa();

        Encoding.ASCII.GetString(wave, 0, 4).Should().Be("RIFF");
        BinaryPrimitives.ReadInt32LittleEndian(wave.AsSpan(4)).Should().Be(wave.Length - 8);
        Encoding.ASCII.GetString(wave, 8,  8).Should().Be("WAVEfmt ");
        BinaryPrimitives.ReadInt16LittleEndian(wave.AsSpan(20)).Should().Be(1);
        BinaryPrimitives.ReadInt16LittleEndian(wave.AsSpan(22)).Should().Be(1);
        BinaryPrimitives.ReadInt16LittleEndian(wave.AsSpan(34)).Should().Be(16);
        Encoding.ASCII.GetString(wave, 36, 4).Should().Be("data");
        BinaryPrimitives.ReadInt32LittleEndian(wave.AsSpan(40)).Should().Be(wave.Length - 44);
    }

    [Test]
    public void TaDaIsShortAndNotSilent()
    {
        byte[] wave       = Sound.CreateTaDa();
        int    sampleRate = BinaryPrimitives.ReadInt32LittleEndian(wave.AsSpan(24));
        double seconds    = (wave.Length - 44) / 2.0 / sampleRate;

        seconds.Should().BeInRange(0.5, 2);

        int peak = Enumerable.Range(0, (wave.Length - 44) / 2)
                             .Max(i => Math.Abs((int)BinaryPrimitives.ReadInt16LittleEndian(wave.AsSpan(44 + i * 2))));

        peak.Should().BeGreaterThan(short.MaxValue / 4);
    }
}