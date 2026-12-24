// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : DiscViewPainter.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Core algorithms.
//
// --[ Description ] ----------------------------------------------------------
//
//     Draws the view of a floppy disk as a PNG.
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
using System.IO;
using System.Linq;
using SkiaSharp;

namespace Aaru.Core.Graphics;

/// <summary>
///     Draws a <see cref="DiscView" /> as a picture: a disc per side, side by side, with its caption under it and a
///     legend of the colours under them all. Track 0 is the innermost ring, and the index is at the top, the rings
///     turning clockwise from it.
/// </summary>
public static class DiscViewPainter
{
    /// <summary>Smallest disc drawn, in pixels</summary>
    const int MIN_DISC = 128;

    /// <summary>Part of a disc's radius the hub takes</summary>
    const float HUB = 0.22f;

    /// <summary>Part of a ring its track takes when the rings are wide enough to be told apart</summary>
    const float RING_FILL = 0.7f;

    /// <summary>Least width of the dark line between two rings, in pixels, when the rings are wide enough</summary>
    const float RING_GAP = 1.5f;

    static readonly SKColor _background = SKColors.White;
    static readonly SKColor _ink        = new(0x20, 0x20, 0x20);
    static readonly SKColor _medium     = new(0x05, 0x05, 0x05);

    /// <summary>Colour of each area of a track</summary>
    /// <param name="area">The area</param>
    /// <returns>Its colour</returns>
    public static SKColor Color(DiscViewArea area) => area switch
    {
        DiscViewArea.Gap         => new SKColor(0x50, 0x50, 0x58),
        DiscViewArea.IdField     => new SKColor(0x30, 0x70, 0xFF),
        DiscViewArea.Good        => new SKColor(0x20, 0xC0, 0x30),
        DiscViewArea.Recovered   => new SKColor(0x00, 0xC8, 0xC8),
        DiscViewArea.Weak        => new SKColor(0xFF, 0xA0, 0x00),
        DiscViewArea.Bad         => new SKColor(0xE0, 0x20, 0x20),
        DiscViewArea.NotFound    => new SKColor(0xB0, 0x30, 0xD0),
        DiscViewArea.Unformatted => new SKColor(0x8A, 0x73, 0x50),
        _                        => new SKColor(0xD8, 0xD8, 0xD8)
    };

    /// <summary>
    ///     Stops of the scale of flux density, low to high, evenly spaced: viridis from a fifth of its way,
    ///     perceptually even and bright enough at its low end to be seen on a dark background
    /// </summary>
    static readonly SKColor[] _density =
    [
        new(0x41, 0x44, 0x87), new(0x2A, 0x78, 0x8E), new(0x22, 0xA8, 0x84), new(0x7A, 0xD1, 0x51),
        new(0xFD, 0xE7, 0x25)
    ];

    /// <summary>Areas the legend of a view of flux shows besides the density scale</summary>
    static readonly DiscViewArea[] _fluxAreas = [DiscViewArea.Unformatted, DiscViewArea.NotDumped];

    /// <summary>Colour of a flux density on the scale</summary>
    /// <param name="density">The density, from 0, the lowest of the view, to 1, the highest</param>
    /// <returns>Its colour</returns>
    public static SKColor DensityColor(double density)
    {
        double position = Math.Clamp(density, 0, 1) * (_density.Length - 1);
        int    stop     = Math.Min((int)position, _density.Length - 2);
        double part     = position - stop;
        SKColor from    = _density[stop];
        SKColor to      = _density[stop + 1];

        return new SKColor((byte)Math.Round(from.Red   + (to.Red   - from.Red)   * part),
                           (byte)Math.Round(from.Green + (to.Green - from.Green) * part),
                           (byte)Math.Round(from.Blue  + (to.Blue  - from.Blue)  * part));
    }

    /// <summary>Width of the picture of each side as a share of its height: 8:9, so two sides are 16:9</summary>
    const double SIDE_ASPECT = 8 / 9d;

    /// <summary>
    ///     Draws the view in a picture of a height and a width of 8:9 of it for each side: 1920x1080 for the two sides
    ///     of a disk with a height of 1080, half of it for one
    /// </summary>
    /// <param name="view">The view</param>
    /// <param name="height">Height of the picture, in pixels</param>
    /// <returns>The picture</returns>
    public static SKBitmap Paint(DiscView view, int height)
    {
        Size(view, height, out int width, out height);

        SKBitmap bitmap = new(width, height);

        using SKCanvas canvas = new(bitmap);
        Draw(canvas, view, width, height);

        return bitmap;
    }

    /// <summary>Size of the picture of a view for a height</summary>
    static void Size(DiscView view, int height, out int width, out int adjusted)
    {
        int sides = Math.Max(1, view.Sides.Length);
        adjusted = Math.Max(MIN_DISC, height);
        width    = (int)Math.Round(adjusted * SIDE_ASPECT * sides);
    }

    /// <summary>Draws the view as an SVG into a stream</summary>
    /// <param name="view">The view</param>
    /// <param name="height">Height of the picture, in pixels; its width is 8:9 of it for each side</param>
    /// <param name="stream">The stream</param>
    public static void WriteSvg(DiscView view, int height, Stream stream)
    {
        Size(view, height, out int width, out height);

        using(SKCanvas canvas = SKSvgCanvas.Create(new SKRect(0, 0, width, height), stream))
            Draw(canvas, view, width, height);

        stream.Flush();
    }

    /// <summary>Draws the view as an SVG file</summary>
    /// <param name="view">The view</param>
    /// <param name="height">Height of the picture, in pixels; its width is 8:9 of it for each side</param>
    /// <param name="path">Path of the file</param>
    public static void WriteSvg(DiscView view, int height, string path)
    {
        using FileStream fs = new(path, FileMode.Create);
        WriteSvg(view, height, fs);
    }

    /// <summary>Draws the view on a canvas of a size</summary>
    static void Draw(SKCanvas canvas, DiscView view, int width, int height)
    {
        int sides = Math.Max(1, view.Sides.Length);

        float fontSize = Math.Max(11, height / 40f);
        float line     = fontSize * 1.35f;

        using SKFont font = new(SKTypeface.Default, fontSize);

        List<string>[] captions = view.Sides.Select(s => DiscViewCaption.Lines(s, view.Kind)).ToArray();
        int            lines    = captions.Length > 0 ? captions.Max(static c => c.Count) : 0;

        // The legend, wrapped to the picture's width; the density scale, if any, is the first entry
        List<List<DiscViewArea?>> legend = Legend(font, width, fontSize, view.Kind);

        // The discs take what the text below them leaves, side by side
        float text = line * (lines + legend.Count) + line;
        int   disc = Math.Max(MIN_DISC, (int)Math.Min(width / sides, height - text));

        // All of it centred in the picture
        float left0 = (width - disc * sides) / 2f;
        float top0  = Math.Max(0, (height - disc - text) / 2f);

        canvas.Clear(_background);

        using SKPaint ink = new();
        ink.IsAntialias = true;
        ink.Color       = _ink;

        for(int s = 0; s < view.Sides.Length; s++)
        {
            float x = left0 + s * disc;

            DrawDisc(canvas, view.Sides[s], view.Rings, x + disc / 2f, top0 + disc / 2f, disc / 2f * 0.92f);

            for(int l = 0; l < captions[s].Count; l++)
            {
                canvas.DrawText(captions[s][l], x + disc / 2f, top0 + disc + line * (l + 1) - (line - fontSize),
                                SKTextAlign.Center, font, ink);
            }
        }

        float top = top0 + disc + line * lines + line * 0.5f;

        using SKPaint swatch = new();

        for(int row = 0; row < legend.Count; row++)
        {
            float rowWidth = legend[row].Sum(a => LegendWidth(font, a, fontSize));
            float left     = (width - rowWidth) / 2;
            float y        = top + line * row;

            foreach(DiscViewArea? entry in legend[row])
            {
                if(entry is not { } area)
                {
                    DrawScale(canvas, font, ink, left, y + (line - fontSize) / 2, fontSize);
                    left += LegendWidth(font, null, fontSize);

                    continue;
                }

                swatch.Color = Color(area);
                canvas.DrawRect(left, y + (line - fontSize) / 2, fontSize, fontSize, swatch);

                canvas.DrawText(DiscViewCaption.AreaName(area), left + fontSize * 1.4f, y + fontSize,
                                SKTextAlign.Left, font, ink);

                left += LegendWidth(font, area, fontSize);
            }
        }

    }

    /// <summary>Draws the view as a PNG file</summary>
    /// <param name="view">The view</param>
    /// <param name="height">Height of the picture, in pixels; its width is 8:9 of it for each side</param>
    /// <param name="path">Path of the file</param>
    public static void WriteTo(DiscView view, int height, string path)
    {
        using FileStream fs = new(path, FileMode.Create);
        WriteTo(view, height, fs);
    }

    /// <summary>Draws the view as a PNG into a stream</summary>
    /// <param name="view">The view</param>
    /// <param name="height">Height of the picture, in pixels; its width is 16:9 of it</param>
    /// <param name="stream">The stream</param>
    public static void WriteTo(DiscView view, int height, Stream stream)
    {
        using SKBitmap bitmap = Paint(view, height);
        using SKImage  image  = SKImage.FromBitmap(bitmap);
        using SKData   data   = image.Encode(SKEncodedImageFormat.Png, 100);
        data.SaveTo(stream);
    }

    /// <summary>Draws the rings of a side</summary>
    static void DrawDisc(SKCanvas canvas, DiscViewSide side, int rings, float cx, float cy, float radius)
    {
        using SKPaint paint = new();
        paint.IsAntialias = true;

        float hub = radius * HUB;

        paint.Color = _medium;
        canvas.DrawCircle(cx, cy, radius, paint);

        paint.Color = _background;
        canvas.DrawCircle(cx, cy, hub * 0.6f, paint);

        float ring  = (radius - hub) / Math.Max(1, rings);
        float width = ring >= 3 ? Math.Min(ring * RING_FILL, ring - RING_GAP) : ring;

        paint.Style       = SKPaintStyle.Stroke;
        paint.StrokeWidth = width;

        foreach(DiscViewTrack track in side.Tracks)
        {
            float  middle = hub + (track.Track + 0.5f) * ring;
            SKRect oval   = new(cx - middle, cy - middle, cx + middle, cy + middle);

            paint.Color = Color(track.Background);
            canvas.DrawCircle(cx, cy, middle, paint);

            if(track.Density is { Length: > 0 } density)
            {
                DrawDensity(canvas, paint, oval, density);

                continue;
            }

            foreach(DiscViewSpan span in track.Spans)
            {
                paint.Color = Color(span.Area);

                // Skia's angles run clockwise from 3 o'clock: the index is at 12
                canvas.DrawArc(oval, (float)(span.Start * 360 - 90), (float)((span.End - span.Start) * 360), false,
                               paint);
            }
        }

        // The index, a mark above the outermost ring pointing at it
        float mark = Math.Max(4, radius * 0.035f);

        using SKPathBuilder builder = new();
        builder.MoveTo(cx - mark / 2, cy - radius - mark);
        builder.LineTo(cx + mark / 2, cy - radius - mark);
        builder.LineTo(cx, cy - radius);
        builder.Close();

        using SKPath triangle = builder.Detach();

        paint.Style = SKPaintStyle.Fill;
        paint.Color = Color(DiscViewArea.Bad);
        canvas.DrawPath(triangle, paint);
    }

    /// <summary>
    ///     Draws the flux density of a track along its ring: a run of bins of the same colour as one arc
    /// </summary>
    static void DrawDensity(SKCanvas canvas, SKPaint paint, SKRect oval, float[] density)
    {
        int bins  = density.Length;
        int start = 0;

        while(start < bins)
        {
            SKColor colour = DensityColor(density[start]);
            int     end    = start + 1;

            while(end < bins && DensityColor(density[end]) == colour) end++;

            paint.Color = colour;

            // Skia's angles run clockwise from 3 o'clock: the index is at 12
            canvas.DrawArc(oval, start * 360f / bins - 90, (end - start) * 360f / bins, false, paint);

            start = end;
        }
    }

    /// <summary>Width of the bar of the density scale in the legend, in font sizes</summary>
    const float SCALE_BAR = 6;

    /// <summary>What the density scale of the legend says before its bar: its name and its low end</summary>
    static string ScaleLow => $"{Localization.Core.Disc_view_flux_density}: {Localization.Core.Disc_view_density_low}";

    /// <summary>Draws the density scale of the legend: its name, low, a bar from low to high, and high</summary>
    static void DrawScale(SKCanvas canvas, SKFont font, SKPaint ink, float left, float top, float fontSize)
    {
        string low = ScaleLow;

        canvas.DrawText(low, left, top + fontSize * 0.85f, SKTextAlign.Left, font, ink);
        left += font.MeasureText(low) + fontSize * 0.5f;

        float bar = fontSize * SCALE_BAR;

        using SKPaint paint = new();

        for(int x = 0; x < (int)Math.Ceiling(bar); x++)
        {
            paint.Color = DensityColor(x / bar);
            canvas.DrawRect(left + x, top, 1.5f, fontSize, paint);
        }

        left += bar + fontSize * 0.5f;

        canvas.DrawText(Localization.Core.Disc_view_density_high, left, top + fontSize * 0.85f, SKTextAlign.Left,
                        font, ink);
    }

    /// <summary>
    ///     Width an entry of the legend takes: swatch, name and the space after it; the density scale, if
    ///     <c>null</c>
    /// </summary>
    static float LegendWidth(SKFont font, DiscViewArea? area, float fontSize)
    {
        if(area is { } known)
            return fontSize * 1.4f + font.MeasureText(DiscViewCaption.AreaName(known)) + fontSize * 1.5f;

        return font.MeasureText(ScaleLow) + fontSize * (SCALE_BAR + 1) +
               font.MeasureText(Localization.Core.Disc_view_density_high) + fontSize * 1.5f;
    }

    /// <summary>
    ///     The entries of the legend, in rows that fit the width: the areas, or for a view of flux the density scale,
    ///     as <c>null</c>, and the areas its tracks may have besides
    /// </summary>
    static List<List<DiscViewArea?>> Legend(SKFont font, int width, float fontSize, DiscViewKind kind)
    {
        List<List<DiscViewArea?>> rows    = [[]];
        float                     current = 0;

        IEnumerable<DiscViewArea?> entries = kind == DiscViewKind.Flux
                                                 ? _fluxAreas.Select(static a => (DiscViewArea?)a).Prepend(null)
                                                 : Enum.GetValues<DiscViewArea>().Select(static a => (DiscViewArea?)a);

        foreach(DiscViewArea? area in entries)
        {
            float entry = LegendWidth(font, area, fontSize);

            if(current + entry > width && rows[^1].Count > 0)
            {
                rows.Add([]);
                current = 0;
            }

            rows[^1].Add(area);
            current += entry;
        }

        return rows;
    }
}