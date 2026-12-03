// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : AFF.cs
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

using System.IO;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Interfaces;
using Aaru.Images;
using NUnit.Framework;

namespace Aaru.Tests.Images;

[TestFixture]
public class AFF : BlockMediaImageTest
{
    const string MD5 = "a4aa03eade47646576d6bf503c7cf2d7";

    public override string      DataFolder => Path.Combine(Consts.TestFilesRoot, "Media image formats", "AFFLIB");
    public override IMediaImage Plugin     => new Aff();

    public override BlockImageTestExpected[] Tests =>
    [
        new()
        {
            TestFile   = "aff_zlib.aff",
            MediaType  = MediaType.GENERIC_HDD,
            Sectors    = 6151,
            SectorSize = 512,
            Md5        = MD5
        },
        new()
        {
            TestFile   = "aff_lzma.aff",
            MediaType  = MediaType.GENERIC_HDD,
            Sectors    = 6151,
            SectorSize = 512,
            Md5        = MD5
        },
        new()
        {
            TestFile   = "aff_none.aff",
            MediaType  = MediaType.GENERIC_HDD,
            Sectors    = 6151,
            SectorSize = 512,
            Md5        = MD5
        },
        new()
        {
            TestFile   = Path.Combine("aff_split.afd", "file_000.aff"),
            MediaType  = MediaType.GENERIC_HDD,
            Sectors    = 6151,
            SectorSize = 512,
            Md5        = MD5
        },
        new()
        {
            TestFile   = "aff_meta.afm",
            MediaType  = MediaType.GENERIC_HDD,
            Sectors    = 6151,
            SectorSize = 512,
            Md5        = MD5
        }
    ];
}