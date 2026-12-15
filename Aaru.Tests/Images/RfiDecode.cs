// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : RfiDecode.cs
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

/// <summary>Decoding bbc-fdc Raw Flux Images</summary>
/// <remarks>
///     bbc-fdc captures each track for three revolutions starting at an index pulse; its sector images, where they
///     exist, go in the reference folder named as the image they are checked against.
/// </remarks>
[TestFixture]
public class RfiDecode : FluxDecodeTest
{
    /// <inheritdoc />
    public override string DataFolder => Path.Combine(Consts.TestFilesRoot, "Media image formats", "bbc-fdc");

    /// <inheritdoc />
    public override IEnumerable<string> Images() => [.. Find("*.rfi"), .. Find("*.rfi.lz")];
}