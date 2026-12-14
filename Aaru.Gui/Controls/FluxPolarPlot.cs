// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FluxPolarPlot.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : GUI custom controls.
//
// --[ Description ] ----------------------------------------------------------
//
//     Draws a flux track as a disc: angle is time from the index, radius a measure of the flux.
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

/// <summary>
///     Draws a flux track as a disc: angle is the time from the index (the index at the top, turning clockwise) and
///     radius the mean interval or the density of the flux
/// </summary>
/// <remarks>
///     Overlaid, every revolution is a curve of its own colour on the same axes; not overlaid, every revolution is a
///     ring of its own, from the inside out, with the measure as the displacement inside the ring.
/// </remarks>
public sealed class FluxPolarPlot : Control
{
    const int    SECTORS    = 720;
    const double INNER_HOLE = 0.12;

    public static readonly StyledProperty<IReadOnlyList<FluxRevolutionSeries>> RevolutionsProperty =
        AvaloniaProperty.Register<FluxPolarPlot, IReadOnlyList<FluxRevolutionSeries>>(nameof(Revolutions));

    public static readonly StyledProperty<bool> OverlayProperty =
        AvaloniaProperty.Register<FluxPolarPlot, bool>(nameof(Overlay), true);

    public static readonly StyledProperty<FluxPolarMeasure> MeasureProperty =
        AvaloniaProperty.Register<FluxPolarPlot, FluxPolarMeasure>(nameof(Measure));

    Point    _center;
    double[][] _rings = [];
    double   _scale = 1;
    double   _radius;
    Point?   _hoverPoint;

    static FluxPolarPlot()
    {
        AffectsRender<FluxPolarPlot>(RevolutionsProperty, OverlayProperty, MeasureProperty);
    }

    public FluxPolarPlot()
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

    /// <summary>Whether the revolutions are drawn over each other, or each as a ring</summary>
    public bool Overlay
    {
        get => GetValue(OverlayProperty);
        set => SetValue(OverlayProperty, value);
    }

    /// <summary>Measure the radius shows</summary>
    public FluxPolarMeasure Measure
    {
        get => GetValue(MeasureProperty);
        set => SetValue(MeasureProperty, value);
    }

    /// <summary>Text that describes the point under the pointer, empty if none</summary>
    public string HoverText { get; private set; } = "";

    /// <summary>Raised when <see cref="HoverText" /> changes</summary>
    public event EventHandler HoverChanged;

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if(change.Property != RevolutionsProperty && change.Property != MeasureProperty) return;

        _rings = Revolutions is null
                     ? []
                     : Revolutions.Select(r => r.Ring(SECTORS, Measure)).ToArray();

        _scale = FluxRevolutionSeries.RingScale(_rings);
    }

    /// <summary>Radius, from the centre, of a value of a revolution</summary>
    double RadiusOf(double value, int ring, int rings)
    {
        double inner = _radius * INNER_HOLE;

        if(Overlay || rings <= 1) return inner + Math.Min(1.05, value / _scale) * (_radius - inner);

        // Ring: its band, with the value as the displacement inside it
        double band = (_radius - inner) / rings;

        return inner + band * ring + Math.Min(1, value / _scale) * band;
    }

    Point PointAt(double angle, double radius)
    {
        return new Point(_center.X + Math.Sin(angle) * radius, _center.Y - Math.Cos(angle) * radius);
    }

    /// <inheritdoc />
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);

        _hoverPoint = e.GetPosition(this);
        UpdateHover();
        InvalidateVisual();
    }

    /// <inheritdoc />
    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);

        _hoverPoint = null;
        SetHover("");
        InvalidateVisual();
    }

    void UpdateHover()
    {
        if(_hoverPoint is not {} point || _radius <= 0 || Revolutions is not { Count: > 0 } revolutions)
        {
            SetHover("");

            return;
        }

        double dx       = point.X - _center.X;
        double dy       = _center.Y - point.Y;
        double distance = Math.Sqrt(dx * dx + dy * dy);

        if(distance > _radius * 1.05 || distance < _radius * INNER_HOLE)
        {
            SetHover("");

            return;
        }

        double angle  = Math.Atan2(dx, dy);
        double degree = (angle < 0 ? angle + 2 * Math.PI : angle) * 180 / Math.PI;
        int    sector = Math.Min(SECTORS - 1, (int)(degree / 360 * SECTORS));
        int    rings  = revolutions.Count;

        // Ring under the pointer, or in overlay the curve nearest to it
        int    best      = -1;
        double bestError = double.MaxValue;

        for(int r = 0; r < rings; r++)
        {
            double value = _rings[r][sector];

            if(double.IsNaN(value)) continue;

            double error = Math.Abs(RadiusOf(value, r, rings) - distance);

            if(!Overlay && rings > 1)
            {
                double inner = _radius * INNER_HOLE;
                double band  = (_radius - inner) / rings;

                if(distance < inner + band * r || distance > inner + band * (r + 1)) continue;
            }

            if(error >= bestError) continue;

            best      = r;
            bestError = error;
        }

        if(best < 0)
        {
            SetHover("");

            return;
        }

        SetHover(string.Format(Measure == FluxPolarMeasure.Interval
                                   ? GUIFluxViewer.Hover_Polar_interval_0_1_2
                                   : GUIFluxViewer.Hover_Polar_density_0_1_2,
                               revolutions[best].Index + 1,
                               degree,
                               _rings[best][sector]));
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

        _center = new Point(Bounds.Width / 2, Bounds.Height / 2);
        _radius = Math.Max(10, Math.Min(Bounds.Width, Bounds.Height) / 2 - 30);

        if(Revolutions is not { Count: > 0 } revolutions || _rings.Length != revolutions.Count) return;

        DrawGrid(context, palette, revolutions);

        for(int r = 0; r < revolutions.Count; r++)
        {
            StreamGeometry geometry = new();
            bool           open     = false;

            using(StreamGeometryContext path = geometry.Open())
            {
                for(int s = 0; s < SECTORS; s++)
                {
                    double value = _rings[r][s];

                    if(double.IsNaN(value))
                    {
                        if(open) path.EndFigure(false);

                        open = false;

                        continue;
                    }

                    Point point = PointAt((s + 0.5) / SECTORS * 2 * Math.PI, RadiusOf(value, r, revolutions.Count));

                    if(open)
                        path.LineTo(point);
                    else
                    {
                        path.BeginFigure(point, false);
                        open = true;
                    }
                }

                if(open) path.EndFigure(false);
            }

            context.DrawGeometry(null, palette.RevolutionPen(revolutions[r].Index), geometry);
        }

        if(_hoverPoint is {} hover)
            context.DrawLine(palette.CrosshairPen, _center, hover);
    }

    void DrawGrid(DrawingContext context, FluxPalette palette, IReadOnlyList<FluxRevolutionSeries> revolutions)
    {
        double inner = _radius * INNER_HOLE;

        context.DrawEllipse(null, palette.GridPen, _center, inner, inner);
        context.DrawEllipse(null, palette.FramePen, _center, _radius, _radius);

        // Angle: the index at the top, a label every 30 degrees as the time of the longest revolution
        double duration = revolutions[0].Duration;

        for(int a = 0; a < 360; a += 30)
        {
            double angle = a * Math.PI / 180;

            context.DrawLine(palette.GridPen, PointAt(angle, inner), PointAt(angle, _radius));

            FormattedText label = FluxPalette.Text(a == 0
                                                       ? GUIFluxViewer.Label_Index
                                                       : (duration * a / 360 / 1000).ToString("N0", CultureInfo.CurrentCulture) + " µs",
                                                   palette.MutedInk);
            Point at = PointAt(angle, _radius + 14);

            context.DrawText(label, new Point(at.X - label.Width / 2, at.Y - label.Height / 2));
        }

        // Radius: circles at nice values, when the revolutions share the axes
        if(!Overlay && revolutions.Count > 1) return;

        foreach(double tick in DpmGraph.NiceTicks(0, _scale, 4))
        {
            if(tick <= 0 || tick > _scale) continue;

            double radius = inner + tick / _scale * (_radius - inner);

            context.DrawEllipse(null, palette.GridPen, _center, radius, radius);

            FormattedText label = FluxPalette.Text(tick.ToString(Measure == FluxPolarMeasure.Interval ? "N0" : "G3",
                                                                 CultureInfo.CurrentCulture),
                                                   palette.MutedInk);
            context.DrawText(label, new Point(_center.X + 3, _center.Y - radius - label.Height));
        }
    }
}