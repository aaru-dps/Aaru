// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Identify.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Identifies Catweasel raw capture sets.
//
// --[ License ] --------------------------------------------------------------
//
//     This library is free software; you can redistribute it and/or modify
//     it under the terms of the GNU Lesser General Public License as
//     published by the Free Software Foundation; either version 2.1 of the
//     License, or (at your option) any later version.
//
//     This library is distributed in the hope that it will be useful, but
//     WITHOUT ANY WARRANTY; without even the implied warranty of
//     MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU
//     Lesser General Public License for more details.
//
//     You should have received a copy of the GNU Lesser General Public
//     License along with this library; if not, see <http://www.gnu.org/licenses/>.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/

using System.Text.RegularExpressions;
using Aaru.CommonTypes.Interfaces;

namespace Aaru.Images;

public sealed partial class CatweaselRaw
{
    /// <summary>Name of a capture: side, track and read</summary>
    static readonly Regex _name = new("^C_S(?<side>\\d)T(?<track>\\d{2})\\.(?<read>\\d{3})$",
                                      RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Name of a capture in a folder, compressed or not</summary>
    static readonly Regex _fileName =
        new("^C_S(?<side>\\d)T(?<track>\\d{2})\\.(?<read>\\d{3})(\\.(gz|lz|xz|bz2|zst|zstd))?$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

#region IFluxImage Members

    /// <inheritdoc />
    public bool Identify(IFilter imageFilter)
    {
        // The files have no header: only their names tell them, and a capture holds at least one transition
        return _name.IsMatch(imageFilter.Filename ?? "") && imageFilter.DataForkLength > 0;
    }

#endregion
}