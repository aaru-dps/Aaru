// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FluxHistogramPlot.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : GUI custom controls.
//
// --[ Description ] ----------------------------------------------------------
//
//     Draws the histogram of the intervals of a flux track with its detected bands.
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
using System.Globalization;
using Aaru.Core.Graphics;
using Aaru.Flux;
using Aaru.Gui.Localization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace Aaru.Gui.Controls;

/// <summary>Draws the histogram of the intervals of a flux track, with the peaks and bands the analysis found</summary>
/// <remarks>
///     Bins narrower than a pixel are drawn as the highest of their pixel column, so a narrow peak is never
///     averaged away. The detected bands are drawn as dashed lines at the lengths the family expects, and the peaks
///     as markers on top of the bars.
/// </remarks>
public sealed class FluxHistogramPlot : Control
{
    const double MARGIN_LEFT   = 64;
    const double MARGIN_RIGHT  = 16;
    const double MARGIN_TOP    = 22;
    const double MARGIN_BOTTOM = 40;

    public static readonly StyledProperty<FluxSelection> SelectionProperty =
        AvaloniaProperty.Register<FluxHistogramPlot, FluxSelection>(nameof(Selection));

    public static readonly StyledProperty<bool> LogarithmicProperty =
        AvaloniaProperty.Register<FluxHistogramPlot, bool>(nameof(Logarithmic));

    Rect   _plot;
    double _hoverX = double.NaN;

    static FluxHistogramPlot()
    {
        AffectsRender<FluxHistogramPlot>(SelectionProperty, LogarithmicProperty);
    }

    public FluxHistogramPlot()
    {
        ClipToBounds              =  true;
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
    }

    /// <summary>Histogram, statistics and bands to draw</summary>
    public FluxSelection Selection
    {
        get => GetValue(SelectionProperty);
        set => SetValue(SelectionProperty, value);
    }

    /// <summary>Whether the counts are drawn on a logarithmic scale</summary>
    public bool Logarithmic
    {
        get => GetValue(LogarithmicProperty);
        set => SetValue(LogarithmicProperty, value);
    }

    /// <summary>Text that describes the bin under the pointer, empty if none</summary>
    public string HoverText { get; private set; } = "";

    /// <summary>Raised when <see cref="HoverText" /> changes</summary>
    public event EventHandler HoverChanged;

    /// <summary>Interval at a horizontal position</summary>
    double XToInterval(double x)
    {
        return (x - _plot.Left) / _plot.Width * Selection.Histogram.Limit;
    }

    double IntervalToX(double interval)
    {
        return _plot.Left + interval / Selection.Histogram.Limit * _plot.Width;
    }

    double Scale(int count)
    {
        return Logarithmic ? Math.Log10(1 + count) : count;
    }

    double YOf(int count, double maximum)
    {
        return maximum <= 0 ? _plot.Bottom : _plot.Bottom - Scale(count) / maximum * _plot.Height;
    }

    /// <summary>Describes the bin at a horizontal position</summary>
    /// <param name="selection">Histogram to describe</param>
    /// <param name="interval">Interval, in nanoseconds</param>
    public static string Describe(FluxSelection selection, double interval)
    {
        int bin = selection.Histogram.BinOf(interval);

        if(bin < 0) return "";

        double low = bin * FluxHistogram.BIN_WIDTH;

        return string.Format(GUIFluxViewer.Hover_Histogram_0_1_2,
                             low,
                             low + FluxHistogram.BIN_WIDTH,
                             selection.Histogram.Counts[bin]);
    }

    void SetHover(string text)
    {
        if(text == HoverText) return;

        HoverText = text;
        HoverChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <inheritdoc />
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);

        Point point = e.GetPosition(this);

        if(Selection is null || !_plot.Contains(point))
        {
            _hoverX = double.NaN;
            SetHover("");
            InvalidateVisual();

            return;
        }

        _hoverX = point.X;
        SetHover(Describe(Selection, XToInterval(point.X)));
        InvalidateVisual();
    }

    /// <inheritdoc />
    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);

        _hoverX = double.NaN;
        SetHover("");
        InvalidateVisual();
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

        if(Selection is not {} selection || selection.Histogram.Total == 0) return;

        FluxHistogram histogram = selection.Histogram;
        double        maximum   = Scale(histogram.Maximum);
        int           bins      = (int)(histogram.Limit / FluxHistogram.BIN_WIDTH);

        DrawAxes(context, palette, histogram, maximum);

        // Bars: one rectangle per pixel column, as high as its highest bin
        int    columns = (int)_plot.Width;
        int[]  tallest = new int[columns + 1];
        double perPixel = bins / _plot.Width;

        for(int b = 0; b < bins && b < histogram.Counts.Length; b++)
        {
            int column = Math.Min(columns, (int)(b / perPixel));

            tallest[column] = Math.Max(tallest[column], histogram.Counts[b]);
        }

        IBrush bars = palette.RevolutionBrush(0, 0.75);
        double barWidth = Math.Max(1, _plot.Width / bins);

        for(int c = 0; c <= columns; c++)
        {
            if(tallest[c] == 0) continue;

            double top = YOf(tallest[c], maximum);

            context.FillRectangle(bars, new Rect(_plot.Left + c, top, Math.Max(1, Math.Min(barWidth, 4)),
                                                 _plot.Bottom - top));
        }

        DrawBands(context, palette, selection);
        DrawPeaks(context, palette, selection, maximum);

        if(!double.IsNaN(_hoverX))
            context.DrawLine(palette.CrosshairPen, new Point(_hoverX, _plot.Top), new Point(_hoverX, _plot.Bottom));
    }

    void DrawAxes(DrawingContext context, FluxPalette palette, FluxHistogram histogram, double maximum)
    {
        context.DrawRectangle(null, palette.FramePen, _plot);

        // Intervals
        foreach(double tick in DpmGraph.NiceTicks(0, histogram.Limit, Math.Max(2, (int)(_plot.Width / 90))))
        {
            double x = IntervalToX(tick);

            if(x < _plot.Left || x > _plot.Right) continue;

            context.DrawLine(palette.GridPen, new Point(x, _plot.Top), new Point(x, _plot.Bottom + 4));

            FormattedText label = FluxPalette.Text(tick.ToString("N0", CultureInfo.CurrentCulture), palette.MutedInk);
            context.DrawText(label, new Point(x - label.Width / 2, _plot.Bottom + 6));
        }

        FormattedText title = FluxPalette.Text(GUIFluxViewer.Axis_Interval_ns, palette.SecondaryInk);
        context.DrawText(title, new Point(_plot.Center.X - title.Width / 2, _plot.Bottom + 22));

        // Counts: on the log scale the ticks are powers of ten
        if(Logarithmic)
        {
            for(int power = 0; Math.Pow(10, power) <= histogram.Maximum * 1.0001; power++)
                DrawCountTick(context, palette, (int)Math.Pow(10, power), maximum);
        }
        else
        {
            foreach(double tick in DpmGraph.NiceTicks(0, histogram.Maximum, 5))
                DrawCountTick(context, palette, (int)tick, maximum);
        }

        FormattedText yTitle = FluxPalette.Text(GUIFluxViewer.Axis_Count, palette.SecondaryInk);
        context.DrawText(yTitle, new Point(MARGIN_LEFT - yTitle.Width - 6, 4));
    }

    void DrawCountTick(DrawingContext context, FluxPalette palette, int count, double maximum)
    {
        double y = YOf(count, maximum);

        context.DrawLine(palette.GridPen, new Point(_plot.Left - 4, y), new Point(_plot.Right, y));

        FormattedText label = FluxPalette.Text(count.ToString("N0", CultureInfo.CurrentCulture), palette.MutedInk);
        context.DrawText(label, new Point(_plot.Left - 8 - label.Width, y - label.Height / 2));
    }

    /// <summary>Draws the lengths of the runs of cells the detected family expects</summary>
    void DrawBands(DrawingContext context, FluxPalette palette, FluxSelection selection)
    {
        foreach(FluxBandMark band in selection.Bands)
        {
            double x = IntervalToX(band.Position);

            if(x < _plot.Left || x > _plot.Right) continue;

            context.DrawLine(palette.BandPen, new Point(x, _plot.Top), new Point(x, _plot.Bottom));

            FormattedText label = FluxPalette.Text(string.Format(GUIFluxViewer.Label_Run_0, band.Run),
                                                   palette.SecondaryInk);
            context.DrawText(label, new Point(x - label.Width / 2, _plot.Top - label.Height - 2));
        }
    }

    /// <summary>Marks the peaks of the histogram</summary>
    void DrawPeaks(DrawingContext context, FluxPalette palette, FluxSelection selection, double maximum)
    {
        foreach(IntervalPeak peak in selection.Statistics.Peaks)
        {
            double x = IntervalToX(peak.Position);

            if(x < _plot.Left || x > _plot.Right) continue;

            int    bin = selection.Histogram.BinOf(peak.Position);
            double y   = bin < 0 ? _plot.Top + 12 : Math.Max(_plot.Top + 12, YOf(selection.Histogram.Counts[bin], maximum) - 4);

            StreamGeometry triangle = new();

            using(StreamGeometryContext path = triangle.Open())
            {
                path.BeginFigure(new Point(x, y), true);
                path.LineTo(new Point(x - 4, y - 8));
                path.LineTo(new Point(x + 4, y - 8));
                path.EndFigure(true);
            }

            context.DrawGeometry(palette.PeakBrush, null, triangle);

            FormattedText label = FluxPalette.Text(string.Format(GUIFluxViewer.Label_Peak_0, peak.Position),
                                                   palette.PrimaryInk);
            context.DrawText(label, new Point(Math.Min(x + 6, _plot.Right - label.Width), y - 20));
        }
    }
}