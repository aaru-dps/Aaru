// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : HfeFitTests.cs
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

using System.Linq;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;
using Aaru.Flux.Decoders;
using Aaru.Images;
using Aaru.Tests.Unit.Flux;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Images;

/// <summary>
///     HFE stores tracks in whole bytes: an AmigaDOS track of any length, its last sector across the index, made a
///     whole number of bytes long inside its gap still reads every sector; padded at its end, it does not
/// </summary>
[TestFixture]
public class HfeFitTests
{
    static FloppySectorInfo[] Decode(byte[] bits, uint length)
    {
        BitstreamInfo info = new()
        {
            BitLength       = length,
            NominalCellTime = 2_000_000UL,
            Encoding        = FloppyEncoding.AmigaMfm
        };

        new AmigaDecoder().Decode(info, bits, [0], null, out _, out FloppySectorInfo[] sectors, out _)
                          .Should()
                          .Be(ErrorNumber.NoError);

        return sectors;
    }

    [TestCase(3)]
    [TestCase(5)]
    [TestCase(7)]
    public void Track_made_whole_bytes_inside_its_gap_reads_across_the_index(int trim)
    {
        (byte[] bits, uint length) = AmigaDecoderTests.Track(trim);
        uint target = (length + 7) / 8 * 8;

        length.Should().NotBe(target);

        FloppySectorInfo[] sectors = Decode(HFE.Fit(bits, length, target), target);

        sectors.Should().HaveCount(11);
        sectors.Where(static s => s.Status == SectorStatus.Dumped).Should().HaveCount(10);
        sectors.Single(static s => s.Status != SectorStatus.Dumped).IdSector.Should().Be(5);
        sectors.Single(static s => (s.Flags & FloppySectorFlags.DataWrapsIndex) != 0)
               .Status.Should()
               .Be(SectorStatus.Dumped);
    }

    [Test]
    public void Track_padded_at_its_end_breaks_the_sector_across_the_index()
    {
        (byte[] bits, uint length) = AmigaDecoderTests.Track(3);
        uint   target = (length + 7) / 8 * 8;
        byte[] padded = new byte[target / 8];
        System.Array.Copy(bits, padded, padded.Length);
        padded[^1] &= (byte)(0xFF << (int)(8 - length % 8));

        Decode(padded, target).Single(static s => (s.Flags & FloppySectorFlags.DataWrapsIndex) != 0)
                              .Status.Should()
                              .Be(SectorStatus.Errored);
    }

    [Test]
    public void Track_already_whole_bytes_is_kept()
    {
        (byte[] bits, uint length) = AmigaDecoderTests.Track();

        (length % 8).Should().Be(0);
        HFE.Fit(bits, length, length).Should().Equal(bits.Take((int)(length / 8)));
    }
}