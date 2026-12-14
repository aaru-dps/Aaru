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
    const float RING_FILL = 0.85f;

    static readonly SKColor _background = SKColors.White;
    static readonly SKColor _ink        = new(0x20, 0x20, 0x20);
    static readonly SKColor _medium     = new(0x18, 0x18, 0x18);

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

    /// <summary>Draws the view</summary>
    /// <param name="view">The view</param>
    /// <param name="size">Width of the picture, in pixels; its height follows from it</param>
    /// <returns>The picture</returns>
    public static SKBitmap Paint(DiscView view, int size)
    {
        int sides = Math.Max(1, view.Sides.Length);
        int disc  = Math.Max(MIN_DISC, size / sides);
        int width = disc * sides;

        float fontSize = Math.Max(11, disc / 34f);
        float line     = fontSize * 1.35f;

        using SKFont font = new(SKTypeface.Default, fontSize);

        List<string>[] captions = view.Sides.Select(s => DiscViewCaption.Lines(s)).ToArray();
        int            lines    = captions.Length > 0 ? captions.Max(static c => c.Count) : 0;

        // The legend, wrapped to the picture's width
        List<List<DiscViewArea>> legend = Legend(font, width, fontSize);

        int height = (int)Math.Ceiling(disc + line * (lines + legend.Count) + line);

        SKBitmap bitmap = new(width, height);

        using SKCanvas canvas = new(bitmap);
        canvas.Clear(_background);

        using SKPaint ink = new();
        ink.IsAntialias = true;
        ink.Color       = _ink;

        for(int s = 0; s < view.Sides.Length; s++)
        {
            float x = s * disc;

            DrawDisc(canvas, view.Sides[s], view.Rings, x + disc / 2f, disc / 2f, disc / 2f * 0.92f);

            for(int l = 0; l < captions[s].Count; l++)
            {
                canvas.DrawText(captions[s][l], x + disc / 2f, disc + line * (l + 1) - (line - fontSize),
                                SKTextAlign.Center, font, ink);
            }
        }

        float top = disc + line * lines + line * 0.5f;

        using SKPaint swatch = new();

        for(int row = 0; row < legend.Count; row++)
        {
            float rowWidth = legend[row].Sum(a => LegendWidth(font, a, fontSize));
            float left     = (width - rowWidth) / 2;
            float y        = top + line * row;

            foreach(DiscViewArea area in legend[row])
            {
                swatch.Color = Color(area);
                canvas.DrawRect(left, y + (line - fontSize) / 2, fontSize, fontSize, swatch);

                canvas.DrawText(DiscViewCaption.AreaName(area), left + fontSize * 1.4f, y + fontSize,
                                SKTextAlign.Left, font, ink);

                left += LegendWidth(font, area, fontSize);
            }
        }

        return bitmap;
    }

    /// <summary>Draws the view as a PNG file</summary>
    /// <param name="view">The view</param>
    /// <param name="size">Width of the picture, in pixels</param>
    /// <param name="path">Path of the file</param>
    public static void WriteTo(DiscView view, int size, string path)
    {
        using FileStream fs = new(path, FileMode.Create);
        WriteTo(view, size, fs);
    }

    /// <summary>Draws the view as a PNG into a stream</summary>
    /// <param name="view">The view</param>
    /// <param name="size">Width of the picture, in pixels</param>
    /// <param name="stream">The stream</param>
    public static void WriteTo(DiscView view, int size, Stream stream)
    {
        using SKBitmap bitmap = Paint(view, size);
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
        float width = ring >= 3 ? ring * RING_FILL : ring;

        paint.Style       = SKPaintStyle.Stroke;
        paint.StrokeWidth = width;

        foreach(DiscViewTrack track in side.Tracks)
        {
            float  middle = hub + (track.Track + 0.5f) * ring;
            SKRect oval   = new(cx - middle, cy - middle, cx + middle, cy + middle);

            paint.Color = Color(track.Background);
            canvas.DrawCircle(cx, cy, middle, paint);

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

    /// <summary>Width an entry of the legend takes: swatch, name and the space after it</summary>
    static float LegendWidth(SKFont font, DiscViewArea area, float fontSize) =>
        fontSize * 1.4f + font.MeasureText(DiscViewCaption.AreaName(area)) + fontSize * 1.5f;

    /// <summary>The areas of the legend, in rows that fit the width</summary>
    static List<List<DiscViewArea>> Legend(SKFont font, int width, float fontSize)
    {
        List<List<DiscViewArea>> rows    = [[]];
        float                    current = 0;

        foreach(DiscViewArea area in Enum.GetValues<DiscViewArea>())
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