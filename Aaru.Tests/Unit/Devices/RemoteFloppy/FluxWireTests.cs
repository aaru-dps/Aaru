// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FluxWireTests.cs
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

using System.Collections.Generic;
using Aaru.Devices.Remote;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Devices.RemoteFloppy;

/// <summary>Flux intervals go through the wire encodings unchanged</summary>
[TestFixture]
public class FluxWireTests
{
    /// <summary>Intervals at the edges of each length of the variable encoding, and the bytes each takes</summary>
    static readonly object[] _vectors =
    [
        new object[] { 0u, new byte[] { 0x00 } },
        new object[] { 1u, new byte[] { 0x01 } },
        new object[] { 247u, new byte[] { 0xF7 } },
        new object[] { 248u, new byte[] { 0xF8, 0x00 } },
        new object[] { 503u, new byte[] { 0xF8, 0xFF } },
        new object[] { 504u, new byte[] { 0xF9, 0x00 } },
        new object[] { 2039u, new byte[] { 0xFE, 0xFF } },
        new object[] { 2040u, new byte[] { 0xFF, 0xF8, 0x07, 0x00, 0x00 } },
        new object[] { 14400000u, new byte[] { 0xFF, 0x00, 0xBA, 0xDB, 0x00 } },
        new object[] { uint.MaxValue, new byte[] { 0xFF, 0xFF, 0xFF, 0xFF, 0xFF } }
    ];

    [TestCaseSource(nameof(_vectors))]
    public void Variable_encoding_takes_the_documented_bytes(uint interval, byte[] bytes)
    {
        FluxWire.Encode([interval], AaruFloppyFluxEncoding.Var).Should().Equal(bytes);

        FluxWire.TryDecode(bytes, AaruFloppyFluxEncoding.Var, 1, out List<uint> decoded).Should().BeTrue();
        decoded.Should().Equal(interval);
    }

    [TestCase(AaruFloppyFluxEncoding.Var)]
    [TestCase(AaruFloppyFluxEncoding.Raw32)]
    public void Intervals_come_back_unchanged(AaruFloppyFluxEncoding encoding)
    {
        List<uint> intervals = [];

        for(uint i = 0; i < 4096; i++) intervals.Add(i);

        intervals.AddRange([65535, 65536, 1000000, 14400000, uint.MaxValue - 1, uint.MaxValue, 0, 247, 248]);

        byte[] data = FluxWire.Encode(intervals, encoding);

        FluxWire.TryDecode(data, encoding, (uint)intervals.Count, out List<uint> decoded).Should().BeTrue();
        decoded.Should().Equal(intervals);
    }

    [Test]
    public void Raw32_is_four_little_endian_bytes_each()
    {
        FluxWire.Encode([0x12345678, 1], AaruFloppyFluxEncoding.Raw32).Should()
                .Equal(0x78, 0x56, 0x34, 0x12, 0x01, 0x00, 0x00, 0x00);
    }

    [Test]
    public void Nothing_is_no_intervals()
    {
        FluxWire.TryDecode([], AaruFloppyFluxEncoding.Var, 0, out List<uint> decoded).Should().BeTrue();
        decoded.Should().BeEmpty();
    }

    [Test]
    public void A_count_that_does_not_match_is_refused()
    {
        byte[] data = FluxWire.Encode([1, 300, 70000], AaruFloppyFluxEncoding.Var);

        FluxWire.TryDecode(data, AaruFloppyFluxEncoding.Var, 2, out _).Should().BeFalse();
        FluxWire.TryDecode(data, AaruFloppyFluxEncoding.Var, 4, out _).Should().BeFalse();
        FluxWire.TryDecode([1, 2, 3, 4, 5], AaruFloppyFluxEncoding.Raw32, 1, out _).Should().BeFalse();
    }

    [Test]
    public void A_cut_interval_is_refused()
    {
        FluxWire.TryDecode([0xF8], AaruFloppyFluxEncoding.Var, 1, out _).Should().BeFalse();
        FluxWire.TryDecode([0xFF, 1, 2, 3], AaruFloppyFluxEncoding.Var, 1, out _).Should().BeFalse();
    }

    [Test]
    public void An_unknown_encoding_is_refused()
    {
        FluxWire.TryDecode([1], (AaruFloppyFluxEncoding)7, 1, out _).Should().BeFalse();
    }
}