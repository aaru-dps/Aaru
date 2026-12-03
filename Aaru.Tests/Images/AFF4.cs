// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : AFF4.cs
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

/// <summary>Tests with the AFF4 reference images, and images written by pyaff4 with each compression</summary>
[TestFixture]
public class AFF4 : BlockMediaImageTest
{
    public override string      DataFolder => Path.Combine(Consts.TestFilesRoot, "Media image formats", "AFF4");
    public override IMediaImage Plugin     => new Aff4();

    public override BlockImageTestExpected[] Tests =>
    [
        new()
        {
            TestFile   = "Base-Linear.aff4",
            MediaType  = MediaType.GENERIC_HDD,
            Sectors    = 524288,
            SectorSize = 512,
            Md5        = "dd6dbda282e27fd0d196abd95f5c3e58"
        },
        new()
        {
            TestFile   = "Base-Linear-ReadError.aff4",
            MediaType  = MediaType.GENERIC_HDD,
            Sectors    = 524288,
            SectorSize = 512,
            Md5        = "1f1ae18d3610d3b4ad2d705e3af42f19"
        },
        new()
        {
            TestFile   = "Base-Allocated.aff4",
            MediaType  = MediaType.GENERIC_HDD,
            Sectors    = 524288,
            SectorSize = 512,
            Md5        = "54a02991ff289c238570893e2e16df86"
        },
        new()
        {
            TestFile   = "Base-Linear.af4",
            MediaType  = MediaType.GENERIC_HDD,
            Sectors    = 524288,
            SectorSize = 512,
            Md5        = "d87230b5905109efdf7b0776a37fa6b4"
        },
        new()
        {
            TestFile   = "pyaff4_zlib.aff4",
            MediaType  = MediaType.GENERIC_HDD,
            Sectors    = 6151,
            SectorSize = 512,
            Md5        = "a4aa03eade47646576d6bf503c7cf2d7"
        },
        new()
        {
            TestFile   = "pyaff4_lz4.aff4",
            MediaType  = MediaType.GENERIC_HDD,
            Sectors    = 6151,
            SectorSize = 512,
            Md5        = "a4aa03eade47646576d6bf503c7cf2d7"
        },
        new()
        {
            TestFile   = "pyaff4_snappy.aff4",
            MediaType  = MediaType.GENERIC_HDD,
            Sectors    = 6151,
            SectorSize = 512,
            Md5        = "a4aa03eade47646576d6bf503c7cf2d7"
        },
        new()
        {
            TestFile   = "pyaff4_stored.aff4",
            MediaType  = MediaType.GENERIC_HDD,
            Sectors    = 6151,
            SectorSize = 512,
            Md5        = "a4aa03eade47646576d6bf503c7cf2d7"
        }
    ];
}