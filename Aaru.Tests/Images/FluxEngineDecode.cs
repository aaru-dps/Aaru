// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FluxEngineDecode.cs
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

/// <summary>Decoding FluxEngine flux files, FL2 and SQLite</summary>
[TestFixture]
public class FluxEngineDecode : FluxDecodeTest
{
    /// <inheritdoc />
    public override string DataFolder => Path.Combine(Consts.TestFilesRoot, "Media image formats", "FluxEngine");

    /// <inheritdoc />
    /// <remarks>
    ///     The sector image of the Victor 9000 MS-DOS 1.25 disk holds a damaged copy of sector 14 of track 38: from
    ///     byte 141 on, bytes the flux reads as x86 code, its checksum passing on more than one revolution
    /// </remarks>
    public override IEnumerable<string> InexactReferences => ["md1dd_gcr_victor9k_msdos_hd_125.flux.lz"];

    /// <inheritdoc />
    public override IEnumerable<string> Images() => Find("*.flux.lz");
}