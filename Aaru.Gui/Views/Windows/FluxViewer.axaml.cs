// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FluxViewer.axaml.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : GUI windows.
//
// --[ Description ] ----------------------------------------------------------
//
//     Flux visualiser window.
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

using Aaru.CommonTypes.Interfaces;
using Aaru.Gui.ViewModels.Windows;
using Avalonia.Controls;

namespace Aaru.Gui.Views.Windows;

/// <summary>Flux visualiser: histogram, intervals against time and disc view of a track of a flux image</summary>
public sealed partial class FluxViewer : Window
{
    public FluxViewer()
    {
        InitializeComponent();

        Histogram.HoverChanged += (_, _) => SetHover(Histogram.HoverText);
        TimePlot.HoverChanged  += (_, _) => SetHover(TimePlot.HoverText);
        Polar.HoverChanged     += (_, _) => SetHover(Polar.HoverText);
    }

    void SetHover(string text)
    {
        if(DataContext is FluxViewerViewModel vm) vm.HoverText = text;
    }

    /// <summary>Opens the flux of a track of an image in a new window</summary>
    /// <param name="owner">Window the new one belongs to</param>
    /// <param name="image">Image, it must implement <see cref="IFluxImage" />; if it does not hold flux the window says so</param>
    /// <param name="head">Head</param>
    /// <param name="track">Track</param>
    /// <param name="subTrack">Sub-track</param>
    /// <returns>The window, already shown</returns>
    public static FluxViewer Open(Window owner, IBaseImage image, uint head, ushort track, byte subTrack)
    {
        FluxViewer window = new() { DataContext = new FluxViewerViewModel(image, head, track, subTrack) };

        if(owner is null)
            window.Show();
        else
            window.Show(owner);

        return window;
    }
}