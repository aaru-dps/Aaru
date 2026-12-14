// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : SectorViewerRowModel.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : GUI models.
//
// --[ Description ] ----------------------------------------------------------
//
//     A sector row of the sector viewer.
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

using Aaru.Core.Image.SectorView;
using Avalonia.Media;

namespace Aaru.Gui.Models;

/// <summary>A sector of the track listed in the sector viewer, its columns as text</summary>
public sealed class SectorViewerRowModel
{
    /// <summary>The sector and its provenance</summary>
    public SectorViewRow Row { get; init; }

    /// <summary>Position in the track, from 1</summary>
    public string Slot { get; init; }

    /// <summary>ID field as recorded: cylinder/head/sector/size code</summary>
    public string Id { get; init; }

    /// <summary>Status, with the risk of a reconstructed sector</summary>
    public string Status { get; init; }

    /// <summary>Flags of the sector</summary>
    public string Flags { get; init; }

    /// <summary>Kind of address</summary>
    public string Address { get; init; }

    /// <summary>State of the ID and data CRCs</summary>
    public string Crc { get; init; }

    /// <summary>ID field position, in cells from the index</summary>
    public string BitOffset { get; init; }

    /// <summary>Bytes of data</summary>
    public string Length { get; init; }

    /// <summary>Revolution and decoder the data come from</summary>
    public string Source { get; init; }

    /// <summary>Colour of the status</summary>
    public IBrush StatusBrush { get; init; }
}