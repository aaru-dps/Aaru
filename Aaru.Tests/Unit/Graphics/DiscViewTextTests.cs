// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : DiscViewTextTests.cs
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
using System.IO;
using System.Linq;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;
using Aaru.Core.Graphics;
using FluentAssertions;
using NUnit.Framework;

using Spectre.Console;

namespace Aaru.Tests.Unit.Graphics;

/// <summary>Disc views drawn as text</summary>
[TestFixture]
[Category("Unit")]
public class DiscViewTextTests
{
    const int SIZE = 40;

    static DiscView View(SectorStatus status)
    {
        FloppySectorInfo[] sectors = new FloppySectorInfo[4];

        for(int i = 0; i < 4; i++)
        {
            sectors[i] = new FloppySectorInfo
            {
                IdSector      = (ushort)(i + 1),
                IdSizeCode    = 2,
                Length        = 512,
                BitOffset     = (uint)(i * 25000 + 100),
                DataBitOffset = (uint)(i * 25000 + 800),
                Status        = i == 0 ? status : SectorStatus.Dumped
            };
        }

        List<DiscViewSource> tracks = [];

        for(ushort t = 0; t < 4; t++)
        {
            tracks.Add(new DiscViewSource
            {
                Info = new FloppyTrackInfo
                {
                    Track    = t,
                    Encoding = FloppyEncoding.Mfm
                },
                Sectors = t == 3 ? [] : sectors,
                Cells   = 100000
            });
        }

        // The last track is unformatted
        DiscViewSource last = tracks[3];
        last.Info.Flags = FloppyTrackFlags.Unformatted;
        tracks[3]       = last;

        return DiscViewBuilder.Build(tracks);
    }

    [Test]
    public void OutsideTheDiscAndInTheHubNothingIsDrawn()
    {
        DiscViewArea?[,] pixels = DiscViewText.Pixels(View(SectorStatus.Dumped).Sides[0], 4, SIZE);

        pixels[0, 0].Should().BeNull();
        pixels[SIZE / 2, SIZE / 2].Should().BeNull();
    }

    [Test]
    public void PixelsTwiceAsHighAsWideMakeARoundDisc()
    {
        DiscViewArea?[,] pixels = DiscViewText.Pixels(View(SectorStatus.Dumped).Sides[0], 4, SIZE, SIZE / 2);

        pixels.GetLength(0).Should().Be(SIZE);
        pixels.GetLength(1).Should().Be(SIZE / 2);
        pixels[SIZE / 2, SIZE / 4].Should().BeNull();

        // The edge is as far left as it is up
        pixels[1, SIZE / 4].Should().Be(DiscViewArea.Unformatted);
        pixels[SIZE / 2, 0].Should().Be(DiscViewArea.Unformatted);
    }

    [Test]
    public void TheOutermostRingIsTheLastTrack()
    {
        DiscViewArea?[,] pixels = DiscViewText.Pixels(View(SectorStatus.Dumped).Sides[0], 4, SIZE);

        // Left of the centre, on the edge of the disc: the unformatted track
        pixels[1, SIZE / 2].Should().Be(DiscViewArea.Unformatted);
    }

    [Test]
    public void ABadSectorShowsWhereItIs()
    {
        DiscView         view   = View(SectorStatus.Errored);
        DiscViewArea?[,] pixels = DiscViewText.Pixels(view.Sides[0], view.Rings, SIZE);

        // First sector, from the index to a quarter turn: up and right of the centre, on the first three rings
        bool bad = false;

        for(int y = 0; y < SIZE / 2; y++)
        {
            for(int x = SIZE / 2; x < SIZE; x++)
                bad |= pixels[x, y] == DiscViewArea.Bad;
        }

        bad.Should().BeTrue();

        for(int y = SIZE / 2; y < SIZE; y++)
        {
            for(int x = 0; x < SIZE; x++)
                pixels[x, y].Should().NotBe(DiscViewArea.Bad);
        }
    }

    [Test]
    public void AreaAtGivesTheSpanOrTheBackground()
    {
        DiscViewTrack track = View(SectorStatus.Dumped).Sides[0].Tracks[0];

        DiscViewText.AreaAt(track, 0.0005).Should().Be(DiscViewArea.Gap);
        DiscViewText.AreaAt(track, 0.02).Should().Be(DiscViewArea.Good);
        DiscViewText.AreaAt(View(SectorStatus.Dumped).Sides[0].Tracks[3], 0.5).Should().Be(DiscViewArea.Unformatted);
    }

    [Test]
    public void CaptionNumbersAreTeal()
    {
        List<string> lines = DiscViewText.CaptionMarkup(View(SectorStatus.Errored).Sides[0]);

        lines.Should().Contain(static l => l.Contains("[teal]12[/]"));
        lines.Should().Contain(static l => l.Contains("[teal]1[/]"));

        // Every line is valid markup
        foreach(string line in lines) new Action(() => _ = new Markup(line).Length).Should().NotThrow();
    }

    [Test]
    public void SizeFitsTheWidth()
    {
        DiscView view = View(SectorStatus.Dumped);

        DiscViewText.SizeFor(view, 50).Should().Be(50);
        DiscViewText.SizeFor(view, 500).Should().Be(DiscViewText.MAX_SIZE);
        DiscViewText.SizeFor(view, 5).Should().Be(DiscViewText.MIN_SIZE);
    }

    [Test]
    public void RendersToAConsole()
    {
        StringWriter writer = new();

        IAnsiConsole console = AnsiConsole.Create(new AnsiConsoleSettings
        {
            Out         = new AnsiConsoleOutput(writer),
            Ansi        = AnsiSupport.No,
            ColorSystem = ColorSystemSupport.NoColors
        });

        console.Profile.Width = 80;
        console.Write(DiscViewText.Render(View(SectorStatus.Errored), 80));

        string text = writer.ToString();

        text.Should().Contain("▀");
        text.Should().Contain("12");
    }
}