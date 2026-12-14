// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : DiscViewGeometryTests.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Aaru unit testing.
//
// --[ Description ] ----------------------------------------------------------
//
//     Tests of the geometry of the disc view control.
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

using System;
using System.Linq;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;
using Aaru.Core.Graphics;
using Aaru.Gui.Controls;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Gui;

/// <summary>Hit testing, zoom and pan of the disc view control, which need no window</summary>
[TestFixture]
[Category("Unit")]
public class DiscViewGeometryTests
{
    const double WIDTH  = 800;
    const double HEIGHT = 400;

    static DiscViewSource Track(uint head, ushort track)
    {
        FloppySectorInfo[] sectors = new FloppySectorInfo[9];

        for(int i = 0; i < 9; i++)
        {
            sectors[i] = new FloppySectorInfo
            {
                IdSector      = (ushort)(i + 1),
                IdSizeCode    = 2,
                Length        = 512,
                BitOffset     = (uint)(1000 + i * 11000),
                DataBitOffset = (uint)(1700 + i * 11000),
                Status        = i == 3 ? SectorStatus.Errored : SectorStatus.Dumped
            };
        }

        return new DiscViewSource
        {
            Info = new FloppyTrackInfo
            {
                Head         = head,
                Track        = track,
                Encoding     = FloppyEncoding.Mfm,
                SectorCount  = 9,
                DataRateKbps = 250,
                Rpm          = 300
            },
            Sectors = sectors,
            Cells   = 100000
        };
    }

    static DiscView View(int tracks = 10, uint heads = 2)
    {
        System.Collections.Generic.List<DiscViewSource> sources = [];

        for(uint h = 0; h < heads; h++)
            for(ushort t = 0; t < tracks; t++)
                sources.Add(Track(h, t));

        return DiscViewBuilder.Build(sources);
    }

    /// <summary>Screen position of a ring of a side at an angle, with no zoom</summary>
    static (double x, double y) PointAt(DiscView view, int side, int ring, double fraction)
    {
        double radius = DiscViewGeometry.Radius(WIDTH, HEIGHT, view.Sides.Length);

        (double cx, double cy) = DiscViewGeometry.Centre(WIDTH, HEIGHT, view.Sides.Length, side);

        double r = DiscViewGeometry.RingRadius(ring, view.Rings) * radius;
        double a = fraction * 2 * Math.PI;

        return (cx + r * Math.Sin(a), cy - r * Math.Cos(a));
    }

    [Test]
    public void ARingCentreIsFoundAsItsRingOnItsSide()
    {
        DiscView view = View();

        foreach(int side in new[] { 0, 1 })
        {
            for(int ring = 0; ring < view.Rings; ring++)
            {
                (double x, double y) = PointAt(view, side, ring, 0.3);

                DiscViewHit? hit = DiscViewGeometry.HitTest(view, WIDTH, HEIGHT, DiscViewTransform.Identity, x, y);

                hit.Should().NotBeNull();
                hit!.Value.Side.Should().Be(side);
                hit.Value.Ring.Should().Be(ring);
                hit.Value.Fraction.Should().BeApproximately(0.3, 1e-9);
            }
        }
    }

    [TestCase(0.0, 0.0)]
    [TestCase(0.25, 0.25)]
    [TestCase(0.5, 0.5)]
    [TestCase(0.75, 0.75)]
    [TestCase(0.999, 0.999)]
    public void TheAngleRunsClockwiseFromTheTop(double angle, double expected)
    {
        DiscView view = View();

        (double x, double y) = PointAt(view, 0, 4, angle);

        DiscViewGeometry.HitTest(view, WIDTH, HEIGHT, DiscViewTransform.Identity, x, y)!.Value.Fraction
                        .Should()
                        .BeApproximately(expected, 1e-6);
    }

    [Test]
    public void TheHubTheOutsideAndTheGapBetweenDiscsHitNothing()
    {
        DiscView view = View();

        (double cx, double cy) = DiscViewGeometry.Centre(WIDTH, HEIGHT, 2, 0);

        DiscViewGeometry.HitTest(view, WIDTH, HEIGHT, DiscViewTransform.Identity, cx, cy).Should().BeNull();
        DiscViewGeometry.HitTest(view, WIDTH, HEIGHT, DiscViewTransform.Identity, cx + 190, cy).Should().BeNull();
        DiscViewGeometry.HitTest(view, WIDTH, HEIGHT, DiscViewTransform.Identity, -5, -5).Should().BeNull();
        DiscViewGeometry.HitTest(null, WIDTH, HEIGHT, DiscViewTransform.Identity, cx, cy).Should().BeNull();
    }

    [Test]
    public void ASectorsDataIsFoundBySpan()
    {
        DiscView view = View();

        DiscViewSpan second = view.Sides[0].Tracks[2].Spans.First(static s => s.Sector == 2 &&
                                                                              s.Area == DiscViewArea.Good);

        (double x, double y) = PointAt(view, 0, 2, (second.Start + second.End) / 2);

        DiscViewHit hit = DiscViewGeometry.HitTest(view, WIDTH, HEIGHT, DiscViewTransform.Identity, x, y)!.Value;

        DiscViewSpan found = view.Sides[0].Tracks[hit.Ring].Spans[hit.Span];

        found.Sector.Should().Be(2);
        found.SectorId.Should().Be(2);
        found.Area.Should().Be(DiscViewArea.Good);

        // The fourth sector's CRC failed
        DiscViewSpan fourth = view.Sides[1].Tracks[5].Spans.First(static s => s.Sector == 4 &&
                                                                               s.Area != DiscViewArea.IdField);

        fourth.Area.Should().Be(DiscViewArea.Bad);
    }

    [Test]
    public void AGapBetweenSectorsHasNoSpan()
    {
        DiscView view = View();

        // Cell 500 of 100000, before the first address field
        (double x, double y) = PointAt(view, 0, 1, 0.005);

        DiscViewHit hit = DiscViewGeometry.HitTest(view, WIDTH, HEIGHT, DiscViewTransform.Identity, x, y)!.Value;

        hit.Span.Should().Be(-1);
    }

    [Test]
    public void RingsOfADiskReadOnEveryOtherTrackAreTheirTrackOverTwo()
    {
        DiscView view = DiscViewBuilder.Build([Track(0, 0), Track(0, 2), Track(0, 4)]);

        view.RingStep.Should().Be(2);

        DiscViewGeometry.PhysicalTrack(view, 0).Should().Be(0);
        DiscViewGeometry.PhysicalTrack(view, 2).Should().Be(4);

        (double x, double y) = PointAt(view, 0, 2, 0.5);

        DiscViewGeometry.HitTest(view, WIDTH, HEIGHT, DiscViewTransform.Identity, x, y)!.Value.Ring.Should().Be(2);
    }

    [Test]
    public void ZoomKeepsThePointUnderThePointer()
    {
        DiscViewTransform zoomed = DiscViewTransform.Identity.ZoomAt(4, 300, 120);

        zoomed.Zoom.Should().Be(4);

        (double vx, double vy) = zoomed.ToView(300, 120);

        vx.Should().BeApproximately(300, 1e-9);
        vy.Should().BeApproximately(120, 1e-9);

        // And again about another point
        DiscViewTransform again = zoomed.ZoomAt(2.5, 50, 380);

        again.Zoom.Should().Be(10);

        (double ax, double ay) = zoomed.ToView(50, 380);
        (double bx, double by) = again.ToView(50, 380);

        bx.Should().BeApproximately(ax, 1e-9);
        by.Should().BeApproximately(ay, 1e-9);
    }

    [Test]
    public void ZoomIsLimitedAndZoomingOutBringsTheViewBack()
    {
        DiscViewTransform.Identity.ZoomAt(1e9, 10, 10).Zoom.Should().Be(DiscViewTransform.MAX_ZOOM);

        DiscViewTransform zoomed = DiscViewTransform.Identity.ZoomAt(8, 600, 100).Pan(30, -20);

        DiscViewTransform back = zoomed.ZoomAt(1 / 100.0, 600, 100);

        back.Zoom.Should().Be(1);
        back.OffsetX.Should().Be(0);
        back.OffsetY.Should().Be(0);
    }

    [Test]
    public void PanMovesAZoomedViewButNotTheWholeOne()
    {
        DiscViewTransform.Identity.Pan(50, 50).OffsetX.Should().Be(0);

        DiscViewTransform panned = DiscViewTransform.Identity.ZoomAt(2, 0, 0).Pan(15, -7);

        panned.OffsetX.Should().Be(15);
        panned.OffsetY.Should().Be(-7);
        panned.ToScreen(10, 10).Should().Be((35.0, 13.0));
    }

    [Test]
    public void HitTestingFollowsZoomAndPan()
    {
        DiscView view = View();

        (double px, double py) = PointAt(view, 1, 6, 0.6);

        DiscViewTransform transform = DiscViewTransform.Identity.ZoomAt(5, px, py).Pan(-40, 25);

        // The point of the disc that was under the pointer moved with the pan
        DiscViewHit hit = DiscViewGeometry.HitTest(view, WIDTH, HEIGHT, transform, px - 40, py + 25)!.Value;

        hit.Side.Should().Be(1);
        hit.Ring.Should().Be(6);
        hit.Fraction.Should().BeApproximately(0.6, 1e-6);
    }

    [Test]
    public void TheHoverTextNamesSideTrackSectorAndArea()
    {
        DiscView view = View();

        DiscViewSpan span = view.Sides[1].Tracks[3].Spans.First(static s => s.Sector == 5 &&
                                                                            s.Area == DiscViewArea.Good);

        (double x, double y) = PointAt(view, 1, 3, (span.Start + span.End) / 2);

        DiscViewHit hit = DiscViewGeometry.HitTest(view, WIDTH, HEIGHT, DiscViewTransform.Identity, x, y)!.Value;

        string text = string.Join("\n", DiscViewGeometry.Describe(view, hit));

        text.Should().Contain("1").And.Contain("3").And.Contain("5").And.Contain("512");
        text.Should().Contain(DiscViewCaption.AreaName(DiscViewArea.Good));
    }

    [Test]
    public void TrackDataSaysWhatEachVisualiserHas()
    {
        DiscViewTrackData data = new([(0u, (ushort)1, (byte)0)], [(0u, (ushort)1, (byte)0), (1u, (ushort)1, (byte)0)],
                                     []);

        data.Has(DiscViewTarget.Flux, 0, 1).Should().BeTrue();
        data.Has(DiscViewTarget.Flux, 1, 1).Should().BeFalse();
        data.Has(DiscViewTarget.Bitstream, 1, 1).Should().BeTrue();
        data.Has(DiscViewTarget.Sectors, 0, 1).Should().BeFalse();
        data.AnyFlux.Should().BeTrue();
    }
}