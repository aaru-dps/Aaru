// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : DiscViewModels.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Text User Interface.
//
// --[ License ] --------------------------------------------------------------
//
//     This program is free software: you can redistribute it and/or modify
//     it under the terms of the GNU General Public License as
//     published by the Free Software Foundation, either version 3 of the
//     License, or (at your option) any later version.
//
//     This program is distributed in the hope that it will be useful,
//     but WITHOUT ANY WARRANTY; without even the implied warranty of
//     MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
//     GNU General Public License for more details.
//
//     You should have received a copy of the GNU General Public License
//     along with this program.  If not, see <http://www.gnu.org/licenses/>.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/

using Aaru.Core.Graphics;
using Avalonia.Media;

namespace Aaru.Tui.Models;

/// <summary>A side of a floppy disc view, with its caption</summary>
public sealed class DiscSideModel
{
    /// <summary>The side</summary>
    public DiscViewSide? Side { get; init; }

    /// <summary>Rings of the view the side is of</summary>
    public int Rings { get; init; }

    /// <summary>Its caption, a line each</summary>
    public required string Caption { get; init; }
}

/// <summary>An entry of the legend of a floppy disc view: a colour and what it means</summary>
public sealed class DiscLegendModel
{
    /// <summary>The colour</summary>
    public required IBrush Brush { get; init; }

    /// <summary>What it means</summary>
    public required string Name { get; init; }
}