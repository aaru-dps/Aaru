// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : DiscViewLiveFeedTests.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Aaru unit testing.
//
// --[ Description ] ----------------------------------------------------------
//
//     Tests of the feed of the live disc view.
//
// --[ License ] --------------------------------------------------------------
//
//     This program is free software: you can redistribute it and/or modify
//     it under the terms of the GNU General public License as
//     published by the Free Software Foundation, either version 3 of the
//     License, or (at your option) any later version.
//
//     This program is distributed in the hope that it will be useful,
//     but WITHOUT ANY WARRANTY; without even the implied warranty of
//     MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
//     GNU General public License for more details.
//
//     You should have received a copy of the GNU General public License
//     along with this program.  If not, see <http://www.gnu.org/licenses/>.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/

using System.Linq;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;
using Aaru.Core.Graphics;
using Aaru.Core.Image;
using Aaru.Flux.Recovery;
using Aaru.Gui.Helpers;
using Aaru.Gui.ViewModels.Panels;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Gui;

/// <summary>The feed that fills the pane of the disc view while dumping or decoding</summary>
[TestFixture]
[Category("Unit")]
public class DiscViewLiveFeedTests
{
    static DecodedTrack Decoded(uint head, ushort track)
    {
        FloppySectorInfo[] sectors =
        [
            new()
            {
                IdSector      = 1,
                IdSizeCode    = 2,
                Length        = 512,
                BitOffset     = 1000,
                DataBitOffset = 1700,
                Status        = SectorStatus.Dumped
            }
        ];

        FloppyTrackInfo info = new()
        {
            Head         = head,
            Track        = track,
            Encoding     = FloppyEncoding.Mfm,
            SectorCount  = 1,
            DataRateKbps = 250,
            Rpm          = 300
        };

        return new DecodedTrack(head, track, 0, new FloppyTrack(info, sectors, new byte[512], null, null), 100000,
                                null);
    }

    [Test]
    public void BeginShowsAnEmptyDisk()
    {
        DiscViewPaneViewModel pane = new(null);
        DiscViewLiveFeed      feed = new(pane, false);

        feed.Begin(2, 80);

        pane.HasView.Should().BeTrue();
        pane.View.Rings.Should().Be(80);
        pane.View.Sides.Should().HaveCount(2);
        pane.View.Sides[0].DumpedTracks.Should().Be(0);
    }

    [Test]
    public void ARefreshOnlyHappensWhenSomethingChanged()
    {
        DiscViewPaneViewModel pane = new(null);
        DiscViewLiveFeed      feed = new(pane, false);

        feed.Begin();

        feed.Refresh().Should().BeFalse();

        feed.AddSectors(Decoded(0, 0));
        feed.AddSectors(Decoded(1, 0));

        // Two tracks, one refresh
        feed.Refresh().Should().BeTrue();
        feed.Refresh().Should().BeFalse();

        pane.View.Kind.Should().Be(DiscViewKind.Sectors);
        pane.View.Sides.Select(static s => s.DumpedTracks).Sum().Should().Be(2);
    }

    [Test]
    public void TracksGivenBeforeBeginAreIgnored()
    {
        DiscViewPaneViewModel pane = new(null);
        DiscViewLiveFeed      feed = new(pane, false);

        feed.AddSectors(Decoded(0, 0));

        feed.Refresh().Should().BeFalse();
        pane.HasView.Should().BeFalse();
    }

    [Test]
    public void EndShowsOnlyTheHeadsThatWereRead()
    {
        DiscViewPaneViewModel pane = new(null);
        DiscViewLiveFeed      feed = new(pane, false);

        feed.Begin();
        feed.AddSectors(Decoded(0, 0));
        feed.Refresh();

        pane.View.Sides.Should().HaveCount(2);

        feed.End();

        pane.View.Sides.Should().HaveCount(1);
    }
}