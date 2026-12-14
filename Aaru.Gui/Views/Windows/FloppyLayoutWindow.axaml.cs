// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FloppyLayoutWindow.axaml.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : GUI windows.
//
// --[ Description ] ----------------------------------------------------------
//
//     Window that shows the address mappings of a floppy image.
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
using Aaru.Core.Image;
using Avalonia.Controls;

namespace Aaru.Gui.Views.Windows;

/// <summary>
///     Window that shows how the sectors of a floppy image are addressed: its address mappings, skew tables and piece
///     tables
/// </summary>
public sealed partial class FloppyLayoutWindow : Window
{
    /// <summary>Creates the window</summary>
    public FloppyLayoutWindow()
    {
        InitializeComponent();
    }

    /// <summary>Opens the layout of a floppy image in a new window</summary>
    /// <param name="owner">Window the new one belongs to</param>
    /// <param name="image">The image, it must be a floppy image</param>
    /// <returns>The window, already shown, or <c>null</c> if the image is not a floppy image</returns>
    public static FloppyLayoutWindow Open(Window owner, IBaseImage image)
    {
        if(image is not IFloppyImage floppy) return null;

        FloppyLayoutWindow window = new()
        {
            DataContext = FloppyLayoutTables.FromImage(floppy)
        };

        if(owner is null)
            window.Show();
        else
            window.Show(owner);

        return window;
    }
}