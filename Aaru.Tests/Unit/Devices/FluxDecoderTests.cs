// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FluxDecoderTests.cs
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
using System.Linq;
using Aaru.Core.Devices.Dumping;
using Aaru.Devices.Greaseweazle;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Devices;

/// <summary>The flux stream of READ_FLUX, in Greaseweazle's encoding and in Ma'at's packed one</summary>
[TestFixture]
public class FluxDecoderTests
{
    /// <summary>Ma'at spec 05-flux-capture.md, 5.6.8: w = 5, B = 20</summary>
    static readonly byte[] _packedExample = Convert.FromHexString("04F20FFF01150101011E1F111FFF02AF1B0101F9E50300");

    [Test]
    public void Packed_stream_of_the_specification()
    {
        FluxDecoder decoder = new(5, 20);
        decoder.Feed(_packedExample);

        decoder.Ended.Should().BeTrue();
        decoder.Invalid.Should().BeFalse();
        decoder.Intervals.Should().Equal(24u, 36u, 48u, 30u, 17u, 2000u, 25u);

        // 10 ticks after the end of the third interval
        decoder.Indexes.Should().Equal(24ul + 36 + 48 + 10);
    }

    /// <summary>USB packets cut a stream anywhere: inside a code, an opcode or an N28</summary>
    [Test]
    public void Packed_stream_fed_a_byte_at_a_time()
    {
        FluxDecoder decoder = new(5, 20);

        foreach(byte b in _packedExample) decoder.Feed([b]);

        decoder.Ended.Should().BeTrue();
        decoder.Intervals.Should().Equal(24u, 36u, 48u, 30u, 17u, 2000u, 25u);
        decoder.Indexes.Should().Equal(118ul);
    }

    /// <summary>Greaseweazle's encoding: short and two-byte intervals, an index pulse, a long gap, the end byte</summary>
    [Test]
    public void Greaseweazle_stream()
    {
        // 100; 300 = 250 + 0 * 255 + (51 - 1); index 7 ticks on; 2000 = SPACE 1751 then 249; end
        byte[] stream = [100, 250, 51, 0xFF, 1, 15, 1, 1, 1, 0xFF, 2, 0xAF, 0x1B, 1, 1, 249, 0];

        FluxDecoder decoder = new();
        decoder.Feed(stream);

        decoder.Ended.Should().BeTrue();
        decoder.Intervals.Should().Equal(100u, 300u, 2000u);
        decoder.Indexes.Should().Equal(407ul);
    }

    [Test]
    public void Packing_follows_the_density_of_the_flux()
    {
        // Extra density MFM: intervals of 24, 36 and 48 ticks
        Dump.Packing(Enumerable.Repeat(new uint[] { 24, 36, 48 }, 100).SelectMany(static x => x).ToArray())
            .Should()
            .Be(((byte)5, (ushort)20));

        // High density: 48, 72 and 96
        Dump.Packing(Enumerable.Repeat(new uint[] { 48, 72, 96 }, 100).SelectMany(static x => x).ToArray())
            .Should()
            .Be(((byte)6, (ushort)40));

        // Double density needs no packing: an overflow there is the computer's
        Dump.Packing(Enumerable.Repeat(new uint[] { 96, 144, 192 }, 100).SelectMany(static x => x).ToArray())
            .Should()
            .BeNull();

        // Unformatted tracks give noise, intervals shorter than any encoding's, which no packing helps
        Dump.Packing(Enumerable.Repeat(new uint[] { 3, 7, 11 }, 100).SelectMany(static x => x).ToArray())
            .Should()
            .BeNull();
    }
}