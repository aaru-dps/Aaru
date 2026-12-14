// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : SectorViewer.axaml.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : GUI windows.
//
// --[ Description ] ----------------------------------------------------------
//
//     Sector viewer window.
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

using Aaru.CommonTypes.Interfaces;
using Aaru.Gui.ViewModels.Windows;
using Avalonia.Controls;

namespace Aaru.Gui.Views.Windows;

/// <summary>Shows the sectors of a floppy track with their status, data and how each revolution read them</summary>
public sealed partial class SectorViewer : Window
{
    /// <summary>Creates the window; the data context is set by the caller or by <see cref="Open" /></summary>
    public SectorViewer()
    {
        InitializeComponent();
    }

    /// <summary>Creates, shows and returns the sector viewer of a track</summary>
    /// <param name="owner">Window that owns it</param>
    /// <param name="image">The image</param>
    /// <param name="head">Physical head</param>
    /// <param name="track">Physical track</param>
    /// <param name="subTrack">Quarter or half step, 0 normally</param>
    /// <returns>The window, whose <see cref="DataContext" /> is a <see cref="SectorViewerViewModel" /></returns>
    public static SectorViewer Open(Window owner, IBaseImage image, uint head, ushort track, byte subTrack)
    {
        SectorViewer window = new()
        {
            DataContext = new SectorViewerViewModel(image, head, track, subTrack)
        };

        if(owner is null)
            window.Show();
        else
            window.Show(owner);

        return window;
    }
}