// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : DiscFerretDecode.cs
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
using NUnit.Framework;

namespace Aaru.Tests.Images;

/// <summary>Decoding DiscFerret images</summary>
/// <remarks>
///     The Intel 8" disks are each captured at 25, 50 and 100 MHz (<c>name.25.dfi</c>, <c>name.50.dfi</c>,
///     <c>name.100.dfi</c>), the clock to be inferred by the plugin; their sector images go in the reference folder
///     once per clock, named as the image they are checked against (<c>name.25.img</c>).
/// </remarks>
[TestFixture]
public class DiscFerretDecode : FluxDecodeTest
{
    /// <inheritdoc />
    public override string DataFolder => Path.Combine(Consts.TestFilesRoot, "Media image formats", "DiscFerret");

    /// <inheritdoc />
    public override IEnumerable<string> Images() => [.. Find("*.dfi"), .. Find("*.dfi.lz")];
}