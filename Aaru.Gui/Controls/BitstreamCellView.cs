// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : BitstreamCellView.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : GUI custom controls.
//
// --[ Description ] ----------------------------------------------------------
//
//     Draws the cells of a track, zoomable from single cells to the whole track.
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
///     The cells of a track as rows of boxes. Zoomed in, each cell is a box: filled where there is a transition, in the
///     colour of the field it is in, clock cells marked, weak cells outlined and the agreement of revolutions in a bar
///     above. Zoomed out, a pixel column stands for several cells, and the whole track fits in a few rows. Only the
///     rows on screen are drawn.
/// </summary>
public sealed class BitstreamCellView : Control
{
    const double MARGIN_LEFT = 74;
    const double ROW_GAP     = 3;
    const double FONT_SIZE   = 10;

    /// <summary>Smallest width of a cell, in pixels</summary>
    public const double MIN_CELL_WIDTH = 0.02;

    /// <summary>Largest width of a cell, in pixels</summary>
    public const double MAX_CELL_WIDTH = 48;

    /// <summary>The cells shown</summary>
    public static readonly StyledProperty<BitstreamView> ViewProperty =
        AvaloniaProperty.Register<BitstreamCellView, BitstreamView>(nameof(View));

    /// <summary>Width of a cell, in pixels</summary>
    public static readonly StyledProperty<double> CellWidthProperty =
        AvaloniaProperty.Register<BitstreamCellView, double>(nameof(CellWidth), 14);

    /// <summary>Whether clock cells are told from data cells</summary>
    public static readonly StyledProperty<bool> ShowClockProperty =
        AvaloniaProperty.Register<BitstreamCellView, bool>(nameof(ShowClock), true);

    /// <summary>Whether fields are coloured</summary>
    public static readonly StyledProperty<bool> ShowFieldsProperty =
        AvaloniaProperty.Register<BitstreamCellView, bool>(nameof(ShowFields), true);

    /// <summary>Whether weak cells are marked</summary>
    public static readonly StyledProperty<bool> ShowWeakProperty =
        AvaloniaProperty.Register<BitstreamCellView, bool>(nameof(ShowWeak), true);

    /// <summary>Whether the agreement of revolutions is drawn</summary>
    public static readonly StyledProperty<bool> ShowAgreementProperty =
        AvaloniaProperty.Register<BitstreamCellView, bool>(nameof(ShowAgreement), true);

    /// <summary>The cell picked, -1 if none</summary>
    public static readonly StyledProperty<long> SelectedCellProperty =
        AvaloniaProperty.Register<BitstreamCellView, long>(nameof(SelectedCell), -1);

    long _firstCell;
    long _hoverCell = -1;

    static BitstreamCellView()
    {
        AffectsRender<BitstreamCellView>(ViewProperty,
                                         CellWidthProperty,
                                         ShowClockProperty,
                                         ShowFieldsProperty,
                                         ShowWeakProperty,
                                         ShowAgreementProperty,
                                         SelectedCellProperty);

        FocusableProperty.OverrideDefaultValue<BitstreamCellView>(true);
    }

    /// <summary>Creates the control</summary>
    public BitstreamCellView()
    {
        ClipToBounds              =  true;
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
    }

    /// <summary>The cells shown</summary>
    public BitstreamView View
    {
        get => GetValue(ViewProperty);
        set => SetValue(ViewProperty, value);
    }

    /// <summary>Width of a cell, in pixels</summary>
    public double CellWidth
    {
        get => GetValue(CellWidthProperty);
        set => SetValue(CellWidthProperty, value);
    }

    /// <summary>Whether clock cells are told from data cells</summary>
    public bool ShowClock
    {
        get => GetValue(ShowClockProperty);
        set => SetValue(ShowClockProperty, value);
    }

    /// <summary>Whether fields are coloured</summary>
    public bool ShowFields
    {
        get => GetValue(ShowFieldsProperty);
        set => SetValue(ShowFieldsProperty, value);
    }

    /// <summary>Whether weak cells are marked</summary>
    public bool ShowWeak
    {
        get => GetValue(ShowWeakProperty);
        set => SetValue(ShowWeakProperty, value);
    }

    /// <summary>Whether the agreement of revolutions is drawn</summary>
    public bool ShowAgreement
    {
        get => GetValue(ShowAgreementProperty);
        set => SetValue(ShowAgreementProperty, value);
    }

    /// <summary>The cell picked, -1 if none</summary>
    public long SelectedCell
    {
        get => GetValue(SelectedCellProperty);
        set => SetValue(SelectedCellProperty, value);
    }

    /// <summary>The cell under the pointer, -1 if none</summary>
    public long HoveredCell => _hoverCell;

    /// <summary>Raised when what is in view changes: scrolled, zoomed or resized</summary>
    public event EventHandler ViewChanged;

    /// <summary>Raised when the cell under the pointer changes</summary>
    public event EventHandler HoveredCellChanged;

    /// <summary>Cells in a row</summary>
    public int CellsPerRow => CellsPerRowFor(CellWidth, Bounds.Width);

    /// <summary>Rows the track takes</summary>
    public long RowCount => View is null ? 0 : (View.Length + CellsPerRow - 1) / CellsPerRow;

    /// <summary>Rows that fit</summary>
    public int VisibleRows => Math.Max(1, (int)(Bounds.Height / (RowHeight + ROW_GAP)));

    /// <summary>The row at the top</summary>
    public long TopRow => _firstCell / CellsPerRow;

    /// <summary>First cell in view</summary>
    public long FirstVisibleCell => TopRow * CellsPerRow;

    /// <summary>Last cell in view</summary>
    public long LastVisibleCell => View is null
                                       ? -1
                                       : Math.Min(View.Length, (TopRow + VisibleRows) * (long)CellsPerRow) - 1;

    double RowHeight => CellWidth >= 3 ? Math.Clamp(CellWidth * 1.6, 9, 30) : 10;

    /// <summary>Cells that fit in a row of a given width: a multiple of 16 where that many fit</summary>
    int CellsPerRowFor(double cellWidth, double width)
    {
        double available = Math.Max(1, width - MARGIN_LEFT - 4);
        int    cells     = Math.Max(1, (int)(available / cellWidth));

        if(cells >= 16) cells -= cells % 16;

        if(cellWidth < 1)
        {
            int step = Step(cellWidth);

            cells = Math.Max(step, cells - cells % step);
        }

        return cells;
    }

    /// <summary>Cells that share a pixel column when cells are narrower than a pixel</summary>
    static int Step(double cellWidth) => cellWidth >= 1 ? 1 : (int)Math.Round(1 / cellWidth);

    /// <summary>Scrolls to a row</summary>
    public void ScrollToRow(long row)
    {
        long max = Math.Max(0, RowCount - VisibleRows);

        _firstCell = Math.Clamp(row, 0, max) * CellsPerRow;
        InvalidateVisual();
        ViewChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Scrolls so a cell is in view, in the middle if it is not, and optionally picks it</summary>
    public void GoToCell(long cell, bool select)
    {
        if(View is null) return;

        cell = Math.Clamp(cell, 0, Math.Max(0, View.Length - 1));

        if(select) SelectedCell = cell;

        long row = cell / CellsPerRow;

        if(row < TopRow || row >= TopRow + VisibleRows) ScrollToRow(row - VisibleRows / 2);
    }

    /// <summary>Changes the zoom, keeping a place of the view where it is</summary>
    /// <param name="factor">What to multiply the width of a cell by</param>
    /// <param name="anchor">Point that keeps its cell; the top left if <c>null</c></param>
    public void ZoomBy(double factor, Point? anchor = null)
    {
        SetZoom(CellWidth * factor, anchor);
    }

    /// <summary>Sets the width of a cell, keeping the cell at a point where it is</summary>
    public void SetZoom(double cellWidth, Point? anchor = null)
    {
        cellWidth = Math.Clamp(cellWidth, MIN_CELL_WIDTH, MAX_CELL_WIDTH);

        if(View is null || Math.Abs(cellWidth - CellWidth) < 1e-9)
        {
            CellWidth = cellWidth;

            return;
        }

        long   cell   = anchor is { } p ? CellAt(p) : -1;
        double offset = anchor is { } q ? q.Y : 0;

        if(cell < 0) cell = _firstCell;

        CellWidth = cellWidth;

        // The cell stays on the row it was, as far as the new rows let it
        int  cpr  = CellsPerRow;
        long rows = (long)(offset / (RowHeight + ROW_GAP));
        long top  = Math.Max(0, cell / cpr - rows);

        _firstCell = Math.Clamp(top, 0, Math.Max(0, RowCount - VisibleRows)) * cpr;

        ViewChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Fits the whole track in view</summary>
    public void FitTrack()
    {
        if(View is null || View.Length == 0) return;

        // As wide as the rows allow with the track in the rows that fit
        double width = Math.Max(1, Bounds.Width - MARGIN_LEFT - 4);
        double rows  = Math.Max(1, Math.Floor(Bounds.Height / (10 + ROW_GAP)));

        _firstCell = 0;
        SetZoom(width * rows / View.Length * 0.98, null);
        _firstCell = 0;
        InvalidateVisual();
        ViewChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The cell at a point, -1 if none</summary>
    public long CellAt(Point point)
    {
        if(View is null || point.X < MARGIN_LEFT) return -1;

        long row = TopRow + (long)(point.Y / (RowHeight + ROW_GAP));
        long col = (long)((point.X - MARGIN_LEFT) / CellWidth);

        if(col >= CellsPerRow) return -1;

        long cell = row * CellsPerRow + col;

        return cell >= 0 && cell < View.Length ? cell : -1;
    }

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if(change.Property == ViewProperty)
        {
            _firstCell = 0;
            _hoverCell = -1;
            SetCurrentValue(SelectedCellProperty, -1L);
            ViewChanged?.Invoke(this, EventArgs.Empty);
        }
        else if(change.Property == CellWidthProperty)
        {
            // Rows change length: keep the first cell on a row's start
            _firstCell = _firstCell / CellsPerRow * CellsPerRow;
        }
    }

    /// <inheritdoc />
    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);

        _firstCell = _firstCell / CellsPerRow * CellsPerRow;
        ViewChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <inheritdoc />
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);

        long cell = CellAt(e.GetPosition(this));

        if(cell == _hoverCell) return;

        _hoverCell = cell;
        HoveredCellChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <inheritdoc />
    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);

        if(_hoverCell < 0) return;

        _hoverCell = -1;
        HoveredCellChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <inheritdoc />
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);

        Focus();

        long cell = CellAt(e.GetPosition(this));

        if(cell >= 0) SelectedCell = cell;
    }

    /// <inheritdoc />
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);

        if(View is null) return;

        if(e.KeyModifiers.HasFlag(KeyModifiers.Control))
            ZoomBy(Math.Pow(1.25, e.Delta.Y), e.GetPosition(this));
        else
            ScrollToRow(TopRow - (long)Math.Round(e.Delta.Y * 3));

        e.Handled = true;
    }

    /// <inheritdoc />
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        switch(e.Key)
        {
            case Key.PageDown:
                ScrollToRow(TopRow + VisibleRows - 1);

                break;
            case Key.PageUp:
                ScrollToRow(TopRow - VisibleRows + 1);

                break;
            case Key.Home:
                ScrollToRow(0);

                break;
            case Key.End:
                ScrollToRow(RowCount);

                break;
            case Key.Add or Key.OemPlus:
                ZoomBy(1.25);

                break;
            case Key.Subtract or Key.OemMinus:
                ZoomBy(0.8);

                break;
            case Key.Left when SelectedCell > 0:
                GoToCell(SelectedCell - 1, true);

                break;
            case Key.Right when View != null && SelectedCell < View.Length - 1:
                GoToCell(SelectedCell + 1, true);

                break;
            default:
                return;
        }

        e.Handled = true;
    }

    static Color WithAlpha(Color color, byte alpha) => Color.FromArgb(alpha, color.R, color.G, color.B);

    /// <inheritdoc />
    public override void Render(DrawingContext context)
    {
        base.Render(context);

        BitstreamView view = View;

        if(view is null || Bounds.Width <= MARGIN_LEFT || view.Length == 0) return;

        bool  dark       = ActualThemeVariant == ThemeVariant.Dark;
        Color text       = dark ? Color.Parse("#E6E6E6") : Color.Parse("#202020");
        Color faint      = WithAlpha(text, 0x28);
        double cellWidth = CellWidth;
        int    cpr       = CellsPerRow;
        double rowHeight = RowHeight;
        int    step      = Step(cellWidth);
        bool   detailed  = cellWidth >= 3;
        long   top       = Math.Min(TopRow, Math.Max(0, RowCount - 1));
        int    rows      = VisibleRows + 1;

        Typeface typeface = new(FontFamily.Default);
        IBrush   textBrush = new ImmutableSolidColorBrush(text);

        for(int r = 0; r < rows; r++)
        {
            long row   = top + r;
            long first = row * cpr;

            if(first >= view.Length) break;

            double y = r * (rowHeight + ROW_GAP);

            if(rowHeight >= 9)
            {
                FormattedText label = new(first.ToString(), System.Globalization.CultureInfo.CurrentUICulture,
                                          FlowDirection.LeftToRight, typeface, FONT_SIZE, textBrush);

                context.DrawText(label, new Point(MARGIN_LEFT - 6 - label.Width, y + (rowHeight - label.Height) / 2));
            }

            int region = view.FirstRegionFrom(first);
            long end   = Math.Min(view.Length, first + cpr);

            for(long cell = first; cell < end; cell += step)
            {
                double x = MARGIN_LEFT + (cell - first) / step * (cellWidth * step);
                double w = cellWidth * step;

                // The region of the cell, if any: regions are in order, so the walk only moves forward
                while(region < view.Regions.Count && view.Regions[region].End <= cell) region++;

                bool inRegion = region < view.Regions.Count && view.Regions[region].First <= cell;

                BitstreamRegion? found = inRegion ? view.Regions[region] : null;

                Color fieldColor = view.Regions.Count > 0 && found is { } f && ShowFields
                                       ? BitstreamPalette.Of(f.Kind)
                                       : BitstreamPalette.GapColor;

                int  transitions = 0;
                bool weak        = false;
                int  agreement   = 255;

                for(int s = 0; s < step && cell + s < end; s++)
                {
                    if(view[cell + s]) transitions++;

                    if(view.IsWeak(cell + s)) weak = true;

                    int a = view.AgreementAt(cell + s);

                    if(a != 255 && a < agreement || agreement == 255) agreement = a;
                }

                if(detailed)
                    DrawDetailedCell(context, view, cell, x, y, w, rowHeight, fieldColor, found, transitions > 0,
                                     weak, agreement, text, faint, typeface, textBrush);
                else
                {
                    // Density: a column with more transitions is brighter
                    double density = Math.Min(1, transitions * 2.5 / step);
                    byte   alpha   = (byte)(found != null ? 0x40 + 0xBF * density : 0x20 + 0x60 * density);

                    context.FillRectangle(new ImmutableSolidColorBrush(WithAlpha(fieldColor, alpha)),
                                          new Rect(x, y, Math.Max(w, 1), rowHeight));

                    if(ShowWeak && weak)
                    {
                        context.FillRectangle(BitstreamPalette.Weak,
                                              new Rect(x, y + rowHeight * 0.55, Math.Max(w, 1), rowHeight * 0.45));
                    }

                    if(ShowAgreement && agreement != 255 && agreement < 100)
                    {
                        context.FillRectangle(new ImmutableSolidColorBrush(BitstreamPalette.OfAgreement(agreement)),
                                              new Rect(x, y, Math.Max(w, 1), 2));
                    }

                    if(found is { Valid: false })
                    {
                        context.FillRectangle(BitstreamPalette.Failed,
                                              new Rect(x, y + rowHeight - 2, Math.Max(w, 1), 2));
                    }
                }
            }
        }

        DrawMarker(context, SelectedCell, top, cpr, cellWidth, rowHeight, Color.Parse("#FFC107"), 2);

        if(_hoverCell >= 0 && _hoverCell != SelectedCell)
            DrawMarker(context, _hoverCell, top, cpr, cellWidth, rowHeight, text, 1);
    }

    void DrawMarker(DrawingContext context, long cell, long top, int cpr, double cellWidth, double rowHeight,
                    Color color, double thickness)
    {
        if(cell < 0 || cell / cpr < top || cell / cpr >= top + VisibleRows + 1) return;

        double x = MARGIN_LEFT + cell % cpr * cellWidth;
        double y = (cell / cpr - top) * (rowHeight + ROW_GAP);

        context.DrawRectangle(null,
                              new ImmutablePen(new ImmutableSolidColorBrush(color), thickness),
                              new Rect(x - 0.5, y - 0.5, Math.Max(cellWidth, 3) + 1, rowHeight + 1));
    }

    void DrawDetailedCell(DrawingContext context, BitstreamView view, long cell, double x, double y, double w,
                          double rowHeight, Color fieldColor, BitstreamRegion? region, bool transition, bool weak,
                          int agreement, Color text, Color faint, Typeface typeface, IBrush textBrush)
    {
        double inner = w >= 6 ? w - 1 : w;
        bool   clock = ShowClock && view.IsClock(cell);
        Rect   box   = new(x, y, inner, rowHeight);

        // The field tints the box; a transition fills it
        if(region != null && ShowFields)
            context.FillRectangle(new ImmutableSolidColorBrush(WithAlpha(fieldColor, 0x30)), box);
        else
            context.FillRectangle(new ImmutableSolidColorBrush(faint), box);

        if(transition)
        {
            Rect fill = clock ? new Rect(x, y + rowHeight * 0.3, inner, rowHeight * 0.7) : box;

            context.FillRectangle(new ImmutableSolidColorBrush(WithAlpha(fieldColor, clock ? (byte)0xA0 : (byte)0xFF)),
                                  fill);
        }

        if(w >= 6) context.DrawRectangle(null, new ImmutablePen(new ImmutableSolidColorBrush(faint), 1), box);

        if(clock)
        {
            context.FillRectangle(new ImmutableSolidColorBrush(WithAlpha(text, 0xB0)),
                                  new Rect(x, y + rowHeight - 2, inner, 2));
        }

        if(ShowWeak && weak)
        {
            context.FillRectangle(new ImmutableSolidColorBrush(WithAlpha(BitstreamPalette.WeakColor, 0x50)), box);
            context.DrawRectangle(null, new ImmutablePen(BitstreamPalette.Weak, 1.5), box.Deflate(0.75));
        }

        if(ShowAgreement && agreement != 255)
        {
            context.FillRectangle(new ImmutableSolidColorBrush(BitstreamPalette.OfAgreement(agreement)),
                                  new Rect(x, y, inner, 3));
        }

        if(region is { Valid: false })
            context.FillRectangle(BitstreamPalette.Failed, new Rect(x, y + rowHeight - 1.5, inner, 1.5));

        if(w >= 14 && rowHeight >= 12)
        {
            FormattedText digit = new(transition ? "1" : "0", System.Globalization.CultureInfo.InvariantCulture,
                                      FlowDirection.LeftToRight, typeface, Math.Min(14, FONT_SIZE + 2),
                                      transition && region is null ? textBrush : textBrush);

            context.DrawText(digit, new Point(x + (inner - digit.Width) / 2, y + (rowHeight - digit.Height) / 2));
        }
    }
}
