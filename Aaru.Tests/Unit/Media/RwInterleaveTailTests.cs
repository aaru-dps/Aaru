// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : RwInterleaveTailTests.cs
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
using Aaru.Core.Media;
using Aaru.Decoders.CD;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Media;

/// <summary>
///     Covers the recognition of R-W subchannel when fixing it. A sector following CD+G packs holds packs with no
///     mode whose other symbols are the parts of the earlier packs that the interleave delays, and must not be taken
///     as noise.
/// </summary>
[TestFixture]
[Category("Unit")]
public class RwInterleaveTailTests
{
    /// <summary>Interleaves a sector of TV graphics packs followed by a sector of empty packs</summary>
    static byte[] GraphicsThenEmpty()
    {
        var packs = new byte[CdGraphics.SECTOR_SIZE * 2];

        for(var p = 0; p < CdGraphics.PACKS_PER_SECTOR; p++)
        {
            Span<byte> pack = packs.AsSpan(p * CdGraphics.PACK_SIZE, CdGraphics.PACK_SIZE);
            pack[0] = CdGraphics.MODE_TV_GRAPHICS;
            pack[1] = 38;

            for(var s = 4; s < 20; s++) pack[s] = (byte)((0x15 + s + p) & 0x3F);

            CdGraphics.ComputeParity(pack);
        }

        return CdGraphics.Interleave(packs);
    }

    [Test]
    public void GraphicsSectorIsRecognized()
    {
        byte[] sector = GraphicsThenEmpty()[..CdGraphics.SECTOR_SIZE];

        CompactDisc.DetectRwPackets(sector, out bool allZeroModes, out bool rwPacket, out bool cdtextPacket);

        rwPacket.Should().BeTrue();
        allZeroModes.Should().BeFalse();
        cdtextPacket.Should().BeFalse();
    }

    [Test]
    public void InterleaveTailIsRecognized()
    {
        byte[] sector = GraphicsThenEmpty()[CdGraphics.SECTOR_SIZE..];

        // The tail carries data, so it is neither all zeros nor a pattern
        sector.Should().Contain(static b => b != 0);

        CompactDisc.DetectRwPackets(sector, out bool allZeroModes, out bool rwPacket, out bool cdtextPacket);

        allZeroModes.Should().BeTrue();
        rwPacket.Should().BeFalse();
        cdtextPacket.Should().BeFalse();
    }

    [Test]
    public void NoiseIsNotRecognized()
    {
        var sector = new byte[CdGraphics.SECTOR_SIZE];

        for(var i = 0; i < sector.Length; i++) sector[i] = (byte)((i * 37 + 11) & 0x3F);

        CompactDisc.DetectRwPackets(sector, out bool allZeroModes, out bool rwPacket, out _);

        allZeroModes.Should().BeFalse();
        rwPacket.Should().BeFalse();
    }
}