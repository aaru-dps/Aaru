// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : DiscViewControl.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Text User Interface.
//
// --[ Description ] ----------------------------------------------------------
//
//     Draws a side of a floppy disc view, a character cell per pixel.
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
using Aaru.Core.Graphics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Aaru.Tui.Controls;

/// <summary>
///     Draws a side of a <see cref="DiscView" /> as rings, a character cell per pixel: twice as many columns as rows,
///     as a cell is twice as high as wide, so the disc looks round. Its pixels and colours are those of the text view.
/// </summary>
public sealed class DiscViewControl : Control
{
    /// <summary>The side to draw</summary>
    public static readonly StyledProperty<DiscViewSide?> SideProperty =
        AvaloniaProperty.Register<DiscViewControl, DiscViewSide?>(nameof(Side));

    /// <summary>Rings of the view the side is of</summary>
    public static readonly StyledProperty<int> RingsProperty =
        AvaloniaProperty.Register<DiscViewControl, int>(nameof(Rings));

    /// <summary>Brushes of the areas, by area</summary>
    static readonly Dictionary<DiscViewArea, IBrush> _brushes = [];

    static DiscViewControl() => AffectsRender<DiscViewControl>(SideProperty, RingsProperty);

    /// <summary>The side to draw</summary>
    public DiscViewSide? Side
    {
        get => GetValue(SideProperty);
        set => SetValue(SideProperty, value);
    }

    /// <summary>Rings of the view the side is of</summary>
    public int Rings
    {
        get => GetValue(RingsProperty);
        set => SetValue(RingsProperty, value);
    }

    /// <summary>The brush of an area, of the colour the picture gives it</summary>
    static IBrush Brush(DiscViewArea area)
    {
        lock(_brushes)
        {
            if(_brushes.TryGetValue(area, out IBrush? brush)) return brush;

            Spectre.Console.Color colour = DiscViewText.Colour(area);
            brush = new SolidColorBrush(Color.FromRgb(colour.R, colour.G, colour.B));
            _brushes[area] = brush;

            return brush;
        }
    }

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        // As wide as there is room for, and half as high
        double width = double.IsInfinity(availableSize.Width) ? DiscViewText.MAX_SIZE * 2 : availableSize.Width;
        double rows  = Math.Floor(width / 2);

        if(!double.IsInfinity(availableSize.Height)) rows = Math.Min(rows, availableSize.Height);

        return new Size(rows * 2, rows);
    }

    /// <inheritdoc />
    public override void Render(DrawingContext context)
    {
        base.Render(context);

        if(Side is not { } side) return;

        int rows    = (int)Math.Min(Bounds.Height, Math.Floor(Bounds.Width / 2));
        int columns = rows * 2;

        if(rows <= 0) return;

        DiscViewArea?[,] pixels = DiscViewText.Pixels(side, Rings, columns, rows);

        for(int y = 0; y < rows; y++)
        {
            for(int x = 0; x < columns; x++)
            {
                if(pixels[x, y] is not { } area) continue;

                context.FillRectangle(Brush(area), new Rect(x, y, 1, 1));
            }
        }
    }
}