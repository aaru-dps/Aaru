// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : XPACK.cs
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
public class Xpack : BlockMediaImageTest
{
    public override string DataFolder => Path.Combine(Consts.TestFilesRoot, "Media image formats", "XPACK");

    public override IMediaImage Plugin => new Aaru.Images.Xpack();

    public override BlockImageTestExpected[] Tests =>
    [
        new()
        {
            TestFile   = "DSKA0009.XDI.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 2880,
            SectorSize = 512,
            Md5        = "95ea232f59e44db374b994cfe7f1c07f",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 2880
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0024.XDI.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 2880,
            SectorSize = 512,
            Md5        = "a92e393a079f43969e7a4474bc83b744",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 2880
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0030.XDI.lz",
            MediaType  = MediaType.ECMA_100,
            Sectors    = 1440,
            SectorSize = 512,
            Md5        = "5f164fa3010c767c663d396bb8aa489d",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 1440
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0035.XDI.lz",
            MediaType  = MediaType.DOS_525_SS_DD_8,
            Sectors    = 320,
            SectorSize = 512,
            Md5        = "6642c1a32d2c58e93481d664974fc202",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 320
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0036.XDI.lz",
            MediaType  = MediaType.DOS_525_SS_DD_8,
            Sectors    = 320,
            SectorSize = 512,
            Md5        = "846f01b8b60cb3c775bd66419e977926",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 320
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0037.XDI.lz",
            MediaType  = MediaType.DOS_525_SS_DD_9,
            Sectors    = 360,
            SectorSize = 512,
            Md5        = "5101f89850dc28efbcfb7622086a9ddf",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 360
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0038.XDI.lz",
            MediaType  = MediaType.DOS_525_SS_DD_9,
            Sectors    = 360,
            SectorSize = 512,
            Md5        = "8e570be2ed1f00ddea82e50a2d9c446a",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 360
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0039.XDI.lz",
            MediaType  = MediaType.DOS_35_SS_DD_8,
            Sectors    = 640,
            SectorSize = 512,
            Md5        = "abba2a1ddd60a649047a9c44d94bbeae",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 640
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0040.XDI.lz",
            MediaType  = MediaType.DOS_35_SS_DD_8,
            Sectors    = 640,
            SectorSize = 512,
            Md5        = "e3bc48bec81be5b35be73d41fdffd2ab",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 640
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0041.XDI.lz",
            MediaType  = MediaType.DOS_525_DS_DD_8,
            Sectors    = 640,
            SectorSize = 512,
            Md5        = "43b5068af9d016d1432eb2e12d2b802a",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 640
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0042.XDI.lz",
            MediaType  = MediaType.DOS_525_DS_DD_8,
            Sectors    = 640,
            SectorSize = 512,
            Md5        = "5bf2ad4dc300592604b6e32f8b8e2656",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 640
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0043.XDI.lz",
            MediaType  = MediaType.DOS_525_DS_DD_9,
            Sectors    = 720,
            SectorSize = 512,
            Md5        = "cb9a832ca6a4097b8ccc30d2108e1f7d"
        },
        new()
        {
            TestFile   = "DSKA0044.XDI.lz",
            MediaType  = MediaType.DOS_525_DS_DD_9,
            Sectors    = 720,
            SectorSize = 512,
            Md5        = "56d181a6bb8713e6b2854fe8887faab6"
        },
        new()
        {
            TestFile   = "DSKA0045.XDI.lz",
            MediaType  = MediaType.DOS_525_HD,
            Sectors    = 2400,
            SectorSize = 512,
            Md5        = "41aef7cff26aefda1add8d49c5b962c2",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 2400
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0046.XDI.lz",
            MediaType  = MediaType.DOS_525_HD,
            Sectors    = 2460,
            SectorSize = 512,
            Md5        = "2437c5f089f1cba3866b36360b016f16",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 2460
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0047.XDI.lz",
            MediaType  = MediaType.DOS_35_DS_DD_8,
            Sectors    = 1280,
            SectorSize = 512,
            Md5        = "bdaa8f17373b265830fdf3a06b794367",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 1280
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0048.XDI.lz",
            MediaType  = MediaType.ECMA_100,
            Sectors    = 1440,
            SectorSize = 512,
            Md5        = "629932c285478d0540ff7936aa008351",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 1440
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0049.XDI.lz",
            MediaType  = MediaType.DOS_35_DS_DD_9,
            Sectors    = 1476,
            SectorSize = 512,
            Md5        = "7a2abef5d4701e2e49abb05af8d4da50",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 1476
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0050.XDI.lz",
            MediaType  = MediaType.CBM_35_DD,
            Sectors    = 1600,
            SectorSize = 512,
            Md5        = "e3507522c914264f44fb2c92c3170c09",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 1600
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0051.XDI.lz",
            MediaType  = MediaType.FDFORMAT_35_DD,
            Sectors    = 1640,
            SectorSize = 512,
            Md5        = "824fe65dbb1a42b6b94f05405ef984f2",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 1640
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0052.XDI.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 2880,
            SectorSize = 512,
            Md5        = "1a8c2e78e7132cf9ba5d6c2b75876be0",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 2880
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0053.XDI.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 2952,
            SectorSize = 512,
            Md5        = "936b20bb0966fe693b4d5e2353e24846",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 2952
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0054.XDI.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 3200,
            SectorSize = 512,
            Md5        = "803b01a0b440c2837d37c21308f30cd5"
        },
        new()
        {
            TestFile   = "DSKA0055.XDI.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 3280,
            SectorSize = 512,
            Md5        = "aa0d31f914760cc4cde75479779ebed6",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 3280
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0056.XDI.lz",
            MediaType  = MediaType.DMF,
            Sectors    = 3360,
            SectorSize = 512,
            Md5        = "31269ed6464302ae26d22b7c87bceb23",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 3360
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0057.XDI.lz",
            MediaType  = MediaType.FDFORMAT_35_HD,
            Sectors    = 3444,
            SectorSize = 512,
            Md5        = "5e413433c54f48978d281c6e66d1106e",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 3444
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0058.XDI.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 3486,
            SectorSize = 512,
            Md5        = "4fc28b0128543b2eb70f6432c4c8a980",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 3486
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0059.XDI.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 3528,
            SectorSize = 512,
            Md5        = "24a7459d080cea3a60d131b8fd7dc5d1",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 3528
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0060.XDI.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 3570,
            SectorSize = 512,
            Md5        = "2031b1e16ee2defc0d15f732f633df33",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 3570
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0061.XDI.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 5100,
            SectorSize = 512,
            Md5        = "00f4fe2497b9b0eb3ae7af3707dc1a6b",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 5100
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0068.XDI.lz",
            MediaType  = MediaType.DOS_35_SS_DD_9,
            Sectors    = 720,
            SectorSize = 512,
            Md5        = "8f91482c56161ecbf5d86f42b03b9636",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 720
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0069.XDI.lz",
            MediaType  = MediaType.ECMA_100,
            Sectors    = 1440,
            SectorSize = 512,
            Md5        = "5fc19ca552b6db957061e9a1750394d2",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 1440
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0073.XDI.lz",
            MediaType  = MediaType.DOS_525_SS_DD_8,
            Sectors    = 320,
            SectorSize = 512,
            Md5        = "ce66e2a472d9a5badc7832df1dd4e90e",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 320
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0074.XDI.lz",
            MediaType  = MediaType.DOS_525_SS_DD_9,
            Sectors    = 360,
            SectorSize = 512,
            Md5        = "565d3c001cbb532154aa5d3c65b2439c",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 360
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0075.XDI.lz",
            MediaType  = MediaType.DOS_525_DS_DD_8,
            Sectors    = 640,
            SectorSize = 512,
            Md5        = "e60442c3ebd72c99bdd7545fdba59613",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 640
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0076.XDI.lz",
            MediaType  = MediaType.DOS_525_DS_DD_9,
            Sectors    = 720,
            SectorSize = 512,
            Md5        = "058a33a129539285c9b64010496af52f",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 720
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0077.XDI.lz",
            MediaType  = MediaType.DOS_525_DS_DD_9,
            Sectors    = 800,
            SectorSize = 512,
            Md5        = "0726ecbc38965d30a6222c3e74cd1aa3",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 800
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0080.XDI.lz",
            MediaType  = MediaType.ECMA_100,
            Sectors    = 1440,
            SectorSize = 512,
            Md5        = "c38d69ac88520f14fcc6d6ced22b065d",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 1440
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0081.XDI.lz",
            MediaType  = MediaType.CBM_35_DD,
            Sectors    = 1600,
            SectorSize = 512,
            Md5        = "91d51964e1e64ef3f6f622fa19aa833c",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 1600
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0082.XDI.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 2880,
            SectorSize = 512,
            Md5        = "db36d9651c952ff679ec33223c8db2d3",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 2880
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0084.XDI.lz",
            MediaType  = MediaType.DMF,
            Sectors    = 3360,
            SectorSize = 512,
            Md5        = "a51154a36ed08ec3b6a0f3c6179e7592",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 3360
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0089.XDI.lz",
            MediaType  = MediaType.XDF_525,
            Sectors    = 3040,
            SectorSize = 512,
            Md5        = "72f88037fce4da4c77ecdb12d09c3f8f"
        },
        new()
        {
            TestFile   = "DSKA0090.XDI.lz",
            MediaType  = MediaType.XDF_35,
            Sectors    = 3680,
            SectorSize = 512,
            Md5        = "6451489e03a9e67a580a0541166c5587"
        },
        new()
        {
            TestFile   = "DSKA0091.XDI.lz",
            MediaType  = MediaType.FDFORMAT_35_DD,
            Sectors    = 1640,
            SectorSize = 512,
            Md5        = "0a432572a28d3b53a0cf2b5c211fe777",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 1640
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0092.XDI.lz",
            MediaType  = MediaType.DOS_35_DS_DD_9,
            Sectors    = 1804,
            SectorSize = 512,
            Md5        = "cd84fa2d62ac7c36783224c3ba0be664",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 1804
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0093.XDI.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 2952,
            SectorSize = 512,
            Md5        = "63d29a9d867d924421c10793a0f22965",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 2952
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0094.XDI.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 3116,
            SectorSize = 512,
            Md5        = "21778906886c0314f0f33c4b0040ba16",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 3116
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0097.XDI.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 3608,
            SectorSize = 512,
            Md5        = "6b8e89b1d5117ba19c3e52544ffe041e",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 3608
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0098.XDI.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 3772,
            SectorSize = 512,
            Md5        = "543fc539902eb66b5c312d7908ecf97a",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 3772
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0105.XDI.lz",
            MediaType  = MediaType.DOS_525_SS_DD_9,
            Sectors    = 400,
            SectorSize = 512,
            Md5        = "db1e630bf1df715285ddfbd6269f459e"
        },
        new()
        {
            TestFile   = "DSKA0106.XDI.lz",
            MediaType  = MediaType.DOS_525_SS_DD_9,
            Sectors    = 410,
            SectorSize = 512,
            Md5        = "045adaaba0d492dce50499e17f1615e3",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 410
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0107.XDI.lz",
            MediaType  = MediaType.DOS_525_DS_DD_9,
            Sectors    = 800,
            SectorSize = 512,
            Md5        = "c8cda7a9bab8a47abbee7bda6c2bf486",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 800
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0108.XDI.lz",
            MediaType  = MediaType.DOS_525_DS_DD_9,
            Sectors    = 820,
            SectorSize = 512,
            Md5        = "bc132bc8a418e16979f2afc4e788678a",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 820
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0109.XDI.lz",
            MediaType  = MediaType.CBM_35_DD,
            Sectors    = 1600,
            SectorSize = 512,
            Md5        = "7cad2849953992d4e2e69e71ca4f16fd",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 1600
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0110.XDI.lz",
            MediaType  = MediaType.FDFORMAT_35_DD,
            Sectors    = 1640,
            SectorSize = 512,
            Md5        = "646740c84c0eb51370ca35d5f0176286",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 1640
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0111.XDI.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 2880,
            SectorSize = 512,
            Md5        = "bcbd327cd1b70e99e19b3dd44f963693",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 2880
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0112.XDI.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 2952,
            SectorSize = 512,
            Md5        = "72fa28ba254d657f742ca45d5560f2c3",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 2952
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0113.XDI.lz",
            MediaType  = MediaType.CBM_35_DD,
            Sectors    = 1600,
            SectorSize = 512,
            Md5        = "7cad2849953992d4e2e69e71ca4f16fd",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 1600
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0114.XDI.lz",
            MediaType  = MediaType.FDFORMAT_35_DD,
            Sectors    = 1640,
            SectorSize = 512,
            Md5        = "646740c84c0eb51370ca35d5f0176286",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 1640
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0115.XDI.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 2952,
            SectorSize = 512,
            Md5        = "72fa28ba254d657f742ca45d5560f2c3",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 2952
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0116.XDI.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 3200,
            SectorSize = 512,
            Md5        = "cd61de3a96319c0080283dd2f49f52f8",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 3200
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0117.XDI.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 3280,
            SectorSize = 512,
            Md5        = "be7803347db34585ce23848553fa4954",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 3280
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0120.XDI.lz",
            MediaType  = MediaType.DOS_525_SS_DD_8,
            Sectors    = 320,
            SectorSize = 512,
            Md5        = "7d36aee5a3071ff75b979f3acb649c40",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 320
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0121.XDI.lz",
            MediaType  = MediaType.DOS_525_SS_DD_9,
            Sectors    = 360,
            SectorSize = 512,
            Md5        = "0ccb62039363ab544c69eca229a17fae",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 360
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0122.XDI.lz",
            MediaType  = MediaType.DOS_525_DS_DD_8,
            Sectors    = 640,
            SectorSize = 512,
            Md5        = "7851d31fad9302ff45d3ded4fba25387",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 640
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0123.XDI.lz",
            MediaType  = MediaType.DOS_525_DS_DD_9,
            Sectors    = 720,
            SectorSize = 512,
            Md5        = "915b08c82591e8488320e001b7303b6d",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 720
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0124.XDI.lz",
            MediaType  = MediaType.DOS_525_HD,
            Sectors    = 2400,
            SectorSize = 512,
            Md5        = "5e5ea6fe9adf842221fdc60e56630405",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 2400
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0125.XDI.lz",
            MediaType  = MediaType.ECMA_100,
            Sectors    = 1440,
            SectorSize = 512,
            Md5        = "a22e254f7e3526ec30dc4915a19fcb52",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 1440
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0126.XDI.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 2880,
            SectorSize = 512,
            Md5        = "ddc6c1200c60e9f7796280f50c2e5283",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 2880
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0163.XDI.lz",
            MediaType  = MediaType.DOS_525_DS_DD_9,
            Sectors    = 720,
            SectorSize = 512,
            Md5        = "3df811f7ce5b41dccc01a2b55adaf585",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 720
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0164.XDI.lz",
            MediaType  = MediaType.DOS_525_DS_DD_9,
            Sectors    = 820,
            SectorSize = 512,
            Md5        = "defd89a1b58fa5963578cb4c0cbe1199",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 820
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0166.XDI.lz",
            MediaType  = MediaType.ECMA_100,
            Sectors    = 1440,
            SectorSize = 512,
            Md5        = "215ba8eedfb8c2d1ceaccc216e173e03",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 1440
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0168.XDI.lz",
            MediaType  = MediaType.DOS_525_HD,
            Sectors    = 2400,
            SectorSize = 512,
            Md5        = "d2096ccd8217f7f1437070c2454e68fc",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 2400
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0169.XDI.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 2880,
            SectorSize = 512,
            Md5        = "a4ee9b2d7f884d8517985f210659f391",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 2880
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0173.XDI.lz",
            MediaType  = MediaType.DOS_35_SS_DD_9,
            Sectors    = 720,
            SectorSize = 512,
            Md5        = "b82bf171f08d49465c7c1387ea7be69a"
        },
        new()
        {
            TestFile   = "DSKA0174.XDI.lz",
            MediaType  = MediaType.ECMA_100,
            Sectors    = 1440,
            SectorSize = 512,
            Md5        = "5fc5028dbe4fd440ff9b6f749a768c64",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 1440
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0175.XDI.lz",
            MediaType  = MediaType.CBM_35_DD,
            Sectors    = 1600,
            SectorSize = 512,
            Md5        = "fe918c13fa5ea15d1d74447ed9aac86c",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 1600
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0262.XDI.lz",
            MediaType  = MediaType.ECMA_100,
            Sectors    = 1440,
            SectorSize = 512,
            Md5        = "5ac0a9fc7337f761098f816359b0f6f7",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 1440
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0263.XDI.lz",
            MediaType  = MediaType.CBM_35_DD,
            Sectors    = 1600,
            SectorSize = 512,
            Md5        = "1ea6ec8e663218b1372048f6e25795b5",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 1600
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0264.XDI.lz",
            MediaType  = MediaType.FDFORMAT_35_DD,
            Sectors    = 1640,
            SectorSize = 512,
            Md5        = "77a1167b1b9043496e32b8578cde0ff0",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 1640
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0265.XDI.lz",
            MediaType  = MediaType.DOS_35_DS_DD_9,
            Sectors    = 1660,
            SectorSize = 512,
            Md5        = "4b07d760d65f3f0f8ffa5f2b81cee907",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 1660
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0266.XDI.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 2880,
            SectorSize = 512,
            Md5        = "32c044c5c2b0bd13806149a759c14935",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 2880
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0267.XDI.lz",
            MediaType  = MediaType.XDF_525,
            Sectors    = 3040,
            SectorSize = 512,
            Md5        = "8752095abc13dba3f3467669da333891",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 3040
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0268.XDI.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 3200,
            SectorSize = 512,
            Md5        = "aece7cd34bbba3e75307fa70404d9d30",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 3200
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0269.XDI.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 3280,
            SectorSize = 512,
            Md5        = "5289afb16a6e4a33213e3bcca56c6230",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 3280
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0270.XDI.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 3320,
            SectorSize = 512,
            Md5        = "1aef0a0ba233476db6567878c3c2b266",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 3320
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0271.XDI.lz",
            MediaType  = MediaType.DMF,
            Sectors    = 3360,
            SectorSize = 512,
            Md5        = "b96596711f4d2ee85dfda0fe3b9f26c3",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 3360
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0272.XDI.lz",
            MediaType  = MediaType.FDFORMAT_35_HD,
            Sectors    = 3444,
            SectorSize = 512,
            Md5        = "a4f461af7fda5e93a7ab63fcbb7e7683",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 3444
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0273.XDI.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 3486,
            SectorSize = 512,
            Md5        = "0db03bb4c950428741b130ce813b4435",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 3486
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0280.XDI.lz",
            MediaType  = MediaType.DOS_525_SS_DD_9,
            Sectors    = 360,
            SectorSize = 512,
            Md5        = "4feeaf4b4ee5dad85db727fbbda4b6d1",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 360
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0281.XDI.lz",
            MediaType  = MediaType.DOS_525_SS_DD_9,
            Sectors    = 400,
            SectorSize = 512,
            Md5        = "3c77ca681df78e4cd7baa162aa9b0859",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 400
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0282.XDI.lz",
            MediaType  = MediaType.DOS_525_DS_DD_8,
            Sectors    = 640,
            SectorSize = 512,
            Md5        = "51da1f86c49657ffdb367bb2ddeb7990",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 640
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0283.XDI.lz",
            MediaType  = MediaType.DOS_525_DS_DD_9,
            Sectors    = 720,
            SectorSize = 512,
            Md5        = "f402243dc61de521541d9baf5861e9d9",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 720
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0284.XDI.lz",
            MediaType  = MediaType.DOS_525_DS_DD_9,
            Sectors    = 800,
            SectorSize = 512,
            Md5        = "f76f92dd326c99c5efad5ee58daf72e1",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 800
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0285.XDI.lz",
            MediaType  = MediaType.DOS_525_DS_DD_9,
            Sectors    = 840,
            SectorSize = 512,
            Md5        = "b6f2c10e42908e334025bc4ffd81e771",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 840
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0287.XDI.lz",
            MediaType  = MediaType.ECMA_100,
            Sectors    = 1440,
            SectorSize = 512,
            Md5        = "f2f409ea2a62a7866fd2777cc4fc9739",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 1440
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0288.XDI.lz",
            MediaType  = MediaType.DOS_35_DS_DD_9,
            Sectors    = 1494,
            SectorSize = 512,
            Md5        = "3e441d69cec5c3169274e1379de4af4b",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 1494
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0289.XDI.lz",
            MediaType  = MediaType.CBM_35_DD,
            Sectors    = 1600,
            SectorSize = 512,
            Md5        = "30a93f30dd4485c6fc037fe0775d3fc7",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 1600
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0290.XDI.lz",
            MediaType  = MediaType.FDFORMAT_35_DD,
            Sectors    = 1640,
            SectorSize = 512,
            Md5        = "e0caf02cce5597c98313bcc480366ec7",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 1640
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0291.XDI.lz",
            MediaType  = MediaType.DOS_35_DS_DD_9,
            Sectors    = 1660,
            SectorSize = 512,
            Md5        = "4af4904d2b3c815da7bef7049209f5eb",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 1660
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0299.XDI.lz",
            MediaType  = MediaType.DOS_525_SS_DD_8,
            Sectors    = 320,
            SectorSize = 512,
            Md5        = "39bf5a98bcb2185d855ac06378febcfa",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 320
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0300.XDI.lz",
            MediaType  = MediaType.DOS_525_SS_DD_9,
            Sectors    = 360,
            SectorSize = 512,
            Md5        = "dc20055b6e6fd6f8e1114d4be2effeed",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 360
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0301.XDI.lz",
            MediaType  = MediaType.DOS_525_DS_DD_8,
            Sectors    = 640,
            SectorSize = 512,
            Md5        = "56af9256cf71d5aac5fd5d363674bc49",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 640
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0302.XDI.lz",
            MediaType  = MediaType.DOS_525_DS_DD_9,
            Sectors    = 720,
            SectorSize = 512,
            Md5        = "bbba1e2d1418e05c3a4e7b4d585d160b",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 720
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0303.XDI.lz",
            MediaType  = MediaType.DOS_525_HD,
            Sectors    = 2400,
            SectorSize = 512,
            Md5        = "bca3a045e81617f7f5ebb5a8818eac47",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 2400
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0304.XDI.lz",
            MediaType  = MediaType.ECMA_100,
            Sectors    = 1440,
            SectorSize = 512,
            Md5        = "a296663cb8e75e94603221352f29cfff",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 1440
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0305.XDI.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 2880,
            SectorSize = 512,
            Md5        = "ecda36ebf0e1100233cb0ec722c18583",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 2880
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0307.XDI.lz",
            MediaType  = MediaType.DOS_525_DS_DD_9,
            Sectors    = 840,
            SectorSize = 512,
            Md5        = "cef2f4fe9b1a32d5c0544f814e634264",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 840
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0308.XDI.lz",
            MediaType  = MediaType.CBM_35_DD,
            Sectors    = 1600,
            SectorSize = 512,
            Md5        = "bbe58e26b8f8f822cd3edfd37a4e4924",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 1600
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0311.XDI.lz",
            MediaType  = MediaType.FDFORMAT_35_HD,
            Sectors    = 3444,
            SectorSize = 512,
            Md5        = "b9b6ebdf711364c979de7cf70c3a438a",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 3444
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0314.XDI.lz",
            MediaType  = MediaType.ECMA_100,
            Sectors    = 1440,
            SectorSize = 512,
            Md5        = "d37424f367f545acbb397f2bed766843",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 1440
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0316.XDI.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 2880,
            SectorSize = 512,
            Md5        = "9963dd6f19ce6bd56eabeccdfbbd821a",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 2880
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0317.XDI.lz",
            MediaType  = MediaType.DMF,
            Sectors    = 3360,
            SectorSize = 512,
            Md5        = "895a23f5d730b4b273472322fb746c2f",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 3360
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0318.XDI.lz",
            MediaType  = MediaType.FDFORMAT_35_HD,
            Sectors    = 3444,
            SectorSize = 512,
            Md5        = "23bf2139cdfdc4c16db058fd31ea6481",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 3444
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0319.XDI.lz",
            MediaType  = MediaType.DMF,
            Sectors    = 3360,
            SectorSize = 512,
            Md5        = "fa26adda0415f02057b113ad29c80c8d",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 3360
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0320.XDI.lz",
            MediaType  = MediaType.DMF,
            Sectors    = 3360,
            SectorSize = 512,
            Md5        = "049ee71cdb84b890095e54c72d1c3c5e",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 3360
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0322.XDI.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 1386,
            SectorSize = 512,
            Md5        = "e794a3ffa4069ea999fdf7146710fa9e",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 1386
                }
            ]
        },
        new()
        {
            TestFile   = "md1dd.xdi.lz",
            MediaType  = MediaType.DOS_525_SS_DD_9,
            Sectors    = 360,
            SectorSize = 512,
            Md5        = "a89006a75d13bee9202d1d6e52721ccb",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 360
                }
            ]
        },
        new()
        {
            TestFile   = "md1dd8.xdi.lz",
            MediaType  = MediaType.DOS_525_SS_DD_8,
            Sectors    = 320,
            SectorSize = 512,
            Md5        = "d81f5cb64fd0b99f138eab34110bbc3c",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 320
                }
            ]
        },
        new()
        {
            TestFile   = "md1dd_fdformat_f200.xdi.lz",
            MediaType  = MediaType.DOS_525_SS_DD_9,
            Sectors    = 400,
            SectorSize = 512,
            Md5        = "0d0375bcdbb834696ec615448c8a9bbe",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 400
                }
            ]
        },
        new()
        {
            TestFile   = "md1dd_fdformat_f205.xdi.lz",
            MediaType  = MediaType.DOS_525_SS_DD_9,
            Sectors    = 410,
            SectorSize = 512,
            Md5        = "b7ef01935a07498d0145ab732a479dab",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 410
                }
            ]
        },
        new()
        {
            TestFile   = "md2dd.xdi.lz",
            MediaType  = MediaType.DOS_525_DS_DD_9,
            Sectors    = 720,
            SectorSize = 512,
            Md5        = "6213897b7dbf263f12abf76901d43862"
        },
        new()
        {
            TestFile   = "md2dd8.xdi.lz",
            MediaType  = MediaType.DOS_525_DS_DD_8,
            Sectors    = 640,
            SectorSize = 512,
            Md5        = "beef1cdb004dc69391d6b3d508988b95",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 640
                }
            ]
        },
        new()
        {
            TestFile   = "md2dd_2m_fast.xdi.lz",
            MediaType  = MediaType.FDFORMAT_35_DD,
            Sectors    = 1640,
            SectorSize = 512,
            Md5        = "319fa8bef964c2a63e34bdb48e77cc4e",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 1640
                }
            ]
        },
        new()
        {
            TestFile   = "md2dd_2m_max.xdi.lz",
            MediaType  = MediaType.DOS_35_DS_DD_9,
            Sectors    = 1804,
            SectorSize = 512,
            Md5        = "306a61469b4c3c83f3e5f9ae409d83cd",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 1804
                }
            ]
        },
        new()
        {
            TestFile   = "md2dd_fdformat_f400.xdi.lz",
            MediaType  = MediaType.DOS_525_DS_DD_9,
            Sectors    = 800,
            SectorSize = 512,
            Md5        = "ebc5ec17d47709bde3d79e8657b7dff5",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 800
                }
            ]
        },
        new()
        {
            TestFile   = "md2dd_fdformat_f410.xdi.lz",
            MediaType  = MediaType.DOS_525_DS_DD_9,
            Sectors    = 820,
            SectorSize = 512,
            Md5        = "0d0fb4e722a5e7cf80b4d7b534309bb2",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 820
                }
            ]
        },
        new()
        {
            TestFile   = "md2dd_fdformat_f720.xdi.lz",
            MediaType  = MediaType.ECMA_100,
            Sectors    = 1440,
            SectorSize = 512,
            Md5        = "63d47c1aafc8dd756a1380f0d61d6692",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 1440
                }
            ]
        },
        new()
        {
            TestFile   = "md2dd_fdformat_f800.xdi.lz",
            MediaType  = MediaType.CBM_35_DD,
            Sectors    = 1600,
            SectorSize = 512,
            Md5        = "c6af215f651d3abb82ef4ca35a5b9e4a",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 1600
                }
            ]
        },
        new()
        {
            TestFile   = "md2dd_fdformat_f820.xdi.lz",
            MediaType  = MediaType.FDFORMAT_35_DD,
            Sectors    = 1640,
            SectorSize = 512,
            Md5        = "ec148ec9ddb473d39abdd8de840e96b7",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 1640
                }
            ]
        },
        new()
        {
            TestFile   = "md2dd_freedos_800s.xdi.lz",
            MediaType  = MediaType.DOS_525_DS_DD_9,
            Sectors    = 800,
            SectorSize = 512,
            Md5        = "29054ef703394ee3b35e849468a412ba"
        },
        new()
        {
            TestFile   = "md2dd_maxiform_1640s.xdi.lz",
            MediaType  = MediaType.FDFORMAT_35_DD,
            Sectors    = 1640,
            SectorSize = 512,
            Md5        = "651b7caf489c2d359b5c281f4dc77f9a",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 1640
                }
            ]
        },
        new()
        {
            TestFile   = "md2dd_maxiform_840s.xdi.lz",
            MediaType  = MediaType.DOS_525_DS_DD_9,
            Sectors    = 840,
            SectorSize = 512,
            Md5        = "a37cb1a5b942de6cd040474fc41c356b",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 840
                }
            ]
        },
        new()
        {
            TestFile   = "md2dd_qcopy_1476s.xdi.lz",
            MediaType  = MediaType.DOS_35_DS_DD_9,
            Sectors    = 1476,
            SectorSize = 512,
            Md5        = "6116f7c1397cadd55ba8d79c2aadc9dd",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 1476
                }
            ]
        },
        new()
        {
            TestFile   = "md2dd_qcopy_1600s.xdi.lz",
            MediaType  = MediaType.CBM_35_DD,
            Sectors    = 1600,
            SectorSize = 512,
            Md5        = "93100f8d86e5d0d0e6340f59c52a5e0d",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 1600
                }
            ]
        },
        new()
        {
            TestFile   = "md2dd_qcopy_1640s.xdi.lz",
            MediaType  = MediaType.FDFORMAT_35_DD,
            Sectors    = 1640,
            SectorSize = 512,
            Md5        = "cf7b7d43aa70863bedcc4a8432a5af67",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 1640
                }
            ]
        },
        new()
        {
            TestFile   = "md2hd.xdi.lz",
            MediaType  = MediaType.DOS_525_HD,
            Sectors    = 2400,
            SectorSize = 512,
            Md5        = "02259cd5fbcc20f8484aa6bece7a37c6",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 2400
                }
            ]
        },
        new()
        {
            TestFile   = "md2hd_2m_fast.xdi.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 2952,
            SectorSize = 512,
            Md5        = "215198cf2a336e718208fc207bb62c6d",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 2952
                }
            ]
        },
        new()
        {
            TestFile   = "md2hd_2m_max.xdi.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 3116,
            SectorSize = 512,
            Md5        = "2c96964b5d91444302e21721c25ea120",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 3116
                }
            ]
        },
        new()
        {
            TestFile   = "md2hd_fdformat_f144.xdi.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 2880,
            SectorSize = 512,
            Md5        = "e17fb89af311172e52d5c0efbdfe58f5",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 2880
                }
            ]
        },
        new()
        {
            TestFile   = "md2hd_fdformat_f148.xdi.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 2952,
            SectorSize = 512,
            Md5        = "add8fe2014a37448dfa5f3928bff9984",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 2952
                }
            ]
        },
        new()
        {
            TestFile   = "md2hd_maxiform_2788s.xdi.lz",
            MediaType  = MediaType.FDFORMAT_525_HD,
            Sectors    = 2788,
            SectorSize = 512,
            Md5        = "0b533b8368ddc99ee2ec07853a900b24",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 2788
                }
            ]
        },
        new()
        {
            TestFile   = "md2hd_xdf.xdi.lz",
            MediaType  = MediaType.XDF_525,
            Sectors    = 3040,
            SectorSize = 512,
            Md5        = "3f75a1ca25bdeb24c47d18482277e2e2"
        },
        new()
        {
            TestFile   = "mf2dd.xdi.lz",
            MediaType  = MediaType.ECMA_100,
            Sectors    = 1440,
            SectorSize = 512,
            Md5        = "de3f85896f771b7e5bc4c9e3926d64e4",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 1440
                }
            ]
        },
        new()
        {
            TestFile   = "mf2dd_2m.xdi.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 1968,
            SectorSize = 512,
            Md5        = "9a8670fbaf6307b8d5f32aa10e1be435",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 1968
                }
            ]
        },
        new()
        {
            TestFile   = "mf2dd_2m_fast.xdi.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 1968,
            SectorSize = 512,
            Md5        = "05d29642cdcddafa0dcaff91682f8fe0",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 1968
                }
            ]
        },
        new()
        {
            TestFile   = "mf2dd_2m_max.xdi.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 2132,
            SectorSize = 512,
            Md5        = "a99603cd3219aab1299e66b2999f0e57",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 2132
                }
            ]
        },
        new()
        {
            TestFile   = "mf2dd_fdformat_800.xdi.lz",
            MediaType  = MediaType.CBM_35_DD,
            Sectors    = 1600,
            SectorSize = 512,
            Md5        = "2cc2e7dd0cb1402dd2000496b8f792d2",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 1600
                }
            ]
        },
        new()
        {
            TestFile   = "mf2dd_fdformat_820.xdi.lz",
            MediaType  = MediaType.FDFORMAT_35_DD,
            Sectors    = 1640,
            SectorSize = 512,
            Md5        = "42a7086b9e25f2317775cbe084b1c3aa",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 1640
                }
            ]
        },
        new()
        {
            TestFile   = "mf2dd_fdformat_f800.xdi.lz",
            MediaType  = MediaType.CBM_35_DD,
            Sectors    = 1600,
            SectorSize = 512,
            Md5        = "6758c0dc67c9a6c5bb88f069b3514576",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 1600
                }
            ]
        },
        new()
        {
            TestFile   = "mf2dd_fdformat_f820.xdi.lz",
            MediaType  = MediaType.FDFORMAT_35_DD,
            Sectors    = 1640,
            SectorSize = 512,
            Md5        = "639d18b01b46fba6fb05c1117c90fd12",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 1640
                }
            ]
        },
        new()
        {
            TestFile   = "mf2dd_freedos.xdi.lz",
            MediaType  = MediaType.CBM_35_DD,
            Sectors    = 1600,
            SectorSize = 512,
            Md5        = "1ff7649b679ba22ff20d39ff717dbec8",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 1600
                }
            ]
        },
        new()
        {
            TestFile   = "mf2dd_freedos_1600s.xdi.lz",
            MediaType  = MediaType.CBM_35_DD,
            Sectors    = 1600,
            SectorSize = 512,
            Md5        = "d07f7ffaee89742c6477aaaf94eb5715",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 1600
                }
            ]
        },
        new()
        {
            TestFile   = "mf2dd_maxiform_1600s.xdi.lz",
            MediaType  = MediaType.CBM_35_DD,
            Sectors    = 1600,
            SectorSize = 512,
            Md5        = "a96305a87712955cd8e0799864df2170",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 1600
                }
            ]
        },
        new()
        {
            TestFile   = "mf2dd_qcopy_1494s.xdi.lz",
            MediaType  = MediaType.DOS_35_DS_DD_9,
            Sectors    = 1494,
            SectorSize = 512,
            Md5        = "fd7fb1ba11cdfe11db54af0322abf59d",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 1494
                }
            ]
        },
        new()
        {
            TestFile   = "mf2dd_qcopy_1600s.xdi.lz",
            MediaType  = MediaType.CBM_35_DD,
            Sectors    = 1600,
            SectorSize = 512,
            Md5        = "d9db52d992a76bf3bbc626ff844215a5",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 1600
                }
            ]
        },
        new()
        {
            TestFile   = "mf2dd_qcopy_1660s.xdi.lz",
            MediaType  = MediaType.DOS_35_DS_DD_9,
            Sectors    = 1660,
            SectorSize = 512,
            Md5        = "5949d0be57ce8bffcda7c4be4d1348ee",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 1660
                }
            ]
        },
        new()
        {
            TestFile   = "mf2hd.xdi.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 2880,
            SectorSize = 512,
            Md5        = "b4a602f67903c46eef62addb0780aa56",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 2880
                }
            ]
        },
        new()
        {
            TestFile   = "mf2hd_2m.xdi.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 3608,
            SectorSize = 512,
            Md5        = "f79df12896477c15c968b710b0d4e6fb"
        },
        new()
        {
            TestFile   = "mf2hd_2m_fast.xdi.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 3608,
            SectorSize = 512,
            Md5        = "967726aede85c68f66887672078f8856",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 3608
                }
            ]
        },
        new()
        {
            TestFile   = "mf2hd_2m_max.xdi.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 3772,
            SectorSize = 512,
            Md5        = "cf7487f389e6a488fe7762a111981a5b",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 3772
                }
            ]
        },
        new()
        {
            TestFile   = "mf2hd_dmf.xdi.lz",
            MediaType  = MediaType.DMF,
            Sectors    = 3360,
            SectorSize = 512,
            Md5        = "4289b38f99196627f2e85478d4a2e466",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 3360
                }
            ]
        },
        new()
        {
            TestFile   = "mf2hd_fdformat_168.xdi.lz",
            MediaType  = MediaType.DMF,
            Sectors    = 3360,
            SectorSize = 512,
            Md5        = "9800bb6e017847807d94999ab8934986",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 3360
                }
            ]
        },
        new()
        {
            TestFile   = "mf2hd_fdformat_172.xdi.lz",
            MediaType  = MediaType.FDFORMAT_35_HD,
            Sectors    = 3444,
            SectorSize = 512,
            Md5        = "10dcf097adab62cbce5ad093ca15a824",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 3444
                }
            ]
        },
        new()
        {
            TestFile   = "mf2hd_fdformat_f16.xdi.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 3200,
            SectorSize = 512,
            Md5        = "beb90f34f841ce2952f12cefc926ecc9",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 3200
                }
            ]
        },
        new()
        {
            TestFile   = "mf2hd_fdformat_f168.xdi.lz",
            MediaType  = MediaType.DMF,
            Sectors    = 3360,
            SectorSize = 512,
            Md5        = "120c6406c929cbbb318b547d74b60efc",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 3360
                }
            ]
        },
        new()
        {
            TestFile   = "mf2hd_fdformat_f172.xdi.lz",
            MediaType  = MediaType.FDFORMAT_35_HD,
            Sectors    = 3444,
            SectorSize = 512,
            Md5        = "13bcc6ebd8113ca409f27a4242a7d35c",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 3444
                }
            ]
        },
        new()
        {
            TestFile   = "mf2hd_freedos.xdi.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 3486,
            SectorSize = 512,
            Md5        = "c1f85ec15c9d2e609e759d1d576d88dd",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 3486
                }
            ]
        },
        new()
        {
            TestFile   = "mf2hd_freedos_3360s.xdi.lz",
            MediaType  = MediaType.DMF,
            Sectors    = 3360,
            SectorSize = 512,
            Md5        = "2bfd2e0a81bad704f8fc7758358cfcca",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 3360
                }
            ]
        },
        new()
        {
            TestFile   = "mf2hd_freedos_3486s.xdi.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 3486,
            SectorSize = 512,
            Md5        = "a79ec33c623697b4562dacaed31523b8",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 3486
                }
            ]
        },
        new()
        {
            TestFile   = "mf2hd_maxiform_3200s.xdi.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 3200,
            SectorSize = 512,
            Md5        = "e64b805e5df841baa6f3a028e84c3b84",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 3200
                }
            ]
        },
        new()
        {
            TestFile   = "mf2hd_qcopy_2460s.xdi.lz",
            MediaType  = MediaType.DOS_525_HD,
            Sectors    = 2460,
            SectorSize = 512,
            Md5        = "72282e11f7d91bf9c090b550fabfe80d",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 2460
                }
            ]
        },
        new()
        {
            TestFile   = "mf2hd_qcopy_2720s.xdi.lz",
            MediaType  = MediaType.DOS_525_HD,
            Sectors    = 2720,
            SectorSize = 512,
            Md5        = "457c1126dc7f36bbbabe9e17e90372e3",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 2720
                }
            ]
        },
        new()
        {
            TestFile   = "mf2hd_qcopy_2788s.xdi.lz",
            MediaType  = MediaType.FDFORMAT_525_HD,
            Sectors    = 2788,
            SectorSize = 512,
            Md5        = "852181d5913c6f290872c66bbe992314",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 2788
                }
            ]
        },
        new()
        {
            TestFile   = "mf2hd_qcopy_2880s.xdi.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 2880,
            SectorSize = 512,
            Md5        = "2980cc32504c945598dc50f1db576994",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 2880
                }
            ]
        },
        new()
        {
            TestFile   = "mf2hd_qcopy_2952s.xdi.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 2952,
            SectorSize = 512,
            Md5        = "c1c58d74fffb3656dd7f60f74ae8a629",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 2952
                }
            ]
        },
        new()
        {
            TestFile   = "mf2hd_qcopy_2988s.xdi.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 2988,
            SectorSize = 512,
            Md5        = "097bb2fd34cee5ebde7b5641975ffd60",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 2988
                }
            ]
        },
        new()
        {
            TestFile   = "mf2hd_qcopy_3200s.xdi.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 3200,
            SectorSize = 512,
            Md5        = "e45d41a61fbe48f328c995fcc10a5548",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 3200
                }
            ]
        },
        new()
        {
            TestFile   = "mf2hd_qcopy_3320s.xdi.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 3320,
            SectorSize = 512,
            Md5        = "c25f2a57c71db1cd4fea2263598f544a",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 3320
                }
            ]
        },
        new()
        {
            TestFile   = "mf2hd_qcopy_3360s.xdi.lz",
            MediaType  = MediaType.DMF,
            Sectors    = 3360,
            SectorSize = 512,
            Md5        = "15f71b92bd72aba5d80bf70eca4d5b1e",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 3360
                }
            ]
        },
        new()
        {
            TestFile   = "mf2hd_qcopy_3486s.xdi.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 3486,
            SectorSize = 512,
            Md5        = "d88c8d818e238c9e52b8588b5fd52efe",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 3486
                }
            ]
        },
        new()
        {
            TestFile   = "mf2hd_xdf.xdi.lz",
            MediaType  = MediaType.XDF_35,
            Sectors    = 3680,
            SectorSize = 512,
            Md5        = "e9b3e7d40742a038f0d66ad5b19245f9"
        }
    ];
}