// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : DiscViewGeometry.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : GUI custom controls.
//
// --[ Description ] ----------------------------------------------------------
//
//     Geometry, hit testing and hover text of the disc view control.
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
using System.Collections.Generic;
using System.Linq;
using Aaru.Core.Graphics;
using Aaru.Gui.Localization;

namespace Aaru.Gui.Controls;

/// <summary>What a track of a disc view can be opened in</summary>
public enum DiscViewTarget : byte
{
    /// <summary>The flux visualiser</summary>
    Flux = 0,
    /// <summary>The bitstream visualiser</summary>
    Bitstream = 1,
    /// <summary>The sector visualiser</summary>
    Sectors = 2
}

/// <summary>What is under a point of a disc view</summary>
public readonly struct DiscViewHit
{
    /// <summary>Index of the side in the view's sides</summary>
    public int Side { get; init; }

    /// <summary>Ring, counted from the hub</summary>
    public int Ring { get; init; }

    /// <summary>Angle from the index, clockwise, as a fraction of the revolution from 0 up to 1</summary>
    public double Fraction { get; init; }

    /// <summary>Index of the span of the ring's track under the point, last one drawn first, -1 if none</summary>
    public int Span { get; init; }
}

/// <summary>
///     Zoom and pan of a disc view: a point of the view drawn at zoom 1 with no pan is at <c>point * Zoom + Offset</c>
///     on the screen
/// </summary>
public readonly struct DiscViewTransform
{
    /// <summary>Greatest zoom: a ring is some hundreds of pixels wide, and a cell of a track is visible</summary>
    public const double MAX_ZOOM = 400;

    /// <summary>The whole view, as it is drawn at first</summary>
    public static DiscViewTransform Identity => new(1, 0, 0);

    /// <summary>Creates a transform</summary>
    /// <param name="zoom">Zoom, 1 or more</param>
    /// <param name="offsetX">Where the view's origin goes horizontally</param>
    /// <param name="offsetY">Where the view's origin goes vertically</param>
    public DiscViewTransform(double zoom, double offsetX, double offsetY)
    {
        Zoom    = Math.Clamp(zoom, 1, MAX_ZOOM);
        OffsetX = offsetX;
        OffsetY = offsetY;
    }

    /// <summary>Zoom: 1 shows the whole view</summary>
    public double Zoom { get; }

    /// <summary>Where the view's origin goes horizontally, in pixels</summary>
    public double OffsetX { get; }

    /// <summary>Where the view's origin goes vertically, in pixels</summary>
    public double OffsetY { get; }

    /// <summary>The point of the view that is at a point of the screen</summary>
    /// <param name="x">Horizontal position on the screen</param>
    /// <param name="y">Vertical position on the screen</param>
    /// <returns>The position in the view as drawn at zoom 1</returns>
    public (double x, double y) ToView(double x, double y) => ((x - OffsetX) / Zoom, (y - OffsetY) / Zoom);

    /// <summary>The point of the screen a point of the view is at</summary>
    /// <param name="x">Horizontal position in the view as drawn at zoom 1</param>
    /// <param name="y">Vertical position in the view as drawn at zoom 1</param>
    /// <returns>The position on the screen</returns>
    public (double x, double y) ToScreen(double x, double y) => (x * Zoom + OffsetX, y * Zoom + OffsetY);

    /// <summary>Zooms by a factor keeping the point of the view under a point of the screen where it is</summary>
    /// <param name="factor">Factor, more than 1 zooms in</param>
    /// <param name="x">Horizontal position on the screen to zoom about</param>
    /// <param name="y">Vertical position on the screen to zoom about</param>
    /// <returns>The new transform; with a zoom of 1 the view is back in place</returns>
    public DiscViewTransform ZoomAt(double factor, double x, double y)
    {
        double zoom = Math.Clamp(Zoom * factor, 1, MAX_ZOOM);

        if(zoom <= 1) return Identity;

        double applied = zoom / Zoom;

        return new DiscViewTransform(zoom, x - (x - OffsetX) * applied, y - (y - OffsetY) * applied);
    }

    /// <summary>Moves the view</summary>
    /// <param name="dx">Pixels to the right</param>
    /// <param name="dy">Pixels down</param>
    /// <returns>The new transform; when the whole view is shown it does not move</returns>
    public DiscViewTransform Pan(double dx, double dy) =>
        Zoom <= 1 ? this : new DiscViewTransform(Zoom, OffsetX + dx, OffsetY + dy);
}

/// <summary>Where the discs of a view are, what is under a point, and what to say of it</summary>
public static class DiscViewGeometry
{
    /// <summary>Part of a disc's radius the hub takes</summary>
    public const double HUB = 0.22;

    /// <summary>Part of the disc's radius its rings may reach: what is left is the room for the index mark</summary>
    public const double DISC = 0.92;

    /// <summary>Radius of a disc as drawn at zoom 1, in pixels, for an area of a size</summary>
    /// <param name="width">Width of the area</param>
    /// <param name="height">Height of the area</param>
    /// <param name="sides">Discs in the view</param>
    /// <returns>The radius of the discs' outermost ring</returns>
    public static double Radius(double width, double height, int sides) =>
        Math.Max(1, Math.Min(width / Math.Max(1, sides), height) / 2 * DISC);

    /// <summary>Centre of a disc as drawn at zoom 1, in pixels, for an area of a size</summary>
    /// <param name="width">Width of the area</param>
    /// <param name="height">Height of the area</param>
    /// <param name="sides">Discs in the view</param>
    /// <param name="side">Index of the disc</param>
    /// <returns>The centre</returns>
    public static (double x, double y) Centre(double width, double height, int sides, int side) =>
        (width / Math.Max(1, sides) * (side + 0.5), height / 2);

    /// <summary>Distance between the centres of two rings, as a part of the disc's radius</summary>
    /// <param name="rings">Rings of the view</param>
    /// <returns>The pitch</returns>
    public static double RingPitch(int rings) => (1 - HUB) / Math.Max(1, rings);

    /// <summary>Radius of the middle of a ring, as a part of the disc's radius</summary>
    /// <param name="ring">The ring, from 0 at the hub</param>
    /// <param name="rings">Rings of the view</param>
    /// <returns>The radius</returns>
    public static double RingRadius(int ring, int rings) => HUB + (ring + 0.5) * RingPitch(rings);

    /// <summary>The disc, ring, angle and span under a point of the screen</summary>
    /// <param name="view">The view</param>
    /// <param name="width">Width of the area the view is drawn in</param>
    /// <param name="height">Height of the area the view is drawn in</param>
    /// <param name="transform">Zoom and pan</param>
    /// <param name="x">Horizontal position on the screen</param>
    /// <param name="y">Vertical position on the screen</param>
    /// <returns>What is there, <c>null</c> if the point is not on a ring</returns>
    public static DiscViewHit? HitTest(DiscView view, double width, double height, DiscViewTransform transform,
                                       double x, double y)
    {
        if(view is null || view.Sides.Length == 0 || view.Rings <= 0) return null;

        (double vx, double vy) = transform.ToView(x, y);

        int    sides  = view.Sides.Length;
        double radius = Radius(width, height, sides);

        for(int s = 0; s < sides; s++)
        {
            (double cx, double cy) = Centre(width, height, sides, s);

            double dx       = vx - cx;
            double dy       = vy - cy;
            double distance = Math.Sqrt(dx * dx + dy * dy) / radius;

            if(distance < HUB || distance >= 1) continue;

            int ring = Math.Min(view.Rings - 1, (int)((distance - HUB) / RingPitch(view.Rings)));

            double angle    = Math.Atan2(dx, -dy);
            double fraction = (angle < 0 ? angle + 2 * Math.PI : angle) / (2 * Math.PI);

            if(fraction >= 1) fraction = 0;

            return new DiscViewHit
            {
                Side     = s,
                Ring     = ring,
                Fraction = fraction,
                Span     = SpanAt(view.Sides[s], ring, fraction)
            };
        }

        return null;
    }

    /// <summary>The span of a ring that covers an angle, the one drawn last if several do</summary>
    /// <param name="side">The side</param>
    /// <param name="ring">The ring</param>
    /// <param name="fraction">Angle from the index as a fraction of the revolution</param>
    /// <returns>Its index in the track's spans, -1 if none covers it</returns>
    public static int SpanAt(DiscViewSide side, int ring, double fraction)
    {
        if(side.Tracks is null || ring < 0 || ring >= side.Tracks.Length) return -1;

        List<DiscViewSpan> spans = side.Tracks[ring].Spans;

        if(spans is null) return -1;

        for(int i = spans.Count - 1; i >= 0; i--)
        {
            if(fraction >= spans[i].Start && fraction < spans[i].End) return i;
        }

        return -1;
    }

    /// <summary>The physical track a ring stands for</summary>
    /// <param name="view">The view</param>
    /// <param name="ring">The ring</param>
    /// <returns>The track</returns>
    public static ushort PhysicalTrack(DiscView view, int ring) => (ushort)(ring * Math.Max(1, view.RingStep));

    /// <summary>The flux density, from 0 to 1, of the ring at an angle in a view of flux</summary>
    /// <param name="view">The view of flux</param>
    /// <param name="side">Index of the side</param>
    /// <param name="ring">The ring</param>
    /// <param name="fraction">Angle from the index as a fraction of the revolution</param>
    /// <returns>The density, <c>null</c> if the track has none</returns>
    public static double? DensityAt(DiscView view, int side, int ring, double fraction)
    {
        if(view is null || side >= view.Sides.Length || ring >= view.Sides[side].Tracks.Length) return null;

        float[] density = view.Sides[side].Tracks[ring].Density;

        if(density is not { Length: > 0 }) return null;

        return density[Math.Min(density.Length - 1, (int)(fraction * density.Length))];
    }

    /// <summary>What the view says of the point under a pointer, a line each</summary>
    /// <param name="view">The view the point is on</param>
    /// <param name="hit">What is there</param>
    /// <param name="density">View of flux of the same image to read the flux density from, or <c>null</c></param>
    /// <returns>The lines: side and track, area, sector, its ID and size, the place in the revolution</returns>
    public static List<string> Describe(DiscView view, DiscViewHit hit, DiscView density = null)
    {
        DiscViewSide  side  = view.Sides[hit.Side];
        DiscViewTrack track = side.Tracks[hit.Ring];

        List<string> lines =
        [
            string.Format(GUIDiscView.Hover_Side_0_track_1, side.Head, PhysicalTrack(view, hit.Ring))
        ];

        DiscViewArea area = track.Background;

        if(hit.Span >= 0)
        {
            DiscViewSpan span = track.Spans[hit.Span];
            area = span.Area;

            lines.Add(DiscViewCaption.AreaName(area));

            if(span.Sector > 0)
                lines.Add(string.Format(GUIDiscView.Hover_Sector_0, span.SectorId));
            else if(span.Sector < 0)
                lines.Add(GUIDiscView.Hover_Sector_missing);

            if(span.Length > 0 && span.Area != DiscViewArea.IdField)
                lines.Add(string.Format(GUIDiscView.Hover_Bytes_0, span.Length));
        }
        else
            lines.Add(DiscViewCaption.AreaName(area));

        double? flux = DensityAt(track.Density is null ? density : view, hit.Side, hit.Ring, hit.Fraction);

        if(flux is { } value) lines.Add(string.Format(GUIDiscView.Hover_Flux_density_0, value * 100));

        lines.Add(string.Format(GUIDiscView.Hover_Position_0, hit.Fraction * 100));

        return lines;
    }
}