// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FloppyBoardRows.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : GUI models.
//
// --[ Description ] ----------------------------------------------------------
//
//     Rows of the floppy board window.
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

namespace Aaru.Gui.Models;

/// <summary>A line of what a floppy board says of itself</summary>
/// <param name="Label">What it is</param>
/// <param name="Value">What it says</param>
public sealed record FloppyBoardInfoRow(string Label, string Value);

/// <summary>What a board finds on one of the select lines of its cable</summary>
/// <param name="Unit">Drive number</param>
/// <param name="Found">Whether a drive answers</param>
/// <param name="Rotation">Its rotation speed, if it has a disk spinning</param>
/// <param name="Disk">Whether the disk is write protected</param>
public sealed record FloppyDriveRow(string Unit, string Found, string Rotation, string Disk);