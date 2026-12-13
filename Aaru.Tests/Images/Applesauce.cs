// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Applesauce.cs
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

/// <summary>Decoding Applesauce A2R images, version 2 and 3</summary>
[TestFixture]
public class Applesauce : FluxDecodeTest
{
    /// <inheritdoc />
    public override string DataFolder => Path.Combine(Consts.TestFilesRoot, "Media image formats", "Applesauce");

    /// <inheritdoc />
    /// <remarks>
    ///     The TI-99/4A references are cut short: 324 of 360 sectors, and sector 1 zeroed. The Atari 8-bit one holds the
    ///     sectors as Atari images do, not inverted as Atari drives write them on the disk, which the decoders do not
    ///     yet undo
    /// </remarks>
    public override IEnumerable<string> InexactReferences =>
    [
        "md1sd_ti99_data_disk.a2r.lz", "md1sd_ti99_diagnostics.a2r.lz", "md1dd_atari8_a2r2_dos25_enhanced.a2r.lz"
    ];

    /// <inheritdoc />
    public override IEnumerable<string> Images() => Find("*.a2r.lz");
}