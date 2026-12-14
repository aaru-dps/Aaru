// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FluxTimePlot.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : GUI custom controls.
//
// --[ Description ] ----------------------------------------------------------
//
//     Draws the intervals of the revolutions of a flux track against time.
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
using System.Globalization;
using System.Linq;
using Aaru.Core.Graphics;
using Aaru.Gui.Localization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace Aaru.Gui.Controls;

/// <summary>Draws the length of every interval against its time from the index, with the revolutions overlaid</summary>
/// <remarks>
///     With more intervals than pixels every pixel column is drawn as the span between its shortest and longest
///     interval; zoomed in far enough every transition is a dot. The mouse wheel zooms the time, with Control the
///     interval lengths, and dragging pans. Without overlay every revolution has its own lane under the previous one.
/// </remarks>
public sealed class FluxTimePlot : Control
{
    const double MARGIN_LEFT   = 64;
    const double MARGIN_RIGHT  = 16;
    const double MARGIN_TOP    = 10;
    const double MARGIN_BOTTOM = 40;
    const double LANE_GAP      = 6;

    public static readonly StyledProperty<IReadOnlyList<FluxRevolutionSeries>> RevolutionsProperty =
        AvaloniaProperty.Register<FluxTimePlot, IReadOnlyList<FluxRevolutionSeries>>(nameof(Revolutions));

    public static readonly StyledProperty<bool> OverlayProperty =
        AvaloniaProperty.Register<FluxTimePlot, bool>(nameof(Overlay), true);

    public static readonly StyledProperty<double> LongestIntervalProperty =
        AvaloniaProperty.Register<FluxTimePlot, double>(nameof(LongestInterval), 10000);

    Point  _dragStart;
    double _dragViewStart;
    double _dragViewEnd;
    double _dragLow;
    double _dragHigh;
    bool   _dragging;
    Point? _hoverPoint;
    double _low;
    double _high = 10000;
    Rect   _plot;
    double _viewStart;
    double _viewEnd;

    static FluxTimePlot()
    {
        AffectsRender<FluxTimePlot>(RevolutionsProperty, OverlayProperty, LongestIntervalProperty);
        FocusableProperty.OverrideDefaultValue<FluxTimePlot>(true);
    }

    public FluxTimePlot()
    {
        ClipToBounds              =  true;
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
    }

    /// <summary>Revolutions to draw</summary>
    public IReadOnlyList<FluxRevolutionSeries> Revolutions
    {
        get => GetValue(RevolutionsProperty);
        set => SetValue(RevolutionsProperty, value);
    }

    /// <summary>Whether the revolutions are drawn over each other, or each in its own lane</summary>
    public bool Overlay
    {
        get => GetValue(OverlayProperty);
        set => SetValue(OverlayProperty, value);
    }

    /// <summary>Interval length that tops the vertical axis when not zoomed, in nanoseconds</summary>
    public double LongestInterval
    {
        get => GetValue(LongestIntervalProperty);
        set => SetValue(LongestIntervalProperty, value);
    }

    /// <summary>Text that describes the transition under the pointer, empty if none</summary>
    public string HoverText { get; private set; } = "";

    /// <summary>Start of the time in view, in nanoseconds</summary>
    public double ViewStart => _viewStart;

    /// <summary>End of the time in view, in nanoseconds</summary>
    public double ViewEnd => _viewEnd;

    /// <summary>Raised when <see cref="HoverText" /> changes</summary>
    public event EventHandler HoverChanged;

    /// <summary>Raised when the time in view changes</summary>
    public event EventHandler ViewChanged;

    /// <summary>Time of the longest revolution, in nanoseconds</summary>
    double Duration
    {
        get
        {
            return Revolutions is { Count: > 0 } revolutions ? revolutions.Max(static r => r.Duration) : 0;
        }
    }

    /// <summary>Shows the whole revolution and the usual range of intervals</summary>
    public void ResetView()
    {
        _viewStart = 0;
        _viewEnd   = Duration;
        _low       = 0;
        _high      = LongestInterval;
        InvalidateVisual();
        ViewChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if(change.Property == RevolutionsProperty || change.Property == LongestIntervalProperty) ResetView();
    }

    void SetView(double start, double end)
    {
        double duration = Duration;

        if(duration <= 0) return;

        double width = Math.Clamp(end - start, Math.Min(2000, duration), duration);
        double first = Math.Clamp((start + end) / 2 - width / 2, 0, duration - width);

        _viewStart = first;
        _viewEnd   = first + width;
        InvalidateVisual();
        ViewChanged?.Invoke(this, EventArgs.Empty);
    }

    void SetRange(double low, double high)
    {
        double width = Math.Max(high - low, 100);

        _low  = Math.Max(0, low);
        _high = _low + width;
        InvalidateVisual();
    }

    double XToTime(double x)
    {
        return _viewStart + (x - _plot.Left) / _plot.Width * (_viewEnd - _viewStart);
    }

    double TimeToX(double time)
    {
        return _plot.Left + (time - _viewStart) / (_viewEnd - _viewStart) * _plot.Width;
    }

    /// <summary>Lane of a revolution: its vertical extent</summary>
    Rect Lane(int position, int lanes)
    {
        if(lanes <= 1) return _plot;

        double height = (_plot.Height - LANE_GAP * (lanes - 1)) / lanes;

        return new Rect(_plot.Left, _plot.Top + position * (height + LANE_GAP), _plot.Width, height);
    }

    double ValueToY(double value, Rect lane)
    {
        return lane.Bottom - (value - _low) / (_high - _low) * lane.Height;
    }

    int Lanes => Overlay || Revolutions is null ? 1 : Revolutions.Count;

    /// <inheritdoc />
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);

        if(Revolutions is not { Count: > 0 }) return;

        Point  point  = e.GetPosition(this);
        double factor = Math.Pow(1.25, -e.Delta.Y);

        if(e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            Rect   lane  = Lane(LaneAt(point), Lanes);
            double value = _low + (lane.Bottom - point.Y) / lane.Height * (_high - _low);

            SetRange(value - (value - _low) * factor, value + (_high - value) * factor);
        }
        else
        {
            double time = XToTime(point.X);

            SetView(time - (time - _viewStart) * factor, time + (_viewEnd - time) * factor);
        }

        e.Handled = true;
    }

    int LaneAt(Point point)
    {
        int lanes = Lanes;

        for(int i = 0; i < lanes; i++)
            if(point.Y <= Lane(i, lanes).Bottom + LANE_GAP / 2)
                return i;

        return Math.Max(0, lanes - 1);
    }

    /// <inheritdoc />
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);

        if(Revolutions is not { Count: > 0 }) return;

        Focus();

        if(e.ClickCount == 2)
        {
            ResetView();

            return;
        }

        if(!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;

        _dragging      = true;
        _dragStart     = e.GetPosition(this);
        _dragViewStart = _viewStart;
        _dragViewEnd   = _viewEnd;
        _dragLow       = _low;
        _dragHigh      = _high;
        e.Pointer.Capture(this);
    }

    /// <inheritdoc />
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);

        Point point = e.GetPosition(this);

        if(_dragging)
        {
            double time  = (point.X - _dragStart.X) / _plot.Width * (_dragViewEnd - _dragViewStart);
            Rect   lane  = Lane(LaneAt(_dragStart), Lanes);
            double value = (point.Y - _dragStart.Y) / lane.Height * (_dragHigh - _dragLow);

            SetView(_dragViewStart - time, _dragViewEnd - time);
            SetRange(_dragLow + value, _dragHigh + value);

            return;
        }

        _hoverPoint = point;
        UpdateHover();
        InvalidateVisual();
    }

    /// <inheritdoc />
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);

        _dragging = false;
        e.Pointer.Capture(null);
    }

    /// <inheritdoc />
    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);

        _hoverPoint = null;
        SetHover("");
        InvalidateVisual();
    }

    /// <summary>Finds the transition nearest to the pointer and describes it</summary>
    void UpdateHover()
    {
        if(_hoverPoint is not {} point || !_plot.Contains(point) || Revolutions is not { Count: > 0 } revolutions)
        {
            SetHover("");

            return;
        }

        double time     = XToTime(point.X);
        double best     = double.MaxValue;
        string text     = "";
        int    lanes    = Lanes;
        int    position = 0;

        foreach(FluxRevolutionSeries revolution in revolutions)
        {
            Rect lane = Lane(Overlay ? 0 : position, lanes);

            position++;

            if(!Overlay && (point.Y < lane.Top - LANE_GAP || point.Y > lane.Bottom + LANE_GAP)) continue;

            int nearest = revolution.Nearest(time);

            if(nearest < 0) continue;

            double dx       = TimeToX(revolution.Times[nearest]) - point.X;
            double dy       = ValueToY(revolution.Intervals[nearest], lane) - point.Y;
            double distance = dx * dx + dy * dy;

            if(distance >= best) continue;

            best = distance;
            text = string.Format(GUIFluxViewer.Hover_Interval_0_1_2,
                                 revolution.Index + 1,
                                 revolution.Times[nearest] / 1000,
                                 revolution.Intervals[nearest]);
        }

        SetHover(text);
    }

    void SetHover(string text)
    {
        if(text == HoverText) return;

        HoverText = text;
        HoverChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <inheritdoc />
    public override void Render(DrawingContext context)
    {
        FluxPalette palette = FluxPalette.For(ActualThemeVariant);

        context.FillRectangle(palette.Surface, new Rect(Bounds.Size));

        _plot = new Rect(MARGIN_LEFT,
                         MARGIN_TOP,
                         Math.Max(10, Bounds.Width  - MARGIN_LEFT - MARGIN_RIGHT),
                         Math.Max(10, Bounds.Height - MARGIN_TOP  - MARGIN_BOTTOM));

        if(Revolutions is not { Count: > 0 } revolutions || _viewEnd <= _viewStart) return;

        int lanes = Lanes;

        for(int l = 0; l < lanes; l++) DrawLaneAxes(context, palette, Lane(l, lanes));

        DrawTimeAxis(context, palette);

        for(int r = 0; r < revolutions.Count; r++)
        {
            Rect lane = Lane(Overlay ? 0 : r, lanes);

            using(context.PushClip(lane))
            {
                DrawIndexMarks(context, palette, revolutions[r], lane);
                DrawRevolution(context, palette, revolutions[r], lane);
            }
        }

        if(_hoverPoint is {} hover && _plot.Contains(hover))
            context.DrawLine(palette.CrosshairPen, new Point(hover.X, _plot.Top), new Point(hover.X, _plot.Bottom));

        if(Overlay && revolutions.Count > 1) DrawLegend(context, palette, revolutions);
    }

    /// <summary>Draws the colour of every revolution when they are overlaid</summary>
    void DrawLegend(DrawingContext context, FluxPalette palette, IReadOnlyList<FluxRevolutionSeries> revolutions)
    {
        double x = _plot.Right - 8;

        for(int i = revolutions.Count - 1; i >= 0; i--)
        {
            FormattedText label = FluxPalette.Text((revolutions[i].Index + 1).ToString(CultureInfo.CurrentCulture),
                                                   palette.SecondaryInk);

            x -= label.Width;
            context.DrawText(label, new Point(x, _plot.Top + 16));
            x -= 14;
            context.FillRectangle(palette.RevolutionBrush(revolutions[i].Index, 1), new Rect(x, _plot.Top + 19, 10, 10));
            x -= 6;
        }
    }

    void DrawLaneAxes(DrawingContext context, FluxPalette palette, Rect lane)
    {
        context.DrawRectangle(null, palette.FramePen, lane);

        double[] ticks = DpmGraph.NiceTicks(_low, _high, Math.Max(2, (int)(lane.Height / 40)));

        foreach(double tick in ticks)
        {
            double y = ValueToY(tick, lane);

            if(y < lane.Top - 0.5 || y > lane.Bottom + 0.5) continue;

            context.DrawLine(palette.GridPen, new Point(lane.Left - 4, y), new Point(lane.Right, y));

            FormattedText label = FluxPalette.Text(tick.ToString("N0", CultureInfo.CurrentCulture), palette.MutedInk);
            context.DrawText(label, new Point(lane.Left - 8 - label.Width, y - label.Height / 2));
        }

        if(lane.Top > _plot.Top + 1) return;

        FormattedText title = FluxPalette.Text(GUIFluxViewer.Axis_Interval_ns, palette.SecondaryInk);
        context.DrawText(title, new Point(2, 0));
    }

    void DrawTimeAxis(DrawingContext context, FluxPalette palette)
    {
        // Ticks in microseconds
        double[] ticks = DpmGraph.NiceTicks(_viewStart / 1000, _viewEnd / 1000, Math.Max(2, (int)(_plot.Width / 100)));

        foreach(double tick in ticks)
        {
            double x = TimeToX(tick * 1000);

            if(x < _plot.Left || x > _plot.Right) continue;

            context.DrawLine(palette.GridPen, new Point(x, _plot.Bottom), new Point(x, _plot.Bottom + 4));

            FormattedText label = FluxPalette.Text(tick.ToString("N0", CultureInfo.CurrentCulture), palette.MutedInk);
            context.DrawText(label, new Point(x - label.Width / 2, _plot.Bottom + 6));
        }

        FormattedText title = FluxPalette.Text(GUIFluxViewer.Axis_Time_us, palette.SecondaryInk);
        context.DrawText(title, new Point(_plot.Center.X - title.Width / 2, _plot.Bottom + 22));
    }

    /// <summary>Draws the index pulse that starts the revolution, the one that ends it and its sector holes</summary>
    void DrawIndexMarks(DrawingContext context, FluxPalette palette, FluxRevolutionSeries revolution, Rect lane)
    {
        void Mark(double time, string name)
        {
            double x = TimeToX(time);

            if(x < lane.Left || x > lane.Right) return;

            context.DrawLine(palette.IndexPen, new Point(x, lane.Top), new Point(x, lane.Bottom));

            if(revolution.Index != 0 && Overlay) return;

            FormattedText label = FluxPalette.Text(name, palette.SecondaryInk);
            context.DrawText(label, new Point(Math.Min(x + 3, lane.Right - label.Width), lane.Top + 2));
        }

        Mark(0,                    GUIFluxViewer.Label_Index);
        Mark(revolution.Duration, GUIFluxViewer.Label_Index);

        foreach(double hole in revolution.SectorHoles) Mark(hole, GUIFluxViewer.Label_Sector_hole);
    }

    void DrawRevolution(DrawingContext context, FluxPalette palette, FluxRevolutionSeries revolution, Rect lane)
    {
        int first  = revolution.LowerBound(_viewStart);
        int end    = revolution.LowerBound(_viewEnd);
        int inView = end - first;

        if(inView <= 0) return;

        Color  color = palette.RevolutionColor(revolution.Index);
        IBrush brush = new Avalonia.Media.Immutable.ImmutableSolidColorBrush(color, 0.85);

        if(inView <= _plot.Width * 1.5)
        {
            // Every transition is a dot
            for(int i = first; i < end; i++)
            {
                double x = TimeToX(revolution.Times[i]);
                double y = ValueToY(revolution.Intervals[i], lane);

                context.FillRectangle(brush, new Rect(x - 1, y - 1, 3, 3));
            }

            return;
        }

        int columns = (int)Math.Ceiling(_plot.Width);

        FluxColumn[] reduced = revolution.Columns(_viewStart, _viewEnd, columns);

        for(int c = 0; c < reduced.Length; c++)
        {
            if(reduced[c].Count == 0) continue;

            double x    = _plot.Left + c + 0.5;
            double low  = ValueToY(reduced[c].Minimum, lane);
            double high = ValueToY(reduced[c].Maximum, lane);

            context.FillRectangle(brush, new Rect(x - 0.5, Math.Min(high, low), 1, Math.Max(1.5, Math.Abs(low - high))));
        }
    }
}