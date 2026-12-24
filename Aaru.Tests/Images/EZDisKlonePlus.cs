// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : EZDisKlonePlus.cs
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
using NUnit.Framework;

namespace Aaru.Tests.Images;

[TestFixture]
public class EzDisKlonePlus : BlockMediaImageTest
{
    public override string DataFolder =>
        Path.Combine(Consts.TestFilesRoot, "Media image formats", "EZ-DisKlone Plus");

    public override IMediaImage Plugin => new Aaru.Images.EzDisKlonePlus();

    public override BlockImageTestExpected[] Tests =>
    [
        new()
        {
            TestFile   = "2-1.FDF",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 2880,
            SectorSize = 512,
            Md5        = "e42d7ade0ebafacb00afae75c2cb9c02"
        },
        new()
        {
            TestFile   = "32-01.FDF",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 2880,
            SectorSize = 512,
            Md5        = "b81012bb97f893d0ebac0f62ff4840ab"
        },
        new()
        {
            TestFile   = "32-04.FDF",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 2880,
            SectorSize = 512,
            Md5        = "120847f9f364c4a0e179185f4fad2bce"
        },
        new()
        {
            TestFile   = "92-7.FDF",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 2880,
            SectorSize = 512,
            Md5        = "a99dc6123f0707067df8827aac499f85"
        },
        new()
        {
            TestFile   = "112-1.FDF",
            MediaType  = MediaType.DOS_35_DS_DD_9,
            Sectors    = 1440,
            SectorSize = 512,
            Md5        = "a7ed71f3c5b8d875aac40abb21179492"
        },
        new()
        {
            TestFile   = "126-1.FDF",
            MediaType  = MediaType.DOS_35_DS_DD_9,
            Sectors    = 1440,
            SectorSize = 512,
            Md5        = "1e181783f280d19472f3841263380f8a"
        },
        new()
        {
            TestFile   = "126-2.FDF",
            MediaType  = MediaType.DOS_35_DS_DD_9,
            Sectors    = 1440,
            SectorSize = 512,
            Md5        = "0a543692890ee03978c86e7da280a699"
        },
        new()
        {
            TestFile   = "353-6.FDF",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 2880,
            SectorSize = 512,
            Md5        = "794b518c6ee6951cba9d212b430ec785"
        },
        new()
        {
            TestFile   = "353-7.FDF",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 2880,
            SectorSize = 512,
            Md5        = "1f6a2992ae93d592e0af0646a3e7b005"
        },
        new()
        {
            TestFile   = "797.FDF",
            MediaType  = MediaType.DOS_35_DS_DD_9,
            Sectors    = 1440,
            SectorSize = 512,
            Md5        = "a621bb67c05e2f77ebfe5fe451c51d22"
        },
        new()
        {
            TestFile   = "878.FDF",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 2880,
            SectorSize = 512,
            Md5        = "186b9c07d16146c364e7d2930bc03083"
        },
        new()
        {
            TestFile   = "902-2.FDF",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 2880,
            SectorSize = 512,
            Md5        = "8b8df68cf9ecde814ed08e2b7f2e39d4"
        },
        new()
        {
            TestFile   = "1193.FDF",
            MediaType  = MediaType.DOS_35_DS_DD_9,
            Sectors    = 1440,
            SectorSize = 512,
            Md5        = "d91a136fef0beb72de00e80e4dc13449"
        },
        new()
        {
            TestFile   = "1233-4.FDF",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 2880,
            SectorSize = 512,
            Md5        = "f77cc529e28dc1e564e94c34b378d301"
        },
        new()
        {
            TestFile   = "1233-5.FDF",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 2880,
            SectorSize = 512,
            Md5        = "2ac55fea7e055c227f73f3ab7144ed84"
        },
        new()
        {
            TestFile   = "1233-6.FDF",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 2880,
            SectorSize = 512,
            Md5        = "037613245a09f70691d5293e8d607ac8"
        },
        new()
        {
            TestFile   = "1285-5.FDF",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 2880,
            SectorSize = 512,
            Md5        = "10ea26c56606367eebee751d997f4830"
        },
        new()
        {
            TestFile   = "1344-3.FDF",
            MediaType  = MediaType.DOS_35_DS_DD_9,
            Sectors    = 1440,
            SectorSize = 512,
            Md5        = "503c7326a27bb4b48550fbdeadff109a"
        },
        new()
        {
            TestFile   = "1348-5.FDF",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 2880,
            SectorSize = 512,
            Md5        = "da21836df17e1f38ef596871aa5484b9"
        },
        new()
        {
            TestFile   = "1364-5.FDF",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 2880,
            SectorSize = 512,
            Md5        = "eecdd52ee54dc472951de2af218d4e18"
        },
        new()
        {
            TestFile   = "1389-5.FDF",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 2880,
            SectorSize = 512,
            Md5        = "f20e493604e6178429745d3caea6d0ee"
        },
        new()
        {
            TestFile   = "1414-1.FDF",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 2880,
            SectorSize = 512,
            Md5        = "45b19524799b78a98c9c48162b381e39"
        },
        new()
        {
            TestFile   = "1417-1.FDF",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 2880,
            SectorSize = 512,
            Md5        = "24fe0cbcc14cb7f5478b2d5f23591edb"
        },
        new()
        {
            TestFile   = "1432.FDF",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 2880,
            SectorSize = 512,
            Md5        = "c5ca38c5da5fd438065467e7bfd21a0d"
        },
        new()
        {
            TestFile   = "1567-2.FDF",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 2880,
            SectorSize = 512,
            Md5        = "1403f57f1e2d3c4481f23d19243e5d1e"
        },
        new()
        {
            TestFile   = "D160.FDF",
            MediaType  = MediaType.DOS_525_SS_DD_8,
            Sectors    = 320,
            SectorSize = 512,
            Md5        = "6ef5380d78725e3ee0f78c1d8bc3775c"
        },
        new()
        {
            TestFile   = "D180.FDF",
            MediaType  = MediaType.DOS_525_SS_DD_9,
            Sectors    = 360,
            SectorSize = 512,
            Md5        = "fc56529389e28dea511de5eb990cc7cb"
        },
        new()
        {
            TestFile   = "D320.FDF",
            MediaType  = MediaType.DOS_525_DS_DD_8,
            Sectors    = 640,
            SectorSize = 512,
            Md5        = "ff13081981617024aaeded015cc96773"
        },
        new()
        {
            TestFile   = "D360.FDF",
            MediaType  = MediaType.DOS_525_DS_DD_9,
            Sectors    = 720,
            SectorSize = 512,
            Md5        = "3a99ece913e8008dd8cdeaa2188ab5b7"
        },
        new()
        {
            TestFile   = "D720.FDF",
            MediaType  = MediaType.DOS_35_DS_DD_9,
            Sectors    = 1440,
            SectorSize = 512,
            Md5        = "095540ccfb229dbba69c8bc82f5c1776"
        },
        new()
        {
            TestFile   = "D1200.FDF",
            MediaType  = MediaType.DOS_525_HD,
            Sectors    = 2400,
            SectorSize = 512,
            Md5        = "7fa0bc80d0ffdf33ca831088f0f1a764"
        },
        new()
        {
            TestFile   = "D1440.FDF",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 2880,
            SectorSize = 512,
            Md5        = "73f7b656de4c6add5aa9fc4351d63c4b"
        },
        new()
        {
            TestFile   = "D1440B.FDF",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 2880,
            SectorSize = 512,
            Md5        = "17fc0f55bf959529d3c9f6ba4e0356dd"
        }
    ];
}