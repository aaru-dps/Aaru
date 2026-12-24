// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : DiscViewControl.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : GUI custom controls.
//
// --[ Description ] ----------------------------------------------------------
//
//     Draws the view of a floppy disk as rings of tracks, one disc per side.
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
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;

namespace Aaru.Gui.Controls;

/// <summary>Event data of a request to open a track of a disc view in a visualiser</summary>
public sealed class DiscViewTrackEventArgs : EventArgs
{
    /// <summary>The visualiser</summary>
    public DiscViewTarget Target { get; init; }

    /// <summary>Physical head</summary>
    public uint Head { get; init; }

    /// <summary>Physical track</summary>
    public ushort Track { get; init; }

    /// <summary>Quarter or half step, 0 for a whole one</summary>
    public byte SubTrack { get; init; }

    /// <summary>Sector number of the sector that was clicked, <c>null</c> if none was</summary>
    public ushort? SectorId { get; init; }
}

/// <summary>
///     Draws a <see cref="DiscView" />: a disc per side, side by side, each track a ring from the hub out with track 0
///     innermost, the index at the top and time running clockwise. The wheel zooms about the pointer, dragging pans,
///     a double click puts the view back, hovering says what is under the pointer and a click offers the track to the
///     visualisers.
/// </summary>
public sealed class DiscViewControl : Control
{
    /// <summary>Levels the flux density is quantised to, to draw each of them as one shape</summary>
    const int DENSITY_LEVELS = 32;

    /// <summary>Part of the room between two rings that the ring's stroke takes</summary>
    const double RING_FILL = 0.86;

    /// <summary>Pixels the pointer may move between pressing and releasing for it to be a click</summary>
    const double CLICK_SLOP = 4;

    /// <summary>Zoom a wheel notch applies</summary>
    const double WHEEL_FACTOR = 1.25;

    static readonly Color _medium   = Color.FromRgb(0x05, 0x05, 0x05);
    static readonly Color _neutral  = Color.FromRgb(0x7A, 0x7A, 0x88);
    static readonly Color _dimGap   = Color.FromRgb(0x24, 0x24, 0x28);
    static readonly Color _highlight = Color.FromRgb(0xFF, 0xFF, 0xFF);

    /// <summary>The view to draw</summary>
    public static readonly StyledProperty<DiscView> ViewProperty =
        AvaloniaProperty.Register<DiscViewControl, DiscView>(nameof(View));

    /// <summary>A view of the flux of the same image, for the flux density layer of a view of sectors</summary>
    public static readonly StyledProperty<DiscView> DensityViewProperty =
        AvaloniaProperty.Register<DiscViewControl, DiscView>(nameof(DensityView));

    /// <summary>Which tracks the visualisers can open</summary>
    public static readonly StyledProperty<DiscViewTrackData> TrackDataProperty =
        AvaloniaProperty.Register<DiscViewControl, DiscViewTrackData>(nameof(TrackData));

    /// <summary>Layer: sectors coloured by their status</summary>
    public static readonly StyledProperty<bool> ShowSectorStatusProperty =
        AvaloniaProperty.Register<DiscViewControl, bool>(nameof(ShowSectorStatus), true);

    /// <summary>Layer: address fields and gaps</summary>
    public static readonly StyledProperty<bool> ShowFieldStructureProperty =
        AvaloniaProperty.Register<DiscViewControl, bool>(nameof(ShowFieldStructure), true);

    /// <summary>Layer: flux density along the rings</summary>
    public static readonly StyledProperty<bool> ShowFluxDensityProperty =
        AvaloniaProperty.Register<DiscViewControl, bool>(nameof(ShowFluxDensity), true);

    /// <summary>Layer: weak sectors, hatched</summary>
    public static readonly StyledProperty<bool> ShowWeakAreasProperty =
        AvaloniaProperty.Register<DiscViewControl, bool>(nameof(ShowWeakAreas), true);

    /// <summary>Layer: the index mark</summary>
    public static readonly StyledProperty<bool> ShowIndexMarkProperty =
        AvaloniaProperty.Register<DiscViewControl, bool>(nameof(ShowIndexMark), true);

    List<SideShapes> _shapes = [];
    List<SideShapes> _densityShapes = [];
    DiscView         _shapesOf;
    DiscView         _densityShapesOf;
    DiscViewTransform _transform = DiscViewTransform.Identity;
    Point?           _pressed;
    Point            _last;
    bool             _dragging;
    DiscViewHit?     _hover;
    Point            _hoverPoint;
    string           _hoverText = "";

    static DiscViewControl()
    {
        AffectsRender<DiscViewControl>(ViewProperty, DensityViewProperty, ShowSectorStatusProperty,
                                       ShowFieldStructureProperty, ShowFluxDensityProperty, ShowWeakAreasProperty,
                                       ShowIndexMarkProperty);
    }

    /// <summary>Creates the control</summary>
    public DiscViewControl()
    {
        ClipToBounds = true;
        Focusable    = true;
        Background   = Brushes.Transparent;
    }

    /// <summary>Brush the control is painted with where there are no discs; transparent by default</summary>
    public IBrush Background { get; set; }

    /// <summary>The view to draw</summary>
    public DiscView View
    {
        get => GetValue(ViewProperty);
        set => SetValue(ViewProperty, value);
    }

    /// <summary>A view of the flux of the same image, for the flux density layer of a view of sectors</summary>
    public DiscView DensityView
    {
        get => GetValue(DensityViewProperty);
        set => SetValue(DensityViewProperty, value);
    }

    /// <summary>Which tracks the visualisers can open; <c>null</c> offers all of them</summary>
    public DiscViewTrackData TrackData
    {
        get => GetValue(TrackDataProperty);
        set => SetValue(TrackDataProperty, value);
    }

    /// <summary>Layer: sectors coloured by their status</summary>
    public bool ShowSectorStatus
    {
        get => GetValue(ShowSectorStatusProperty);
        set => SetValue(ShowSectorStatusProperty, value);
    }

    /// <summary>Layer: address fields and gaps</summary>
    public bool ShowFieldStructure
    {
        get => GetValue(ShowFieldStructureProperty);
        set => SetValue(ShowFieldStructureProperty, value);
    }

    /// <summary>Layer: flux density along the rings</summary>
    public bool ShowFluxDensity
    {
        get => GetValue(ShowFluxDensityProperty);
        set => SetValue(ShowFluxDensityProperty, value);
    }

    /// <summary>Layer: weak sectors, hatched</summary>
    public bool ShowWeakAreas
    {
        get => GetValue(ShowWeakAreasProperty);
        set => SetValue(ShowWeakAreasProperty, value);
    }

    /// <summary>Layer: the index mark</summary>
    public bool ShowIndexMark
    {
        get => GetValue(ShowIndexMarkProperty);
        set => SetValue(ShowIndexMarkProperty, value);
    }

    /// <summary>Zoom and pan</summary>
    public DiscViewTransform Transform
    {
        get => _transform;
        set
        {
            _transform = value;
            InvalidateVisual();
        }
    }

    /// <summary>Text that describes what is under the pointer, empty if nothing</summary>
    public string HoverText => _hoverText;

    /// <summary>Whether the view or the one of flux has flux density to draw</summary>
    public bool HasDensity => View?.Kind == DiscViewKind.Flux || DensityView is not null;

    /// <summary>Raised when <see cref="HoverText" /> changes</summary>
    public event EventHandler HoverChanged;

    /// <summary>Raised when the user chooses to open a track in a visualiser</summary>
    public event EventHandler<DiscViewTrackEventArgs> TrackRequested;

    /// <summary>Puts the view back as it was drawn at first</summary>
    public void ResetView() => Transform = DiscViewTransform.Identity;

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if(change.Property == ViewProperty || change.Property == DensityViewProperty)
        {
            _hover = null;
            SetHoverText("");
        }
    }

    /// <inheritdoc />
    public override void Render(DrawingContext context)
    {
        base.Render(context);

        Rect bounds = new(Bounds.Size);

        context.DrawRectangle(Background, null, bounds);

        DiscView view = View;

        if(view is null || view.Sides.Length == 0 || bounds.Width < 2 || bounds.Height < 2) return;

        Shapes(view, ref _shapesOf, ref _shapes);

        DiscView density = view.Kind == DiscViewKind.Flux ? view : DensityView;

        if(density is not null) Shapes(density, ref _densityShapesOf, ref _densityShapes);

        int    sides  = view.Sides.Length;
        double radius = DiscViewGeometry.Radius(bounds.Width, bounds.Height, sides);

        for(int s = 0; s < sides; s++)
        {
            (double cx, double cy) = DiscViewGeometry.Centre(bounds.Width, bounds.Height, sides, s);

            Matrix matrix = Matrix.CreateScale(radius, radius)                                     *
                            Matrix.CreateTranslation(cx, cy)                                      *
                            Matrix.CreateScale(_transform.Zoom, _transform.Zoom)                   *
                            Matrix.CreateTranslation(_transform.OffsetX, _transform.OffsetY);

            using(context.PushTransform(matrix))
            {
                DrawDisc(context, view, s, radius,
                         density is not null && density.Sides.Length > s && density.Rings == view.Rings
                             ? _densityShapes[s]
                             : null);
            }
        }

        DrawHover(context, bounds);
    }

    /// <summary>The shapes of a view, built when the view changed</summary>
    static void Shapes(DiscView view, ref DiscView of, ref List<SideShapes> shapes)
    {
        if(ReferenceEquals(of, view)) return;

        shapes = view.Sides.Select(s => SideShapes.Build(s, view.Rings)).ToList();
        of     = view;
    }

    /// <summary>Draws a disc in a space where its radius is 1 and its centre the origin</summary>
    void DrawDisc(DrawingContext context, DiscView view, int s, double radius, SideShapes density)
    {
        SideShapes shapes = _shapes[s];
        double     pitch  = DiscViewGeometry.RingPitch(view.Rings);
        double     stroke = pitch * RING_FILL;

        context.DrawEllipse(new SolidColorBrush(_medium), null, new Point(0, 0), 1, 1);
        context.DrawEllipse(Brushes.Gray, null, new Point(0, 0), DiscViewGeometry.HUB * 0.45,
                            DiscViewGeometry.HUB * 0.45);

        bool drawDensity = ShowFluxDensity && density is not null;

        // What a ring is when nothing is drawn over it
        foreach(KeyValuePair<DiscViewArea, StreamGeometry> background in shapes.Backgrounds)
        {
            Color color = background.Key == DiscViewArea.Gap
                              ? ShowFieldStructure ? Skia(DiscViewPainter.Color(DiscViewArea.Gap)) : _dimGap
                              : Skia(DiscViewPainter.Color(background.Key));

            context.DrawGeometry(null, Pen(color, stroke), background.Value);
        }

        if(drawDensity)
        {
            for(int level = 0; level < DENSITY_LEVELS; level++)
            {
                if(density.Density[level] is not { } geometry) continue;

                context.DrawGeometry(null, Pen(Skia(DiscViewPainter.DensityColor(level / (DENSITY_LEVELS - 1.0))),
                                               stroke), geometry);
            }
        }

        // With the flux shown under them, the sectors are partly see-through
        byte alpha = drawDensity ? (byte)0x99 : (byte)0xFF;

        foreach(KeyValuePair<DiscViewArea, StreamGeometry> span in shapes.Spans)
        {
            DiscViewArea area = span.Key;
            Color        color;

            switch(area)
            {
                case DiscViewArea.IdField:
                    if(!ShowFieldStructure) continue;

                    color = Skia(DiscViewPainter.Color(area));

                    break;
                case DiscViewArea.Weak:
                    color = ShowSectorStatus || ShowWeakAreas ? Skia(DiscViewPainter.Color(area)) : _neutral;

                    break;
                default:
                    color = ShowSectorStatus ? Skia(DiscViewPainter.Color(area)) : _neutral;

                    break;
            }

            context.DrawGeometry(null, Pen(Color.FromArgb(alpha, color.R, color.G, color.B), stroke), span.Value);
        }

        if(ShowWeakAreas && shapes.Spans.TryGetValue(DiscViewArea.Weak, out StreamGeometry weak))
        {
            // Hatching: a dashed light line along the middle of the weak sectors
            Pen hatch = new(new SolidColorBrush(Color.FromArgb(0xC0, 0xFF, 0xFF, 0xFF)), stroke * 0.3,
                            new DashStyle([1, 1.5], 0));

            context.DrawGeometry(null, hatch, weak);
        }

        if(ShowIndexMark)
        {
            double mark = Math.Max(0.035, 4 / (radius * _transform.Zoom));

            StreamGeometry triangle = new();

            using(StreamGeometryContext ctx = triangle.Open())
            {
                ctx.BeginFigure(new Point(-mark / 2, -1 - mark), true);
                ctx.LineTo(new Point(mark / 2, -1 - mark));
                ctx.LineTo(new Point(0, -1));
                ctx.EndFigure(true);
            }

            context.DrawGeometry(new SolidColorBrush(Skia(DiscViewPainter.Color(DiscViewArea.Bad))), null, triangle);
        }

        if(_hover is { } hover && hover.Side == s)
        {
            double middle = DiscViewGeometry.RingRadius(hover.Ring, view.Rings);
            double line   = 1.5 / (radius * _transform.Zoom);

            Pen outline = new(new SolidColorBrush(Color.FromArgb(0xE0, 0xFF, 0xFF, 0xFF)), line);

            context.DrawEllipse(null, outline, new Point(0, 0), middle - pitch * 0.5, middle - pitch * 0.5);
            context.DrawEllipse(null, outline, new Point(0, 0), middle + pitch * 0.5, middle + pitch * 0.5);
        }
    }

    static Pen Pen(Color color, double thickness) => new(new SolidColorBrush(color), thickness);

    static Color Skia(SkiaSharp.SKColor color) => Color.FromRgb(color.Red, color.Green, color.Blue);

    /// <summary>Draws the box that says what is under the pointer</summary>
    void DrawHover(DrawingContext context, Rect bounds)
    {
        if(_hoverText.Length == 0) return;

        FormattedText text = new(_hoverText, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default,
                                 12, Brushes.White);

        double x = _hoverPoint.X + 14;
        double y = _hoverPoint.Y + 14;

        if(x + text.Width + 12 > bounds.Width) x = Math.Max(0, _hoverPoint.X - text.Width - 20);
        if(y + text.Height + 8 > bounds.Height) y = Math.Max(0, _hoverPoint.Y - text.Height - 20);

        context.DrawRectangle(new SolidColorBrush(Color.FromArgb(0xE6, 0x20, 0x20, 0x28)),
                              new Pen(new SolidColorBrush(Color.FromRgb(0x80, 0x80, 0x90)), 1),
                              new Rect(x, y, text.Width + 12, text.Height + 8), 4);

        context.DrawText(text, new Point(x + 6, y + 4));
    }

    void SetHoverText(string text)
    {
        if(text == _hoverText) return;

        _hoverText = text;
        HoverChanged?.Invoke(this, EventArgs.Empty);
    }

    void UpdateHover(Point point)
    {
        _hoverPoint = point;

        DiscViewHit? hit = View is null
                               ? null
                               : DiscViewGeometry.HitTest(View, Bounds.Width, Bounds.Height, _transform, point.X,
                                                          point.Y);

        _hover = hit;

        SetHoverText(hit is { } found
                         ? string.Join(Environment.NewLine, DiscViewGeometry.Describe(View, found, DensityView))
                         : "");

        InvalidateVisual();
    }

    /// <inheritdoc />
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);

        Point point = e.GetPosition(this);

        if(_pressed is { } start)
        {
            if(!_dragging && (point - start).X * (point - start).X + (point - start).Y * (point - start).Y >
               CLICK_SLOP * CLICK_SLOP)
                _dragging = true;

            if(_dragging)
            {
                _transform = _transform.Pan(point.X - _last.X, point.Y - _last.Y);
                _last      = point;
                _hover     = null;
                SetHoverText("");
                InvalidateVisual();

                return;
            }
        }

        UpdateHover(point);
    }

    /// <inheritdoc />
    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);

        _hover = null;
        SetHoverText("");
        InvalidateVisual();
    }

    /// <inheritdoc />
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);

        Point point = e.GetPosition(this);

        _transform = _transform.ZoomAt(Math.Pow(WHEEL_FACTOR, e.Delta.Y), point.X, point.Y);
        e.Handled  = true;

        UpdateHover(point);
    }

    /// <inheritdoc />
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);

        PointerPoint point = e.GetCurrentPoint(this);

        if(!point.Properties.IsLeftButtonPressed) return;

        if(e.ClickCount >= 2)
        {
            _pressed = null;
            ResetView();

            return;
        }

        _pressed  = point.Position;
        _last     = point.Position;
        _dragging = false;
    }

    /// <inheritdoc />
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);

        bool click = _pressed is not null && !_dragging;

        _pressed  = null;
        _dragging = false;

        if(!click) return;

        Point point = e.GetPosition(this);

        UpdateHover(point);

        if(_hover is { } hit) ShowTrackMenu(hit);
    }

    /// <summary>Offers the track under a click to the visualisers</summary>
    void ShowTrackMenu(DiscViewHit hit)
    {
        DiscView      view   = View;
        DiscViewSide  side   = view.Sides[hit.Side];
        ushort        track  = DiscViewGeometry.PhysicalTrack(view, hit.Ring);
        ushort?       sector = null;

        if(hit.Span >= 0 && side.Tracks[hit.Ring].Spans[hit.Span] is { Sector: > 0 } span) sector = span.SectorId;

        ContextMenu menu = new()
        {
            Placement = PlacementMode.Pointer
        };

        List<object> items =
        [
            new MenuItem
            {
                Header    = string.Format(GUIDiscView.Menu_Track_0_head_1, track, side.Head),
                IsEnabled = false
            }
        ];

        foreach((DiscViewTarget target, string header, string missing) in new[]
                {
                    (DiscViewTarget.Flux, GUIDiscView.Menu_Open_flux, GUIDiscView.Tooltip_No_flux),
                    (DiscViewTarget.Bitstream, GUIDiscView.Menu_Open_bitstream, GUIDiscView.Tooltip_No_bitstream),
                    (DiscViewTarget.Sectors, GUIDiscView.Menu_Open_sectors, GUIDiscView.Tooltip_No_sectors)
                })
        {
            bool available = TrackData?.Has(target, side.Head, track) ?? true;

            MenuItem item = new()
            {
                Header    = header,
                IsEnabled = available
            };

            if(!available)
            {
                ToolTip.SetTip(item, missing);
                ToolTip.SetShowOnDisabled(item, true);
            }
            else
            {
                DiscViewTarget chosen = target;

                item.Click += (_, _) => TrackRequested?.Invoke(this, new DiscViewTrackEventArgs
                {
                    Target   = chosen,
                    Head     = side.Head,
                    Track    = track,
                    SubTrack = 0,
                    SectorId = chosen == DiscViewTarget.Sectors ? sector : null
                });
            }

            items.Add(item);
        }

        menu.ItemsSource = items;
        menu.Open(this);
    }

    /// <summary>The shapes of the rings of a side, all of one colour in one</summary>
    sealed class SideShapes
    {
        /// <summary>Whole rings, by what they are</summary>
        public Dictionary<DiscViewArea, StreamGeometry> Backgrounds { get; } = [];

        /// <summary>Parts of rings, by what they are</summary>
        public Dictionary<DiscViewArea, StreamGeometry> Spans { get; } = [];

        /// <summary>Flux density, by level</summary>
        public StreamGeometry[] Density { get; } = new StreamGeometry[DENSITY_LEVELS];

        public static SideShapes Build(DiscViewSide side, int rings)
        {
            SideShapes shapes = new();

            Dictionary<DiscViewArea, List<(double radius, double start, double end)>> backgrounds = [];
            Dictionary<DiscViewArea, List<(double radius, double start, double end)>> spans       = [];

            List<(double radius, double start, double end)>[] levels =
                new List<(double radius, double start, double end)>[DENSITY_LEVELS];

            foreach(DiscViewTrack track in side.Tracks)
            {
                double radius = DiscViewGeometry.RingRadius(track.Track, rings);

                Add(backgrounds, track.Background, radius, 0, 1);

                if(track.Density is { Length: > 0 } density)
                {
                    int bins  = density.Length;
                    int start = 0;

                    while(start < bins)
                    {
                        int level = Level(density[start]);
                        int end   = start + 1;

                        while(end < bins && Level(density[end]) == level) end++;

                        levels[level] ??= [];
                        levels[level].Add((radius, start / (double)bins, end / (double)bins));

                        start = end;
                    }

                    continue;
                }

                if(track.Spans is null) continue;

                foreach(DiscViewSpan span in track.Spans) Add(spans, span.Area, radius, span.Start, span.End);
            }

            foreach(KeyValuePair<DiscViewArea, List<(double radius, double start, double end)>> pair in backgrounds)
                shapes.Backgrounds[pair.Key] = Geometry(pair.Value);

            foreach(KeyValuePair<DiscViewArea, List<(double radius, double start, double end)>> pair in spans)
                shapes.Spans[pair.Key] = Geometry(pair.Value);

            for(int l = 0; l < DENSITY_LEVELS; l++)
                if(levels[l] is not null)
                    shapes.Density[l] = Geometry(levels[l]);

            // Drawn in this order: later ones over earlier ones, as spans of a ring are
            shapes.SortSpans();

            return shapes;
        }

        /// <summary>Puts the spans in the order they are drawn: address fields first, then the data by status</summary>
        void SortSpans()
        {
            DiscViewArea[] order =
            [
                DiscViewArea.IdField, DiscViewArea.NotFound, DiscViewArea.Bad, DiscViewArea.Weak,
                DiscViewArea.Recovered, DiscViewArea.Good, DiscViewArea.Gap, DiscViewArea.Unformatted,
                DiscViewArea.NotDumped
            ];

            Dictionary<DiscViewArea, StreamGeometry> sorted = [];

            foreach(DiscViewArea area in order)
                if(Spans.TryGetValue(area, out StreamGeometry geometry))
                    sorted[area] = geometry;

            Spans.Clear();

            foreach(KeyValuePair<DiscViewArea, StreamGeometry> pair in sorted) Spans[pair.Key] = pair.Value;
        }

        static int Level(float density) =>
            Math.Clamp((int)Math.Round(density * (DENSITY_LEVELS - 1)), 0, DENSITY_LEVELS - 1);

        static void Add(Dictionary<DiscViewArea, List<(double radius, double start, double end)>> into,
                        DiscViewArea area, double radius, double start, double end)
        {
            if(!into.TryGetValue(area, out List<(double radius, double start, double end)> list))
                into[area] = list = [];

            list.Add((radius, start, end));
        }

        /// <summary>One shape with an arc for each ring part</summary>
        static StreamGeometry Geometry(List<(double radius, double start, double end)> arcs)
        {
            StreamGeometry geometry = new();

            using StreamGeometryContext context = geometry.Open();

            foreach((double radius, double start, double end) in arcs)
            {
                // A whole circle is two halves: an arc cannot start and end at the same point
                if(end - start >= 0.999)
                {
                    Arc(context, radius, 0, 0.5);
                    Arc(context, radius, 0.5, 1);
                }
                else
                    Arc(context, radius, start, end);
            }

            return geometry;
        }

        static void Arc(StreamGeometryContext context, double radius, double start, double end)
        {
            double a = start * 2 * Math.PI;
            double b = end   * 2 * Math.PI;

            context.BeginFigure(new Point(radius * Math.Sin(a), -radius * Math.Cos(a)), false);

            context.ArcTo(new Point(radius * Math.Sin(b), -radius * Math.Cos(b)), new Size(radius, radius), 0,
                          end - start > 0.5, SweepDirection.Clockwise);

            context.EndFigure(false);
        }
    }
}