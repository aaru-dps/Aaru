// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : STREAM.cs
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
using System.Linq;
using System.IO;
using NUnit.Framework;

namespace Aaru.Tests.Images.KryoFlux;

/// <summary>Decoding KryoFlux stream sets: the corpus dumps, the Gotek fixtures and real disks</summary>
[TestFixture]
public class STREAM : FluxDecodeTest
{
    /// <inheritdoc />
    public override string DataFolder => Path.Combine(Consts.TestFilesRoot, "Media image formats", "KryoFlux", "STREAM");

    /// <inheritdoc />
    public override string ReferenceFolder => Path.Combine(Consts.TestFilesRoot, "Media image formats", "KryoFlux", "raw");

    /// <inheritdoc />
    protected override string SetPattern => "*.raw";

    /// <inheritdoc />
    /// <inheritdoc />
    /// <remarks>
    ///     The sector image of md1sd_8_ibm3740_dfusax, from the same Internet Archive item, is incomplete: 1,993 of the
    ///     disk's 2,002 sectors, and what it holds of tracks 70 to 74 is not what is on them
    /// </remarks>
    public override IEnumerable<string> InexactReferences =>
    [
        // Short of a full 8" disk: 1,993, 1,998 and 1,999 of its 2,002 sectors
        "md1sd_8_ibm3740_dfusax", "md1sd_8_ibm3740_saxap", "md1sd_8_ibm3740_soucom",

        // A single-sided reference of a double-sided disk
        "md2sd_bbc_dfs_viglen",

        // DTC's own image of the disk: zeros for tracks 2 and 4, and disk bytes, not sector data, on tracks 5 to 7,
        // where the flux reads 31 sectors whose checksums pass on more than one revolution
        "md1dd_gcr_apple2_peanuts_maze_marathon_b"
    ];

    /// <remarks>
    ///     gotek_DSKA0062 is left out: the Gotek gave no index for its ED image, so DTC stopped after a few kilobytes,
    ///     with no stream end; it is a fixture of the no-index case for the dumper, not one to decode
    /// </remarks>
    public override IEnumerable<string> Images() =>
        Find("*.raw", true).Where(static i => i != "gotek_DSKA0062");
}