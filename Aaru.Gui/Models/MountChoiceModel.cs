// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : MountChoiceModel.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : GUI data models.
//
// --[ Description ] ----------------------------------------------------------
//
//     Contains a choice to mount a filesystem with, as a namespace or an encoding.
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

using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Aaru.Gui.Models;

/// <summary>A namespace or encoding a filesystem can be mounted with</summary>
public sealed partial class MountChoiceModel : ObservableObject
{
    [ObservableProperty]
    bool _isChecked;

    /// <summary>Name of the namespace or encoding, <c>null</c> for the plugin's default</summary>
    public string Name { get; init; }

    /// <summary>Text shown in the menu</summary>
    public string Header { get; init; }

    /// <summary>Filesystem this choice belongs to</summary>
    public FileSystemModel FileSystem { get; init; }

    /// <summary>Command that mounts the filesystem again with this choice</summary>
    public ICommand Command { get; init; }
}