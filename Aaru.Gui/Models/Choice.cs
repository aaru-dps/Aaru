// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Choice.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : GUI models.
//
// --[ Description ] ----------------------------------------------------------
//
//     A value a combo box offers, with the text that names it.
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

/// <summary>A value a combo box offers, with the text that names it</summary>
/// <param name="Label">Text shown</param>
/// <param name="Value">The value</param>
/// <typeparam name="T">Type of the value</typeparam>
public sealed record Choice<T>(string Label, T Value)
{
    /// <inheritdoc />
    public override string ToString() => Label;
}