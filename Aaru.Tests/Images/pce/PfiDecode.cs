// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : PfiDecode.cs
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

namespace Aaru.Tests.Images.pce;

/// <summary>Decoding the PCE emulator's flux images of HxC's reference disks</summary>
[TestFixture]
public class PfiDecode : FluxDecodeTest
{
    /// <inheritdoc />
    public override string DataFolder => Path.Combine(Consts.TestFilesRoot, "Media image formats", "pce", "pfi");

    /// <inheritdoc />
    public override string ReferenceFolder => Path.Combine(Consts.TestFilesRoot, "Media image formats", "pce", "raw");

    /// <inheritdoc />
    /// <remarks>
    ///     The flux of these disks was captured at another time than the sector images in <c>raw</c>, which match the
    ///     PRI, PSI and DiskCopy images made with them: on mf1dd_gcr the flux holds text where they hold zeros, and the
    ///     others differ in a few bytes of their boot sectors and FATs
    /// </remarks>
    public override IEnumerable<string> InexactReferences =>
    [
        "mf1dd_gcr.pfi.lz", "mf2dd_gcr.pfi.lz", "mf2hd_xdf.pfi.lz", "mf2hd_2m.pfi.lz", "mf2hd_2m_max.pfi.lz",
        "mf2dd_fdformat_820.pfi.lz"
    ];

    /// <inheritdoc />
    public override IEnumerable<string> Images() => Find("*.pfi.lz");
}