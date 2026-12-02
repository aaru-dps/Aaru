// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : CdMidiTests.cs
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

using Aaru.Decoders.CD;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Decoders;

/// <summary>CD+MIDI packs, from synthetic packs</summary>
[TestFixture]
[Category("Unit")]
public class CdMidiTests
{
    [Test]
    public void PacksBytesMostSignificantBitFirst()
    {
        byte[] pack = CdMidi.BuildPack([0x90, 0x3C, 0x7F]);

        pack[0].Should().Be(0x18);
        pack[1].Should().Be(3);

        // 0x90 0x3C 0x7F = 100100 000011 110001 111111
        pack[4].Should().Be(0x24);
        pack[5].Should().Be(0x03);
        pack[6].Should().Be(0x31);
        pack[7].Should().Be(0x3F);
        pack[8].Should().Be(0);
        CdGraphics.CheckParity(pack).Should().BeTrue();
        CdMidi.IsMidiPack(pack).Should().BeTrue();
    }

    [Test]
    public void UnpacksTwelveBytes()
    {
        byte[] data = [0xF0, 0x7E, 0x00, 0x09, 0x01, 0xF7, 0x90, 0x00, 0x00, 0xFF, 0x80, 0x01];
        byte[] pack = CdMidi.BuildPack(data);
        var    out_ = new byte[CdMidi.MAX_BYTES];

        CdMidi.GetMidiBytes(pack, out_).Should().Be(12);
        out_.Should().Equal(data);
    }

    [Test]
    public void CountKeepsZeroDataBytes()
    {
        // Velocity 0 is a valid data byte, the count says it is there
        byte[] pack = CdMidi.BuildPack([0x90, 0x40, 0x00]);
        var    out_ = new byte[CdMidi.MAX_BYTES];

        CdMidi.GetMidiBytes(pack, out_).Should().Be(3);
        out_[..3].Should().Equal(0x90, 0x40, 0x00);
    }

    [Test]
    public void ClampsCountToTwelve()
    {
        byte[] pack = CdMidi.BuildPack([1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12]);
        pack[1] = 15;
        var output = new byte[CdMidi.MAX_BYTES];

        CdMidi.GetMidiBytes(pack, output).Should().Be(12);
    }

    [Test]
    public void EmptyPackHasNoBytes()
    {
        byte[] pack   = CdMidi.BuildPack([]);
        var    output = new byte[CdMidi.MAX_BYTES];

        CdMidi.GetMidiBytes(pack, output).Should().Be(0);
        CdMidi.IsMidiPack(new byte[24]).Should().BeFalse();
    }
}