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
using SkiaSharp;

namespace Aaru.Tui.Controls;

/// <summary>
///     Draws a side of a <see cref="DiscView" /> as rings, a character cell per pixel: twice as many columns as rows,
///     as a cell is twice as high as wide, so the disc looks round. Its pixels and colours are those of the text view,
///     of sectors or of flux.
/// </summary>
public sealed class DiscViewControl : Control
{
    /// <summary>The side to draw</summary>
    public static readonly StyledProperty<DiscViewSide?> SideProperty =
        AvaloniaProperty.Register<DiscViewControl, DiscViewSide?>(nameof(Side));

    /// <summary>The view the side is of</summary>
    public static readonly StyledProperty<DiscView?> ViewProperty =
        AvaloniaProperty.Register<DiscViewControl, DiscView?>(nameof(View));

    /// <summary>Brushes of the colours drawn, by colour</summary>
    static readonly Dictionary<SKColor, IBrush> _brushes = [];

    static DiscViewControl() => AffectsRender<DiscViewControl>(SideProperty, ViewProperty);

    /// <summary>The side to draw</summary>
    public DiscViewSide? Side
    {
        get => GetValue(SideProperty);
        set => SetValue(SideProperty, value);
    }

    /// <summary>The view the side is of</summary>
    public DiscView? View
    {
        get => GetValue(ViewProperty);
        set => SetValue(ViewProperty, value);
    }

    /// <summary>The brush of a colour</summary>
    static IBrush Brush(SKColor colour)
    {
        lock(_brushes)
        {
            if(_brushes.TryGetValue(colour, out IBrush? brush)) return brush;

            brush              = new SolidColorBrush(Color.FromRgb(colour.Red, colour.Green, colour.Blue));
            _brushes[colour] = brush;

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

        if(Side is not { } side || View is not { } view) return;

        int rows    = (int)Math.Min(Bounds.Height, Math.Floor(Bounds.Width / 2));
        int columns = rows * 2;

        if(rows <= 0) return;

        SKColor?[,] pixels = DiscViewText.Colours(view, side, columns, rows);

        for(int y = 0; y < rows; y++)
        {
            for(int x = 0; x < columns; x++)
            {
                if(pixels[x, y] is not { } colour) continue;

                context.FillRectangle(Brush(colour), new Rect(x, y, 1, 1));
            }
        }
    }
}