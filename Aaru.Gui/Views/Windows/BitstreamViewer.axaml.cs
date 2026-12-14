// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : DpmViewer.axaml.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : GUI windows.
//
// --[ Description ] ----------------------------------------------------------
//
//     Bitstream visualiser window.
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
using Aaru.CommonTypes.Interfaces;
using Aaru.Gui.Controls;
using Aaru.Gui.ViewModels.Windows;
using Aaru.Gui.Localization;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Controls.Primitives;

namespace Aaru.Gui.Views.Windows;

/// <summary>
///     Shows the cells of a track of an image, with clock and data, the sync marks and fields in colour, weak cells and
///     the agreement of revolutions
/// </summary>
public sealed partial class BitstreamViewer : Window
{
    bool _updatingScroll;

    /// <summary>Creates the window; give it a <see cref="BitstreamViewerViewModel" /> as its data context</summary>
    public BitstreamViewer()
    {
        InitializeComponent();

        Cells.ViewChanged         += (_, _) => UpdateView();
        Cells.HoveredCellChanged  += (_, _) => UpdateHover();
        Cells.PropertyChanged     += (_, e) =>
        {
            if(e.Property == BitstreamCellView.SelectedCellProperty) UpdateHover();
        };
        Strip.NavigateRequested   += (_, cell) => Cells.GoToCell(cell, false);
        Scroll.ValueChanged       += OnScroll;
    }

    /// <summary>Opens the bitstream visualiser on a track of an image</summary>
    /// <param name="owner">Window that owns it</param>
    /// <param name="image">Image, which holds a bitstream or flux for the track</param>
    /// <param name="head">Physical head</param>
    /// <param name="track">Physical track</param>
    /// <param name="subTrack">Quarter or half step, 0 normally</param>
    /// <returns>The window, shown</returns>
    public static BitstreamViewer Open(Window owner, IBaseImage image, uint head, ushort track, byte subTrack)
    {
        BitstreamViewer window = new()
        {
            DataContext = new BitstreamViewerViewModel(image, head, track, subTrack)
        };

        if(owner != null)
            window.Show(owner);
        else
            window.Show();

        return window;
    }

    /// <inheritdoc />
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        if(DataContext is not BitstreamViewerViewModel vm) return;

        vm.GoToRequested += (_, request) => Cells.GoToCell(request.cell, request.select);

        vm.ZoomRequested += (_, action) =>
        {
            switch(action)
            {
                case BitstreamZoomAction.In:
                    Cells.ZoomBy(1.5);

                    break;
                case BitstreamZoomAction.Out:
                    Cells.ZoomBy(1 / 1.5);

                    break;
                default:
                    Cells.FitTrack();

                    break;
            }
        };

        vm.PropertyChanged += (_, args) =>
        {
            // A new track starts zoomed on its cells
            if(args.PropertyName != nameof(BitstreamViewerViewModel.View) || vm.View is null) return;

            Cells.SetZoom(14);

            // Start at the first sector, a few bytes before it, as the first rows are usually a gap
            if(vm.View.Sectors.Count > 0)
                Cells.GoToCell(Math.Max(0, vm.View.Sectors[0].FirstCell % vm.View.Length - 128), false);
        };
    }

    void OnGoToKeyDown(object sender, KeyEventArgs e)
    {
        if(e.Key != Key.Enter || DataContext is not BitstreamViewerViewModel vm) return;

        vm.GoToCommand.Execute(null);
        e.Handled = true;
    }

    void OnScroll(object sender, RangeBaseValueChangedEventArgs e)
    {
        if(_updatingScroll) return;

        Cells.ScrollToRow((long)Math.Round(e.NewValue));
    }

    /// <summary>Brings the scroll bar, the strip and the status line up with what the cell view shows</summary>
    void UpdateView()
    {
        if(DataContext is not BitstreamViewerViewModel vm) return;

        _updatingScroll = true;

        long max = Math.Max(0, Cells.RowCount - Cells.VisibleRows);

        Scroll.Maximum         = max;
        Scroll.Minimum         = 0;
        Scroll.ViewportSize    = Cells.VisibleRows;
        Scroll.LargeChange     = Math.Max(1, Cells.VisibleRows - 1);
        Scroll.SmallChange     = 1;
        Scroll.Value           = Cells.TopRow;
        _updatingScroll        = false;

        Strip.ViewFirst = Cells.FirstVisibleCell;
        Strip.ViewLast  = Math.Max(Cells.FirstVisibleCell, Cells.LastVisibleCell);

        vm.ViewText = vm.View is null
                          ? ""
                          : string.Format(GUIBitstreamViewer.View_Pixels_per_cell_0, Cells.CellWidth) + " · " +
                            string.Format(GUIBitstreamViewer.View_Showing_0_1, Cells.FirstVisibleCell,
                                          Cells.LastVisibleCell);
    }

    /// <summary>Shows what is under the pointer, or what is picked when it is over nothing</summary>
    void UpdateHover()
    {
        if(DataContext is not BitstreamViewerViewModel vm) return;

        long cell = Cells.HoveredCell >= 0 ? Cells.HoveredCell : Cells.SelectedCell;

        vm.HoverText = vm.Describe(cell);
    }
}