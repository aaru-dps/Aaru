// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : BitstreamStrip.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : GUI custom controls.
//
// --[ Description ] ----------------------------------------------------------
//
//     Draws the whole track as a strip, to see where everything is and move around.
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
using Aaru.Core.Graphics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Styling;

namespace Aaru.Gui.Controls;

/// <summary>
///     The whole track in one strip: its fields in colour, how many transitions there are, where revolutions disagree,
///     weak cells, sector boundaries and the write splice, with the part the cell view shows outlined. Pressing or
///     dragging asks for another place.
/// </summary>
public sealed class BitstreamStrip : Control
{
    const double FIELD_HEIGHT   = 18;
    const double DENSITY_HEIGHT = 16;
    const double AGREE_HEIGHT   = 6;
    const double WEAK_HEIGHT    = 6;
    const double LANE_GAP       = 2;

    /// <summary>The track shown</summary>
    public static readonly StyledProperty<BitstreamView> ViewProperty =
        AvaloniaProperty.Register<BitstreamStrip, BitstreamView>(nameof(View));

    /// <summary>First cell the cell view shows</summary>
    public static readonly StyledProperty<long> ViewFirstProperty =
        AvaloniaProperty.Register<BitstreamStrip, long>(nameof(ViewFirst));

    /// <summary>Last cell the cell view shows</summary>
    public static readonly StyledProperty<long> ViewLastProperty =
        AvaloniaProperty.Register<BitstreamStrip, long>(nameof(ViewLast));

    double[] _density = [];
    byte[]   _agree   = [];
    bool[]   _weak    = [];
    int      _columns;
    bool     _dragging;

    static BitstreamStrip()
    {
        AffectsRender<BitstreamStrip>(ViewProperty, ViewFirstProperty, ViewLastProperty);
    }

    /// <summary>Creates the control</summary>
    public BitstreamStrip()
    {
        ClipToBounds              =  true;
        MinHeight                 =  StripHeight();
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
    }

    /// <summary>The track shown</summary>
    public BitstreamView View
    {
        get => GetValue(ViewProperty);
        set => SetValue(ViewProperty, value);
    }

    /// <summary>First cell the cell view shows</summary>
    public long ViewFirst
    {
        get => GetValue(ViewFirstProperty);
        set => SetValue(ViewFirstProperty, value);
    }

    /// <summary>Last cell the cell view shows</summary>
    public long ViewLast
    {
        get => GetValue(ViewLastProperty);
        set => SetValue(ViewLastProperty, value);
    }

    /// <summary>Raised when the user asks to see another place: the cell in the middle of it</summary>
    public event EventHandler<long> NavigateRequested;

    static double StripHeight() => FIELD_HEIGHT + DENSITY_HEIGHT + AGREE_HEIGHT + WEAK_HEIGHT + LANE_GAP * 3 + 6;

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize) => new(double.IsInfinity(availableSize.Width)
                                                                           ? 400
                                                                           : availableSize.Width, StripHeight());

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if(change.Property == ViewProperty) _columns = -1;
    }

    /// <summary>What each pixel column of the strip holds: transitions, least agreement and any weak cell</summary>
    void Summarise(BitstreamView view, int columns)
    {
        if(_columns == columns) return;

        _columns = columns;
        _density = new double[columns];
        _agree   = new byte[columns];
        _weak    = new bool[columns];

        double perColumn = (double)view.Length / columns;
        int[]  counts    = new int[columns];

        Array.Fill(_agree, (byte)255);

        for(long cell = 0; cell < view.Length; cell++)
        {
            int c = Math.Min(columns - 1, (int)(cell / perColumn));

            if(view[cell]) counts[c]++;

            if(view.IsWeak(cell)) _weak[c] = true;

            byte a = view.AgreementAt(cell);

            if(a != 255 && (_agree[c] == 255 || a < _agree[c])) _agree[c] = a;
        }

        // A third of the cells holding a transition is the densest the codes go
        for(int i = 0; i < columns; i++) _density[i] = Math.Min(1, counts[i] / (perColumn * 0.4));
    }

    double CellToX(long cell) => View is null || View.Length == 0 ? 0 : (double)cell / View.Length * Bounds.Width;

    long XToCell(double x) => View is null
                                  ? 0
                                  : Math.Clamp((long)(x / Math.Max(1, Bounds.Width) * View.Length), 0, View.Length - 1);

    /// <inheritdoc />
    public override void Render(DrawingContext context)
    {
        base.Render(context);

        BitstreamView view = View;

        if(view is null || view.Length == 0 || Bounds.Width < 2) return;

        bool  dark  = ActualThemeVariant == ThemeVariant.Dark;
        Color text  = dark ? Color.Parse("#E6E6E6") : Color.Parse("#202020");
        int   cols  = Math.Max(1, (int)Bounds.Width);

        Summarise(view, cols);

        double width = Bounds.Width;
        double y     = 2;

        // Fields
        context.FillRectangle(new ImmutableSolidColorBrush(Color.FromArgb(0x30, text.R, text.G, text.B)),
                              new Rect(0, y, width, FIELD_HEIGHT));

        foreach(BitstreamRegion region in view.Regions)
        {
            double x = CellToX(region.First);
            double w = Math.Max(1, CellToX(region.End) - x);

            context.FillRectangle(new ImmutableSolidColorBrush(BitstreamPalette.Of(region.Kind)),
                                  new Rect(x, y, w, FIELD_HEIGHT));

            if(!region.Valid) context.FillRectangle(BitstreamPalette.Failed, new Rect(x, y + FIELD_HEIGHT - 3, w, 3));
        }

        foreach(BitstreamSector sector in view.Sectors)
        {
            double x = CellToX(sector.FirstCell % view.Length);

            context.DrawLine(new ImmutablePen(new ImmutableSolidColorBrush(text), 1),
                             new Point(x + 0.5, y - 2),
                             new Point(x + 0.5, y + FIELD_HEIGHT));
        }

        if(view.Info.Flags.HasFlag(Aaru.CommonTypes.Enums.BitstreamFlags.HasWriteSplice))
        {
            double x = CellToX(view.Info.WriteSplice);

            context.DrawGeometry(new ImmutableSolidColorBrush(Color.Parse("#FFC107")),
                                 null,
                                 new PolylineGeometry([new Point(x - 4, y + FIELD_HEIGHT + 1),
                                                       new Point(x + 4, y + FIELD_HEIGHT + 1),
                                                       new Point(x, y + FIELD_HEIGHT - 6)], true));
        }

        y += FIELD_HEIGHT + LANE_GAP;

        // Density
        for(int i = 0; i < cols; i++)
        {
            double h = _density[i] * DENSITY_HEIGHT;

            if(h < 0.5) continue;

            context.FillRectangle(new ImmutableSolidColorBrush(Color.FromArgb(0xB0, text.R, text.G, text.B)),
                                  new Rect(i, y + DENSITY_HEIGHT - h, 1, h));
        }

        y += DENSITY_HEIGHT + LANE_GAP;

        // Agreement
        for(int i = 0; i < cols; i++)
        {
            if(_agree[i] == 255) continue;

            context.FillRectangle(new ImmutableSolidColorBrush(BitstreamPalette.OfAgreement(_agree[i])),
                                  new Rect(i, y, 1, AGREE_HEIGHT));
        }

        y += AGREE_HEIGHT + LANE_GAP;

        // Weak cells
        for(int i = 0; i < cols; i++)
        {
            if(_weak[i]) context.FillRectangle(BitstreamPalette.Weak, new Rect(i, y, 1, WEAK_HEIGHT));
        }

        // What the cell view shows
        double left  = CellToX(ViewFirst);
        double right = Math.Max(left + 2, CellToX(ViewLast + 1));

        context.DrawRectangle(new ImmutableSolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xC1, 0x07)),
                              new ImmutablePen(new ImmutableSolidColorBrush(Color.Parse("#FFC107")), 1.5),
                              new Rect(left, 0.5, right - left, Bounds.Height - 1));
    }

    /// <inheritdoc />
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);

        _dragging = true;
        e.Pointer.Capture(this);
        NavigateRequested?.Invoke(this, XToCell(e.GetPosition(this).X));
    }

    /// <inheritdoc />
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);

        if(_dragging) NavigateRequested?.Invoke(this, XToCell(e.GetPosition(this).X));
    }

    /// <inheritdoc />
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);

        _dragging = false;
        e.Pointer.Capture(null);
    }
}
