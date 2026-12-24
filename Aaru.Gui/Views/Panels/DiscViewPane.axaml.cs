// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : DiscViewPane.axaml.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : GUI panel.
//
// --[ Description ] ----------------------------------------------------------
//
//     Disc view pane.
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

using Aaru.Gui.ViewModels.Panels;
using Avalonia.Interactivity;
using Avalonia.Controls;

namespace Aaru.Gui.Views.Panels;

/// <summary>Pane that shows a disc view with its layers, caption, legend and export</summary>
public sealed partial class DiscViewPane : UserControl
{
    /// <summary>Creates the pane</summary>
    public DiscViewPane()
    {
        InitializeComponent();

        Disc.TrackRequested += (_, e) => (DataContext as DiscViewPaneViewModel)?.OpenTrack(e);
    }

    void OnResetClick(object sender, RoutedEventArgs e) => Disc.ResetView();
}