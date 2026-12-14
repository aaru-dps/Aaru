// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : DiscViewSectorSpanTests.cs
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

using System.IO;
using System.Linq;
using System.Text;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;
using Aaru.Core.Graphics;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Graphics;

/// <summary>The sector each span of a disc view belongs to, and the physical tracks a ring stands for</summary>
[TestFixture]
[Category("Unit")]
public class DiscViewSectorSpanTests
{
    static DiscViewSource Track(ushort track, int sectors, bool known = true)
    {
        FloppySectorInfo[] list = new FloppySectorInfo[sectors];

        for(int i = 0; i < sectors; i++)
        {
            list[i] = new FloppySectorInfo
            {
                IdSector      = (ushort)(i + 10),
                IdSizeCode    = 2,
                Length        = 512,
                BitOffset     = known ? (uint)(1000 + i * 11000) : 0,
                DataBitOffset = known ? (uint)(1700 + i * 11000) : 0,
                Status        = SectorStatus.Dumped
            };
        }

        return new DiscViewSource
        {
            Info = new FloppyTrackInfo
            {
                Track        = track,
                Encoding     = FloppyEncoding.Mfm,
                SectorCount  = (ushort)sectors,
                DataRateKbps = 250,
                Rpm          = 300
            },
            Sectors = list,
            Cells   = 100000
        };
    }

    [Test]
    public void SpansCarryTheirSectorAndItsId()
    {
        DiscView view = DiscViewBuilder.Build([Track(0, 9)]);

        DiscViewSpan[] data = view.Sides[0].Tracks[0].Spans.Where(static s => s.Area == DiscViewArea.Good).ToArray();

        data.Select(static s => s.Sector).Should().Equal(1, 2, 3, 4, 5, 6, 7, 8, 9);
        data.Select(static s => (int)s.SectorId).Should().Equal(10, 11, 12, 13, 14, 15, 16, 17, 18);
        data.Should().OnlyContain(static s => s.Length == 512);

        view.Sides[0].Tracks[0].Spans.Where(static s => s.Area == DiscViewArea.IdField)
            .Select(static s => s.Sector)
            .Should()
            .Equal(1, 2, 3, 4, 5, 6, 7, 8, 9);
    }

    [Test]
    public void SpreadSectorsAreNumberedToo()
    {
        DiscView view = DiscViewBuilder.Build([Track(0, 3, false)]);

        view.Sides[0].Tracks[0].Spans.Where(static s => s.Area == DiscViewArea.Good).Select(static s => s.Sector)
            .Should()
            .Equal(1, 2, 3);
    }

    [Test]
    public void TheRingStepIsKept()
    {
        DiscViewBuilder.Build([Track(0, 9), Track(1, 9)]).RingStep.Should().Be(1);
        DiscViewBuilder.Build([Track(0, 9), Track(2, 9)]).RingStep.Should().Be(2);
    }

    [Test]
    public void TheViewCanBeDrawnAsSvg()
    {
        using MemoryStream stream = new();

        DiscViewPainter.WriteSvg(DiscViewBuilder.Build([Track(0, 9), Track(1, 9)]), 400, stream);

        string svg = Encoding.UTF8.GetString(stream.ToArray());

        svg.Should().Contain("<svg");
        svg.Should().Contain("</svg>");
    }
}