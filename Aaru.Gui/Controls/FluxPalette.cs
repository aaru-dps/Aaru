// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FluxPalette.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : GUI custom controls.
//
// --[ Description ] ----------------------------------------------------------
//
//     Theme-aware colours shared by the flux visualiser controls.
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

using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Styling;

namespace Aaru.Gui.Controls;

/// <summary>Brushes and pens of a theme for the flux visualiser</summary>
internal sealed class FluxPalette
{
    const double FONT_SIZE = 11;

    static readonly string[] DarkRevolutions =
    [
        "#3987e5", "#ec835a", "#5fc29a", "#d9b84a", "#b07de0", "#e06a9a", "#6fd0e0", "#a3c95a"
    ];

    static readonly string[] LightRevolutions =
    [
        "#2a6fc4", "#c24e1f", "#2a9a70", "#a88a1a", "#7d48b8", "#b83a72", "#2a9ab0", "#6f9a2a"
    ];

    static readonly FluxPalette Dark  = new("#1a1a19", "#ffffff", "#c3c2b7", "#898781", "#2c2c2a", DarkRevolutions);
    static readonly FluxPalette Light = new("#fcfcfb", "#1f1f1e", "#4d4c47", "#7a7974", "#e4e3df", LightRevolutions);

    FluxPalette(string surface, string primary, string secondary, string muted, string grid, string[] revolutions)
    {
        Surface        = new ImmutableSolidColorBrush(Color.Parse(surface));
        PrimaryInk     = new ImmutableSolidColorBrush(Color.Parse(primary));
        SecondaryInk   = new ImmutableSolidColorBrush(Color.Parse(secondary));
        MutedInk       = new ImmutableSolidColorBrush(Color.Parse(muted));
        GridPen        = new ImmutablePen(new ImmutableSolidColorBrush(Color.Parse(grid)));
        FramePen       = new ImmutablePen(new ImmutableSolidColorBrush(Color.Parse(grid)), 1.5);
        BandPen        = new ImmutablePen(new ImmutableSolidColorBrush(Color.Parse(revolutions[1])),
                                          1,
                                          new ImmutableDashStyle([5, 4], 0));
        PeakBrush      = new ImmutableSolidColorBrush(Color.Parse(revolutions[2]));
        IndexPen       = new ImmutablePen(MutedInk, 1, new ImmutableDashStyle([6, 4], 0));
        CrosshairPen   = new ImmutablePen(MutedInk, 1, new ImmutableDashStyle([2, 3], 0));
        Overlay        = new ImmutableSolidColorBrush(Color.Parse(surface), 0.92);
        Revolutions    = new Color[revolutions.Length];
        RevolutionPens = new IPen[revolutions.Length];

        for(int i = 0; i < revolutions.Length; i++)
        {
            Revolutions[i]    = Color.Parse(revolutions[i]);
            RevolutionPens[i] = new ImmutablePen(new ImmutableSolidColorBrush(Revolutions[i]), 1.5, null,
                                                 PenLineCap.Round, PenLineJoin.Round);
        }
    }

    public ImmutableSolidColorBrush Surface        { get; }
    public ImmutableSolidColorBrush PrimaryInk     { get; }
    public ImmutableSolidColorBrush SecondaryInk   { get; }
    public ImmutableSolidColorBrush MutedInk       { get; }
    public ImmutableSolidColorBrush PeakBrush      { get; }
    public ImmutableSolidColorBrush Overlay        { get; }
    public IPen                     GridPen        { get; }
    public IPen                     FramePen       { get; }
    public IPen                     BandPen        { get; }
    public IPen                     IndexPen       { get; }
    public IPen                     CrosshairPen   { get; }
    public Color[]                  Revolutions    { get; }
    public IPen[]                   RevolutionPens { get; }

    /// <summary>Palette for a theme</summary>
    public static FluxPalette For(ThemeVariant variant)
    {
        return variant == ThemeVariant.Dark ? Dark : Light;
    }

    /// <summary>Colour of a revolution, repeated when there are more revolutions than colours</summary>
    public Color RevolutionColor(int revolution)
    {
        return Revolutions[revolution % Revolutions.Length];
    }

    /// <summary>Pen of a revolution</summary>
    public IPen RevolutionPen(int revolution)
    {
        return RevolutionPens[revolution % RevolutionPens.Length];
    }

    /// <summary>Brush of a revolution with some opacity</summary>
    public IBrush RevolutionBrush(int revolution, double opacity)
    {
        return new ImmutableSolidColorBrush(RevolutionColor(revolution), opacity);
    }

    /// <summary>Text with the visualiser's font</summary>
    public static FormattedText Text(string text, IBrush brush)
    {
        return new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default,
                                 FONT_SIZE, brush);
    }
}