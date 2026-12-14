// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : DiscViewWindow.axaml.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : GUI windows.
//
// --[ Description ] ----------------------------------------------------------
//
//     Window that shows a disc view.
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

using System.Collections.Generic;
using Aaru.Gui.ViewModels.Panels;
using Aaru.Gui.Views.Panels;
using Avalonia.Controls;

namespace Aaru.Gui.Views.Windows;

/// <summary>
///     Window that shows the disc view of a floppy disk: the rings of its tracks, layers, caption, legend and export.
///     The view model is the one of the window that dumps or decodes, so the view fills as tracks are dumped.
/// </summary>
public sealed partial class DiscViewWindow : Window
{
    static readonly Dictionary<DiscViewPaneViewModel, DiscViewWindow> _open = [];

    /// <summary>Creates the window</summary>
    public DiscViewWindow()
    {
        InitializeComponent();
    }

    /// <summary>Opens the disc view of a view model in a window; if it is already open it is brought forward</summary>
    /// <param name="owner">Window the new one belongs to</param>
    /// <param name="model">The view model of the pane to show</param>
    /// <returns>The window, already shown</returns>
    public static DiscViewWindow Open(Window owner, DiscViewPaneViewModel model)
    {
        if(_open.TryGetValue(model, out DiscViewWindow existing))
        {
            existing.Activate();

            return existing;
        }

        DiscViewWindow window = new();

        window.Host.Content = new DiscViewPane
        {
            DataContext = model
        };

        _open[model] = window;
        window.Closed += (_, _) => _open.Remove(model);

        if(owner is null)
            window.Show();
        else
            window.Show(owner);

        return window;
    }
}