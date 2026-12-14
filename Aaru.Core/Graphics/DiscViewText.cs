// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : DiscViewText.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Core algorithms.
//
// --[ Description ] ----------------------------------------------------------
//
//     Draws the view of a floppy disk as text, with Spectre.Console.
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
using SkiaSharp;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace Aaru.Core.Graphics;

/// <summary>
///     Draws a <see cref="DiscView" /> as text: each side a Spectre.Console canvas, whose pixels are half character
///     cells, with its caption under it, the sides side by side, and a legend of the colours under them all. The rings
///     and colours are those of <see cref="DiscViewPainter" />.
/// </summary>
public static class DiscViewText
{
    /// <summary>Samples taken across each pixel, in each direction, to tell what it shows</summary>
    const int SAMPLES = 3;

    /// <summary>Part of a disc's radius the hub takes, as in the picture</summary>
    const double HUB = 0.22;

    /// <summary>Smallest disc drawn, in pixels</summary>
    public const int MIN_SIZE = 16;

    /// <summary>Largest disc drawn, in pixels</summary>
    public const int MAX_SIZE = 64;

    /// <summary>Colour of an area, the one the picture gives it</summary>
    /// <param name="area">The area</param>
    /// <returns>Its colour</returns>
    public static Color Colour(DiscViewArea area)
    {
        SKColor colour = DiscViewPainter.Color(area);

        return new Color(colour.Red, colour.Green, colour.Blue);
    }

    /// <summary>
    ///     What each pixel of a side's disc shows: a square of pixels, <c>null</c> outside the disc and in its hub. A
    ///     pixel covering a sector that was not read right shows it, so that small faults are not lost; else it shows
    ///     what most of it covers.
    /// </summary>
    /// <param name="side">The side</param>
    /// <param name="rings">Rings of the view</param>
    /// <param name="size">Pixels across the disc</param>
    /// <returns>The pixels, by column and row</returns>
    public static DiscViewArea?[,] Pixels(DiscViewSide side, int rings, int size) =>
        Pixels(side, rings, size, size);

    /// <summary>
    ///     What each pixel of a side's disc shows, for pixels that are not square: the disc fills the width and the
    ///     height, as on a terminal whose cells are twice as high as wide a disc of twice as many columns as rows does
    /// </summary>
    /// <param name="side">The side</param>
    /// <param name="rings">Rings of the view</param>
    /// <param name="width">Pixels across the disc</param>
    /// <param name="height">Pixels down the disc</param>
    /// <returns>The pixels, by column and row, <c>null</c> outside the disc and in its hub</returns>
    public static DiscViewArea?[,] Pixels(DiscViewSide side, int rings, int width, int height)
    {
        DiscViewArea?[,] pixels = new DiscViewArea?[width, height];

        // In units of the disc's width: a pixel is a unit wide and height / width units high
        double radius = width / 2.0;
        double scale  = (double)width / height;
        double hub    = radius * HUB;
        double ring   = (radius - hub) / Math.Max(1, rings);
        int[]  counts = new int[Enum.GetValues<DiscViewArea>().Length];

        for(int y = 0; y < height; y++)
        {
            for(int x = 0; x < width; x++)
            {
                Array.Clear(counts);
                int  samples = 0;
                bool fault   = false;

                for(int sy = 0; sy < SAMPLES; sy++)
                {
                    for(int sx = 0; sx < SAMPLES; sx++)
                    {
                        double dx       = x + (sx + 0.5) / SAMPLES - radius;
                        double dy       = (y + (sy + 0.5) / SAMPLES) * scale - radius;
                        double distance = Math.Sqrt(dx * dx + dy * dy);

                        if(distance < hub || distance >= radius) continue;

                        int track = Math.Min((int)((distance - hub) / ring), side.Tracks.Length - 1);

                        if(track < 0) continue;

                        // Clockwise from the top
                        double angle = Math.Atan2(dx, -dy) / (2 * Math.PI);

                        if(angle < 0) angle += 1;

                        DiscViewArea area = AreaAt(side.Tracks[track], angle);

                        counts[(int)area]++;
                        samples++;

                        if(area is DiscViewArea.Bad or DiscViewArea.Weak or DiscViewArea.NotFound) fault = true;
                    }
                }

                if(samples * 2 < SAMPLES * SAMPLES) continue;

                if(fault)
                {
                    // The worst fault it covers
                    pixels[x, y] = counts[(int)DiscViewArea.Bad]      > 0 ? DiscViewArea.Bad :
                                   counts[(int)DiscViewArea.NotFound] > 0 ? DiscViewArea.NotFound : DiscViewArea.Weak;

                    continue;
                }

                int most = 0;

                for(int a = 1; a < counts.Length; a++)
                    if(counts[a] > counts[most])
                        most = a;

                pixels[x, y] = (DiscViewArea)most;
            }
        }

        return pixels;
    }

    /// <summary>Levels the flux density is shown in, so that few colours, and few brushes, are needed</summary>
    const int DENSITY_LEVELS = 16;

    /// <summary>Squares in the density scale of the legend</summary>
    const int SCALE_SQUARES = 8;

    /// <summary>
    ///     What colour each pixel of a side's disc is: those of <see cref="Pixels(DiscViewSide,int,int,int)" /> in a
    ///     view of sectors; in a view of flux, a recorded track shows its density averaged over the pixel, in
    ///     <see cref="DENSITY_LEVELS" /> levels, and other tracks their background
    /// </summary>
    /// <param name="view">The view</param>
    /// <param name="side">The side, of the view</param>
    /// <param name="width">Pixels across the disc</param>
    /// <param name="height">Pixels down the disc</param>
    /// <returns>The colours, by column and row, <c>null</c> outside the disc and in its hub</returns>
    public static SKColor?[,] Colours(DiscView view, DiscViewSide side, int width, int height)
    {
        SKColor?[,] colours = new SKColor?[width, height];

        if(view.Kind != DiscViewKind.Flux)
        {
            DiscViewArea?[,] pixels = Pixels(side, view.Rings, width, height);

            for(int y = 0; y < height; y++)
            {
                for(int x = 0; x < width; x++)
                    if(pixels[x, y] is { } area)
                        colours[x, y] = DiscViewPainter.Color(area);
            }

            return colours;
        }

        double radius = width / 2.0;
        double scale  = (double)width / height;
        double hub    = radius * HUB;
        double ring   = (radius - hub) / Math.Max(1, view.Rings);
        int[]  counts = new int[Enum.GetValues<DiscViewArea>().Length];

        for(int y = 0; y < height; y++)
        {
            for(int x = 0; x < width; x++)
            {
                Array.Clear(counts);
                int    samples = 0;
                int    dense   = 0;
                double sum     = 0;

                for(int sy = 0; sy < SAMPLES; sy++)
                {
                    for(int sx = 0; sx < SAMPLES; sx++)
                    {
                        double dx       = x + (sx + 0.5) / SAMPLES - radius;
                        double dy       = (y + (sy + 0.5) / SAMPLES) * scale - radius;
                        double distance = Math.Sqrt(dx * dx + dy * dy);

                        if(distance < hub || distance >= radius) continue;

                        int track = Math.Min((int)((distance - hub) / ring), side.Tracks.Length - 1);

                        if(track < 0) continue;

                        samples++;

                        if(side.Tracks[track].Density is { Length: > 0 } density)
                        {
                            // Clockwise from the top
                            double angle = Math.Atan2(dx, -dy) / (2 * Math.PI);

                            if(angle < 0) angle += 1;

                            sum += density[Math.Min((int)(angle * density.Length), density.Length - 1)];
                            dense++;

                            continue;
                        }

                        counts[(int)side.Tracks[track].Background]++;
                    }
                }

                if(samples * 2 < SAMPLES * SAMPLES) continue;

                int most = 0;

                for(int a = 1; a < counts.Length; a++)
                    if(counts[a] > counts[most])
                        most = a;

                if(dense >= counts[most])
                {
                    double level = Math.Round(sum / dense * (DENSITY_LEVELS - 1)) / (DENSITY_LEVELS - 1);
                    colours[x, y] = DiscViewPainter.DensityColor(level);
                }
                else
                    colours[x, y] = DiscViewPainter.Color((DiscViewArea)most);
            }
        }

        return colours;
    }

    /// <summary>
    ///     What a track shows at a fraction of the revolution: the last part drawn there, else its background
    /// </summary>
    /// <param name="track">The track</param>
    /// <param name="angle">Fraction of the revolution from the index</param>
    /// <returns>The area</returns>
    public static DiscViewArea AreaAt(DiscViewTrack track, double angle)
    {
        DiscViewArea area = track.Background;

        if(track.Spans is null) return area;

        foreach(DiscViewSpan span in track.Spans)
            if(angle >= span.Start && angle < span.End)
                area = span.Area;

        return area;
    }

    /// <summary>A side's disc as a canvas</summary>
    /// <param name="view">The view</param>
    /// <param name="side">The side, of the view</param>
    /// <param name="size">Pixels across the disc: as many columns, and half as many rows</param>
    /// <returns>The canvas</returns>
    public static Canvas Canvas(DiscView view, DiscViewSide side, int size)
    {
        SKColor?[,] pixels = Colours(view, side, size, size);

        Canvas canvas = new(size, size)
        {
            Scale = false
        };

        for(int y = 0; y < size; y++)
        {
            for(int x = 0; x < size; x++)
                if(pixels[x, y] is { } colour)
                    canvas.SetPixel(x, y, new Color(colour.Red, colour.Green, colour.Blue));
        }

        return canvas;
    }

    /// <summary>The caption of a side, a line of markup each, its numbers in teal</summary>
    /// <param name="side">The side</param>
    /// <param name="kind">What the view the side is of shows</param>
    /// <returns>The lines</returns>
    public static List<string> CaptionMarkup(DiscViewSide side, DiscViewKind kind = DiscViewKind.Sectors) =>
        DiscViewCaption.Parts(side, kind)
                       .Select(static p => string.Format(Markup.Escape(p.format),
                                                         p.arguments.Select(static a => a is string text
                                                                                ? Markup.Escape(text)
                                                                                : $"[teal]{a}[/]")
                                                          .ToArray<object>()))
                       .ToList();

    /// <summary>
    ///     The legend, as markup: a swatch of each colour and its name; of a view of flux, the density scale from low
    ///     to high, and the colours of the tracks with no density
    /// </summary>
    /// <param name="kind">What the view shows</param>
    /// <returns>The legend</returns>
    public static string LegendMarkup(DiscViewKind kind = DiscViewKind.Sectors)
    {
        if(kind != DiscViewKind.Flux)
            return string.Join("  ", Enum.GetValues<DiscViewArea>().Select(static a => Swatch(a)));

        string scale = string.Concat(Enumerable.Range(0, SCALE_SQUARES).Select(static i => DensitySquare(i)));
        string name  = Markup.Escape(Localization.Core.Disc_view_flux_density);
        string low   = Markup.Escape(Localization.Core.Disc_view_density_low);
        string high  = Markup.Escape(Localization.Core.Disc_view_density_high);

        return $"{name}: {low} {scale} {high}  {Swatch(DiscViewArea.Unformatted)}  {Swatch(DiscViewArea.NotDumped)}";
    }

    /// <summary>A square of the density scale of the legend, as markup</summary>
    static string DensitySquare(int square)
    {
        SKColor colour = DiscViewPainter.DensityColor(square / (SCALE_SQUARES - 1.0));

        return $"[{new Color(colour.Red, colour.Green, colour.Blue).ToMarkup()}]█[/]";
    }

    /// <summary>A swatch of an area's colour and its name, as markup</summary>
    static string Swatch(DiscViewArea area)
    {
        return $"[{Colour(area).ToMarkup()}]██[/] {Markup.Escape(DiscViewCaption.AreaName(area))}";
    }

    /// <summary>Size of the discs that fits a width, in pixels</summary>
    /// <param name="view">The view</param>
    /// <param name="width">Columns there are</param>
    /// <returns>Pixels across each disc</returns>
    public static int SizeFor(DiscView view, int width)
    {
        int sides = Math.Max(1, view.Sides.Length);

        // Two columns between discs
        int size = (width - 2 * (sides - 1)) / sides;

        return Math.Clamp(size, MIN_SIZE, MAX_SIZE);
    }

    /// <summary>The whole view: the discs side by side, each with its caption, and the legend under them</summary>
    /// <param name="view">The view</param>
    /// <param name="width">Columns there are</param>
    /// <returns>What to write</returns>
    public static IRenderable Render(DiscView view, int width)
    {
        int size = SizeFor(view, width);

        List<IRenderable> discs = [];

        foreach(DiscViewSide side in view.Sides)
        {
            List<IRenderable> rows = [Canvas(view, side, size)];

            rows.AddRange(CaptionMarkup(side, view.Kind).Select(static l => new Markup(l).Centered()));

            discs.Add(new Rows(rows));
        }

        Grid grid = new();

        for(int s = 0; s < view.Sides.Length; s++)
        {
            grid.AddColumn(new GridColumn
            {
                Width = size
            }.PadRight(2));
        }

        grid.AddRow(discs.ToArray());

        return new Rows(grid, new Markup(LegendMarkup(view.Kind)));
    }
}