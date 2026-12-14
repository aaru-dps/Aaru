// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : SectorViewerReadModel.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : GUI models.
//
// --[ Description ] ----------------------------------------------------------
//
//     A revolution's read of a sector, in the sector viewer.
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

namespace Aaru.Gui.Models;

/// <summary>How one revolution read the selected sector, as text</summary>
public sealed class SectorViewerReadModel
{
    /// <summary>Revolution</summary>
    public string Revolution { get; init; }

    /// <summary>Capture it comes from and its number in it</summary>
    public string Capture { get; init; }

    /// <summary>What it read</summary>
    public string Read { get; init; }

    /// <summary>Decoder that read it</summary>
    public string Decoder { get; init; }

    /// <summary>Whether the sector's data are this revolution's</summary>
    public string Kept { get; init; }
}