// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FdsStickDecode.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Aaru unit testing.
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

using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace Aaru.Tests.Images;

/// <summary>
///     Decoding FDSStick flux dumps of Famicom Disk System disks; the references in <c>raw/</c> are the disks'
///     <c>.fds</c> images, read through their plugin, a block a sector
/// </summary>
[TestFixture]
public class FdsStickDecode : FluxDecodeTest
{
    /// <inheritdoc />
    public override string DataFolder => Path.Combine(Consts.TestFilesRoot, "Media image formats", "FDSStick");

    /// <inheritdoc />
    /// <remarks>A disk of several sides is opened by its first one, which brings the others with it.</remarks>
    public override IEnumerable<string> Images() =>
        Find("*.raw*").Where(static f => !f.Contains(".decode.") && !Regex.IsMatch(f, @"-[B-Zb-z]\.raw"));
}