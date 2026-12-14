// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : SuperCardProDecode.cs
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

/// <summary>Decoding SuperCardPro images</summary>
[TestFixture]
public class SuperCardProDecode : FluxDecodeTest
{
    /// <inheritdoc />
    public override string DataFolder => Path.Combine(Consts.TestFilesRoot, "Media image formats", "SuperCardPro");

    /// <inheritdoc />
    /// <remarks>
    ///     The TRS-80 disk's IMD, from the same Internet Archive item, is of another copy: 174 of its 400 sectors differ
    ///     from those the flux reads right in a few bytes (the BIOS built for other addresses). The Brother disk's
    ///     image has sector 11 of track 77 as zeros, where the flux holds text ("CHECK CODE") its CRC accepts, read the
    ///     same on several revolutions; the images published of other Brother disks leave out the same sector.
    /// </remarks>
    public override IEnumerable<string> InexactReferences =>
        ["md1dd_trs80_model3_cpm.scp.lz", "mf1dd_gcr_brother_wp3400.scp.lz"];

    /// <inheritdoc />
    public override IEnumerable<string> Images() => Find("*.scp.lz");
}