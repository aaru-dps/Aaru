// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : ImageDisk.cs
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
public class ImageDisk : BlockMediaImageTest
{
    public override string      DataFolder => Path.Combine(Consts.TestFilesRoot, "Media image formats", "ImageDisk");
    public override IMediaImage Plugin     => new Imd();

    public override BlockImageTestExpected[] Tests =>
    [
        new()
        {
            TestFile   = "CPM1_ALL.IMD.lz",
            MediaType  = MediaType.DOS_35_DS_DD_8,
            Sectors    = 1280,
            SectorSize = 512,
            Md5        = "b5ab1915fc3d7fceecfcd7fda82f6b0d",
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
            TestFile   = "DSKA0000.IMD.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 2880,
            SectorSize = 512,
            Md5        = "e8bbbd22db87181974e12ba0227ea011"
        },
        new()
        {
            TestFile   = "DSKA0001.IMD.lz",
            MediaType  = MediaType.CBM_35_DD,
            Sectors    = 1600,
            SectorSize = 512,
            Md5        = "9f5635f3df4d880a500910b0ad1ab535"
        },
        new()
        {
            TestFile   = "DSKA0002.IMD.lz",
            MediaType  = MediaType.ACORN_35_DS_HD,
            Sectors    = 1600,
            SectorSize = 1024,
            Md5        = "3bad4b4db8f5e2f991637fccf7a25740"
        },
        new()
        {
            TestFile   = "DSKA0003.IMD.lz",
            MediaType  = MediaType.ACORN_35_DS_DD,
            Sectors    = 800,
            SectorSize = 1024,
            Md5        = "85574aebeef03eb355bf8541955d06ea"
        },
        new()
        {
            TestFile   = "DSKA0004.IMD.lz",
            MediaType  = MediaType.ACORN_35_DS_HD,
            Sectors    = 1600,
            SectorSize = 1024,
            Md5        = "a481bd5a8281dad089edbef390c136ed"
        },
        new()
        {
            TestFile   = "DSKA0006.IMD.lz",
            MediaType  = MediaType.DOS_525_SS_DD_9,
            Sectors    = 360,
            SectorSize = 512,
            Md5        = "46fce47baf08c6f093f2c355a603543d"
        },
        new()
        {
            TestFile   = "DSKA0009.IMD.lz",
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
            TestFile   = "DSKA0010.IMD.lz",
            MediaType  = MediaType.DOS_35_DS_DD_9,
            Sectors    = 1440,
            SectorSize = 512,
            Md5        = "9e2b01f4397db2a6c76e2bc267df37b3"
        },
        new()
        {
            TestFile   = "DSKA0011.IMD.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 1232,
            SectorSize = 1024,
            Md5        = "8d4e43fd8ce60857091e2a4a970da8f5"
        },
        new()
        {
            TestFile   = "DSKA0012.IMD.lz",
            MediaType  = MediaType.CBM_35_DD,
            Sectors    = 1600,
            SectorSize = 512,
            Md5        = "656002e6e620cb3b73c27f4c21d32edb"
        },
        new()
        {
            TestFile   = "DSKA0013.IMD.lz",
            MediaType  = MediaType.CBM_35_DD,
            Sectors    = 1600,
            SectorSize = 512,
            Md5        = "1244cc2c101c66e6bb4ad5183b356b19"
        },
        new()
        {
            TestFile   = "DSKA0017.IMD.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 3200,
            SectorSize = 512,
            Md5        = "a817a56036f591a5cff11857b7d466be"
        },
        new()
        {
            TestFile   = "DSKA0018.IMD.lz",
            MediaType  = MediaType.CBM_35_DD,
            Sectors    = 1600,
            SectorSize = 512,
            Md5        = "439b2b76e154f3ce7e86bf1377282d5f"
        },
        new()
        {
            TestFile   = "DSKA0019.IMD.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 96,
            SectorSize = 512,
            Md5        = "378faf882673a0ca64493903bf0227ad"
        },
        new()
        {
            TestFile   = "DSKA0020.IMD.lz",
            MediaType  = MediaType.CBM_35_DD,
            Sectors    = 1600,
            SectorSize = 512,
            Md5        = "c2e64e8a388b4401719f06d6a868dd1b"
        },
        new()
        {
            TestFile   = "DSKA0021.IMD.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 3200,
            SectorSize = 512,
            Md5        = "6fc7f2233f094af7ae0d454668976858"
        },
        new()
        {
            TestFile   = "DSKA0022.IMD.lz",
            MediaType  = MediaType.ACORN_525_DS_DD,
            Sectors    = 1120,
            SectorSize = 256,
            Md5        = "b161e6e1743e8a6c5cc95cc8a224b816"
        },
        new()
        {
            TestFile   = "DSKA0023.IMD.lz",
            MediaType  = MediaType.ACORN_35_DS_HD,
            Sectors    = 1600,
            SectorSize = 1024,
            Md5        = "5e41fe3201ab32f25873faf8d3f79a02"
        },
        new()
        {
            TestFile   = "DSKA0024.IMD.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 2880,
            SectorSize = 512,
            Md5        = "2302991363cb3681cffdc4388915b51e",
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
            TestFile   = "DSKA0025.IMD.lz",
            MediaType  = MediaType.DOS_35_DS_DD_9,
            Sectors    = 1440,
            SectorSize = 512,
            Md5        = "4e4cafed1cc22ea72201169427e5e1b6"
        },
        new()
        {
            TestFile   = "DSKA0026.IMD.lz",
            MediaType  = MediaType.ACORN_35_DS_DD,
            Sectors    = 800,
            SectorSize = 1024,
            Md5        = "a579b349a5a24218d59a44e36bdb1333"
        },
        new()
        {
            TestFile   = "DSKA0027.IMD.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 960,
            SectorSize = 1024,
            Md5        = "669b2155d5e4d7849d662729717a68d8"
        },
        new()
        {
            TestFile   = "DSKA0028.IMD.lz",
            MediaType  = MediaType.DOS_35_DS_DD_9,
            Sectors    = 1440,
            SectorSize = 512,
            Md5        = "1a4c7487382c98b7bc74623ddfb488e6"
        },
        new()
        {
            TestFile   = "DSKA0029.IMD.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 960,
            SectorSize = 1024,
            Md5        = "23f5700ea3bfe076c88dd399a8026a1e"
        },
        new()
        {
            TestFile   = "DSKA0030.IMD.lz",
            MediaType  = MediaType.DOS_35_DS_DD_9,
            Sectors    = 1440,
            SectorSize = 512,
            Md5        = "af83d011608042d35021e39aa5e10b2f",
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
            TestFile   = "DSKA0031.IMD.lz",
            MediaType  = MediaType.ACORN_525_SS_DD_40,
            Sectors    = 640,
            SectorSize = 256,
            Md5        = "e640835966327f3f662e1db8e0575510"
        },
        new()
        {
            TestFile   = "DSKA0032.IMD.lz",
            MediaType  = MediaType.ACORN_525_SS_DD_40,
            Sectors    = 640,
            SectorSize = 256,
            Md5        = "ff3534234d1d2dd88bf6e83be23d9227"
        },
        new()
        {
            TestFile   = "DSKA0033.IMD.lz",
            MediaType  = MediaType.ACORN_525_SS_DD_80,
            Sectors    = 1280,
            SectorSize = 256,
            Md5        = "dfaff34a6556b515642f1e54f839b02e"
        },
        new()
        {
            TestFile   = "DSKA0034.IMD.lz",
            MediaType  = MediaType.ACORN_525_SS_DD_80,
            Sectors    = 1280,
            SectorSize = 256,
            Md5        = "ca8f5c7f9ed161b03ccb166eb9d62146"
        },
        new()
        {
            TestFile   = "DSKA0035.IMD.lz",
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
            TestFile   = "DSKA0036.IMD.lz",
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
            TestFile   = "DSKA0037.IMD.lz",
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
            TestFile   = "DSKA0038.IMD.lz",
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
            TestFile   = "DSKA0039.IMD.lz",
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
            TestFile   = "DSKA0040.IMD.lz",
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
            TestFile   = "DSKA0041.IMD.lz",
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
            TestFile   = "DSKA0042.IMD.lz",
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
            TestFile   = "DSKA0043.IMD.lz",
            MediaType  = MediaType.DOS_525_DS_DD_9,
            Sectors    = 720,
            SectorSize = 512,
            Md5        = "cb9a832ca6a4097b8ccc30d2108e1f7d",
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
            TestFile   = "DSKA0044.IMD.lz",
            MediaType  = MediaType.DOS_525_DS_DD_9,
            Sectors    = 720,
            SectorSize = 512,
            Md5        = "56d181a6bb8713e6b2854fe8887faab6",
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
            TestFile   = "DSKA0045.IMD.lz",
            MediaType  = MediaType.NEC_35_HD_15,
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
            TestFile   = "DSKA0046.IMD.lz",
            MediaType  = MediaType.NEC_35_HD_15,
            Sectors    = 2400,
            SectorSize = 512,
            Md5        = "efc1316c138e94924beac48aa6efb1de",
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
            TestFile   = "DSKA0047.IMD.lz",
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
            TestFile   = "DSKA0048.IMD.lz",
            MediaType  = MediaType.DOS_35_DS_DD_9,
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
            TestFile   = "DSKA0049.IMD.lz",
            MediaType  = MediaType.DOS_35_DS_DD_9,
            Sectors    = 1440,
            SectorSize = 512,
            Md5        = "190056846ce7e6c2ec73ed1dc96a2a0c",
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
            TestFile   = "DSKA0050.IMD.lz",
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
            TestFile   = "DSKA0051.IMD.lz",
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
            TestFile   = "DSKA0052.IMD.lz",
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
            TestFile   = "DSKA0053.IMD.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 2880,
            SectorSize = 512,
            Md5        = "c7cdf80c2b31c1dd01b09493bc243f37",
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
            TestFile   = "DSKA0054.IMD.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 3200,
            SectorSize = 512,
            Md5        = "803b01a0b440c2837d37c21308f30cd5",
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
            TestFile   = "DSKA0055.IMD.lz",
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
            TestFile   = "DSKA0057.IMD.lz",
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
            TestFile   = "DSKA0058.IMD.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 3444,
            SectorSize = 512,
            Md5        = "4cedd65978f7cc54bbe317ec8bc613af",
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
            TestFile   = "DSKA0059.IMD.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 3444,
            SectorSize = 512,
            Md5        = "51b234c4b93b825be68ee27329894803",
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
            TestFile   = "DSKA0060.IMD.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 3444,
            SectorSize = 512,
            Md5        = "ee004dbaf675a2f3d7917a5f5c448a2c",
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
            TestFile   = "DSKA0061.IMD.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 5100,
            SectorSize = 512,
            Md5        = "79e5f1fbd63b87c087d85904d45964e6",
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
            TestFile   = "DSKA0063.IMD.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 6604,
            SectorSize = 512,
            Md5        = "1b2495a8f2274852b6fae80ae6fbff2f",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 6604
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0064.IMD.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 9180,
            SectorSize = 512,
            Md5        = "3a70851950ad06c20e3063ad6f128eef",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 9180
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0065.IMD.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 10710,
            SectorSize = 512,
            Md5        = "98a91bbdbe8454cf64e20d0ec5c35017",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 10710
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0066.IMD.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 10710,
            SectorSize = 512,
            Md5        = "666706f299a1362cb30f34a3a7f555be",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 10710
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0067.IMD.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 13770,
            SectorSize = 512,
            Md5        = "2fa1eedb57fac492d6f6b71e2c0a079c",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 13770
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0068.IMD.lz",
            MediaType  = MediaType.DOS_35_DS_DD_9,
            Sectors    = 1440,
            SectorSize = 512,
            Md5        = "3152c8e3544bbfaceff14b7522faf5af",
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
            TestFile   = "DSKA0069.IMD.lz",
            MediaType  = MediaType.DOS_35_DS_DD_9,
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
            TestFile   = "DSKA0070.IMD.lz",
            MediaType  = MediaType.FDFORMAT_35_DD,
            Sectors    = 1640,
            SectorSize = 512,
            Md5        = "d1e978b679c63a218c3f77a7ca2c7206"
        },
        new()
        {
            TestFile   = "DSKA0073.IMD.lz",
            MediaType  = MediaType.DOS_525_SS_DD_8,
            Sectors    = 320,
            SectorSize = 512,
            Md5        = "a33b46f042b78fe3d0b3c5dbb3908a93",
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
            TestFile   = "DSKA0074.IMD.lz",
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
            TestFile   = "DSKA0075.IMD.lz",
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
            TestFile   = "DSKA0076.IMD.lz",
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
            TestFile   = "DSKA0077.IMD.lz",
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
            TestFile   = "DSKA0078.IMD.lz",
            MediaType  = MediaType.NEC_35_HD_15,
            Sectors    = 2400,
            SectorSize = 512,
            Md5        = "c9a193837db7d8a5eb025eb41e8a76d7"
        },
        new()
        {
            TestFile   = "DSKA0080.IMD.lz",
            MediaType  = MediaType.DOS_35_DS_DD_9,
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
            TestFile   = "DSKA0081.IMD.lz",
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
            TestFile   = "DSKA0082.IMD.lz",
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
            TestFile   = "DSKA0083.IMD.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 2880,
            SectorSize = 512,
            Md5        = "67d61ef47bd6f41d0f1dd046e5e3d775",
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
            TestFile   = "DSKA0084.IMD.lz",
            MediaType  = MediaType.DMF,
            Sectors    = 3360,
            SectorSize = 512,
            Md5        = "1207a1cc7ff73d4f74c8984b4e7db33f",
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
            TestFile   = "DSKA0085.IMD.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 3444,
            SectorSize = 512,
            Md5        = "d3397913c8c6a1d0f9d1a5517bf3d34b",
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
            TestFile   = "DSKA0086.IMD.lz",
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
            TestFile   = "DSKA0089.IMD.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 32,
            SectorSize = 512,
            Md5        = "659928d7d823c96e3b9b1c7e31832163"
        },
        new()
        {
            TestFile   = "DSKA0090.IMD.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 670,
            SectorSize = 2048,
            Md5        = "daad46ceb6020d34c671da1b421998fd"
        },
        new()
        {
            TestFile   = "DSKA0091.IMD.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 824,
            SectorSize = 1024,
            Md5        = "8e7fb60151e0002e8bae2fb2abe13a69"
        },
        new()
        {
            TestFile   = "DSKA0092.IMD.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 824,
            SectorSize = 2048,
            Md5        = "45e0b2a2925a95bbdcb43a914d70f91b"
        },
        new()
        {
            TestFile   = "DSKA0093.IMD.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 1483,
            SectorSize = 1024,
            Md5        = "082d7eda62eead1e20fd5a060997ff0f"
        },
        new()
        {
            TestFile   = "DSKA0094.IMD.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 995,
            SectorSize = 2048,
            Md5        = "9b75a2fb671d1e7fa27434038b375e5e"
        },
        new()
        {
            TestFile   = "DSKA0097.IMD.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 1812,
            SectorSize = 1024,
            Md5        = "97c4f895d64ba196f19a3179e68ef693"
        },
        new()
        {
            TestFile   = "DSKA0098.IMD.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 1160,
            SectorSize = 2048,
            Md5        = "c838233a380973de386e66ee0e0cbcc2"
        },
        new()
        {
            TestFile   = "DSKA0099.IMD.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 164,
            SectorSize = 16384,
            Md5        = "dea88f91ca0f6d90626b4029286cb01f"
        },
        new()
        {
            TestFile   = "DSKA0101.IMD.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 164,
            SectorSize = 16384,
            Md5        = "db82b15389e2ffa9a20f7251cc5cce5b"
        },
        new()
        {
            TestFile   = "DSKA0103.IMD.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 164,
            SectorSize = 16384,
            Md5        = "638b56d7061a8156ee87166c78f06111"
        },
        new()
        {
            TestFile   = "DSKA0105.IMD.lz",
            MediaType  = MediaType.DOS_525_SS_DD_9,
            Sectors    = 400,
            SectorSize = 512,
            Md5        = "d40a99cb549fcfb26fcf9ef01b5dfca7",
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
            TestFile   = "DSKA0106.IMD.lz",
            MediaType  = MediaType.DOS_525_SS_DD_9,
            Sectors    = 410,
            SectorSize = 512,
            Md5        = "7b41dd9ca7eb32828960eb1417a6092a",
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
            TestFile   = "DSKA0107.IMD.lz",
            MediaType  = MediaType.DOS_525_DS_DD_9,
            Sectors    = 800,
            SectorSize = 512,
            Md5        = "126dfd25363c076727dfaab03955c931",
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
            TestFile   = "DSKA0108.IMD.lz",
            MediaType  = MediaType.DOS_525_DS_DD_9,
            Sectors    = 820,
            SectorSize = 512,
            Md5        = "e6492aac144f5f6f593b84c64680cf64",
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
            TestFile   = "DSKA0109.IMD.lz",
            MediaType  = MediaType.CBM_35_DD,
            Sectors    = 1600,
            SectorSize = 512,
            Md5        = "7973e569ed93beb1ece2e84a5ef3a8d1",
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
            TestFile   = "DSKA0110.IMD.lz",
            MediaType  = MediaType.FDFORMAT_35_DD,
            Sectors    = 1640,
            SectorSize = 512,
            Md5        = "a793047503af08e83361427b3e2806e0",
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
            TestFile   = "DSKA0111.IMD.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 2880,
            SectorSize = 512,
            Md5        = "f01541de322c8d6d7321084d7a245e7b",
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
            TestFile   = "DSKA0112.IMD.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 2880,
            SectorSize = 512,
            Md5        = "bc55021df4279ae6540d2b9cf2460a80",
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
            TestFile   = "DSKA0113.IMD.lz",
            MediaType  = MediaType.CBM_35_DD,
            Sectors    = 1600,
            SectorSize = 512,
            Md5        = "7973e569ed93beb1ece2e84a5ef3a8d1",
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
            TestFile   = "DSKA0114.IMD.lz",
            MediaType  = MediaType.FDFORMAT_35_DD,
            Sectors    = 1640,
            SectorSize = 512,
            Md5        = "a793047503af08e83361427b3e2806e0",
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
            TestFile   = "DSKA0115.IMD.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 2880,
            SectorSize = 512,
            Md5        = "bc55021df4279ae6540d2b9cf2460a80",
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
            TestFile   = "DSKA0116.IMD.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 3200,
            SectorSize = 512,
            Md5        = "6631b66fdfd89319323771c41334c7ba",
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
            TestFile   = "DSKA0117.IMD.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 3240,
            SectorSize = 512,
            Md5        = "4b5e2c9599bb7861b3b52bec00d81278"
        },
        new()
        {
            TestFile   = "DSKA0120.IMD.lz",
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
            TestFile   = "DSKA0121.IMD.lz",
            MediaType  = MediaType.DOS_525_SS_DD_9,
            Sectors    = 360,
            SectorSize = 512,
            Md5        = "0ccb62039363ab544c69eca229a17fae"
        },
        new()
        {
            TestFile   = "DSKA0122.IMD.lz",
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
            TestFile   = "DSKA0123.IMD.lz",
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
            TestFile   = "DSKA0124.IMD.lz",
            MediaType  = MediaType.NEC_35_HD_15,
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
            TestFile   = "DSKA0125.IMD.lz",
            MediaType  = MediaType.DOS_35_DS_DD_9,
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
            TestFile   = "DSKA0126.IMD.lz",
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
            TestFile   = "DSKA0147.IMD.lz",
            MediaType  = MediaType.DOS_525_SS_DD_8,
            Sectors    = 320,
            SectorSize = 512,
            Md5        = "6efa72a33021d5051546c3e0dd4c3c09"
        },
        new()
        {
            TestFile   = "DSKA0148.IMD.lz",
            MediaType  = MediaType.DOS_525_DS_DD_8,
            Sectors    = 640,
            SectorSize = 512,
            Md5        = "8b5acfd14818ff9556d3d81361ce4862"
        },
        new()
        {
            TestFile   = "DSKA0149.IMD.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 200,
            SectorSize = 1024,
            Md5        = "cf42d08469548a31caf2649a1d08a85f"
        },
        new()
        {
            TestFile   = "DSKA0150.IMD.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 400,
            SectorSize = 1024,
            Md5        = "62745e10683cf2ec1dac177535459891"
        },
        new()
        {
            TestFile   = "DSKA0151.IMD.lz",
            MediaType  = MediaType.DOS_525_SS_DD_9,
            Sectors    = 400,
            SectorSize = 512,
            Md5        = "cf42d08469548a31caf2649a1d08a85f"
        },
        new()
        {
            TestFile   = "DSKA0153.IMD.lz",
            MediaType  = MediaType.DOS_525_SS_DD_9,
            Sectors    = 360,
            SectorSize = 512,
            Md5        = "298c377de52947c472a85d281b6d3d4d"
        },
        new()
        {
            TestFile   = "DSKA0154.IMD.lz",
            MediaType  = MediaType.RX50,
            Sectors    = 800,
            SectorSize = 512,
            Md5        = "5349837f5012d6034bcdf6aef317ef41"
        },
        new()
        {
            TestFile   = "DSKA0155.IMD.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 848,
            SectorSize = 512,
            Md5        = "83b66a88d92cbf2715343016e4108211"
        },
        new()
        {
            TestFile   = "DSKA0157.IMD.lz",
            MediaType  = MediaType.DOS_35_DS_DD_9,
            Sectors    = 1440,
            SectorSize = 512,
            Md5        = "20f21dfdce42890b998a35f323b0f47e"
        },
        new()
        {
            TestFile   = "DSKA0158.IMD.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 1280,
            SectorSize = 256,
            Md5        = "8b5acfd14818ff9556d3d81361ce4862"
        },
        new()
        {
            TestFile   = "DSKA0159.IMD.lz",
            MediaType  = MediaType.ACORN_525_SS_DD_40,
            Sectors    = 640,
            SectorSize = 256,
            Md5        = "6efa72a33021d5051546c3e0dd4c3c09"
        },
        new()
        {
            TestFile   = "DSKA0160.IMD.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 1120,
            SectorSize = 256,
            Md5        = "b353dfd606478100c8d92b0cdad8997c"
        },
        new()
        {
            TestFile   = "DSKA0162.IMD.lz",
            MediaType  = MediaType.DOS_525_SS_DD_8,
            Sectors    = 320,
            SectorSize = 512,
            Md5        = "e63014a4299f52f22e6e2c9609f51979"
        },
        new()
        {
            TestFile   = "DSKA0163.IMD.lz",
            MediaType  = MediaType.DOS_525_DS_DD_9,
            Sectors    = 720,
            SectorSize = 512,
            Md5        = "be05d1ff10ef8b2220546c4db962ac9e",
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
            TestFile   = "DSKA0164.IMD.lz",
            MediaType  = MediaType.DOS_525_DS_DD_9,
            Sectors    = 820,
            SectorSize = 512,
            Md5        = "32823b9009c99b6711e89336ad03ec7f",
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
            TestFile   = "DSKA0166.IMD.lz",
            MediaType  = MediaType.DOS_35_DS_DD_9,
            Sectors    = 1440,
            SectorSize = 512,
            Md5        = "1c8b03a8550ed3e70e1c78316aa445aa",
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
            TestFile   = "DSKA0167.IMD.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 960,
            SectorSize = 1024,
            Md5        = "efbc62e2ecddc15241aa0779e078d478"
        },
        new()
        {
            TestFile   = "DSKA0168.IMD.lz",
            MediaType  = MediaType.NEC_35_HD_15,
            Sectors    = 2400,
            SectorSize = 512,
            Md5        = "0bdf9130c07bb5d558a4705249f949d0",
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
            TestFile   = "DSKA0169.IMD.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 2880,
            SectorSize = 512,
            Md5        = "2dafeddaa99e7dc0db5ef69e128f9c8e",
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
            TestFile   = "DSKA0170.IMD.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 2880,
            SectorSize = 512,
            Md5        = "bb61f67059e41b2cf2f467e9164bcfce",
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
            TestFile   = "DSKA0171.IMD.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 2880,
            SectorSize = 512,
            Md5        = "e1146f0cd8ecbb511f7f1a05497b496e",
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
            TestFile   = "DSKA0173.IMD.lz",
            MediaType  = MediaType.DOS_35_SS_DD_9,
            Sectors    = 720,
            SectorSize = 512,
            Md5        = "028769dc0abefab1740cc309432588b6",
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
            TestFile   = "DSKA0174.IMD.lz",
            MediaType  = MediaType.DOS_35_DS_DD_9,
            Sectors    = 1440,
            SectorSize = 512,
            Md5        = "152023525154b45ab26687190bac94db",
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
            TestFile   = "DSKA0175.IMD.lz",
            MediaType  = MediaType.CBM_35_DD,
            Sectors    = 1600,
            SectorSize = 512,
            Md5        = "db38ecd93f28dd065927fed21917eed5",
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
            TestFile   = "DSKA0176.IMD.lz",
            MediaType  = MediaType.FDFORMAT_35_DD,
            Sectors    = 1640,
            SectorSize = 512,
            Md5        = "716262401bc69f2f440a9c156c21c9e9",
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
            TestFile   = "DSKA0177.IMD.lz",
            MediaType  = MediaType.DOS_35_DS_DD_9,
            Sectors    = 1640,
            SectorSize = 512,
            Md5        = "3c1e2264bd40f8f4da0bb58b1a5884c8",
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
            TestFile   = "DSKA0180.IMD.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 3200,
            SectorSize = 512,
            Md5        = "f206c0caa4e0eda37233ab6e89ab5493",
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
            TestFile   = "DSKA0181.IMD.lz",
            MediaType  = MediaType.DMF,
            Sectors    = 3360,
            SectorSize = 512,
            Md5        = "554492a7b41f4cd9068a3a2b70eb0e5f",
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
            TestFile   = "DSKA0182.IMD.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 3360,
            SectorSize = 512,
            Md5        = "8abdc433ac188c12a952ab0e5bc9fd02"
        },
        new()
        {
            TestFile   = "DSKA0183.IMD.lz",
            MediaType  = MediaType.FDFORMAT_35_HD,
            Sectors    = 3444,
            SectorSize = 512,
            Md5        = "2461e458438f0033bc5811fd6958ad02"
        },
        new()
        {
            TestFile   = "DSKA0184.IMD.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 1760,
            SectorSize = 1024,
            Md5        = "be75996696aa70ee9338297137556d83"
        },
        new()
        {
            TestFile   = "DSKA0185.IMD.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 1120,
            SectorSize = 2048,
            Md5        = "5a0f2bad567464288ec7ce935672870a"
        },
        new()
        {
            TestFile   = "DSKA0186.IMD.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 320,
            SectorSize = 4096,
            Md5        = "69f9f0b5c1fc00a8f398151df9d93ab5"
        },
        new()
        {
            TestFile   = "DSKA0191.IMD.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 496,
            SectorSize = 1024,
            Md5        = "4aa5855372a4e9210edff75eaacc3e4d"
        },
        new()
        {
            TestFile   = "DSKA0192.IMD.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 670,
            SectorSize = 2048,
            Md5        = "2bb276e16fc4c7614ae30dcfac18292f"
        },
        new()
        {
            TestFile   = "DSKA0194.IMD.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 356,
            SectorSize = 4096,
            Md5        = "74b61f5eaa4c7c13b72bfceb8566a932"
        },
        new()
        {
            TestFile   = "DSKA0196.IMD.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 960,
            SectorSize = 1024,
            Md5        = "e4625838148a4b7c6580c697cd47362c"
        },
        new()
        {
            TestFile   = "DSKA0197.IMD.lz",
            MediaType  = MediaType.ACORN_525_SS_DD_40,
            Sectors    = 640,
            SectorSize = 256,
            Md5        = "74f71ef3978fefce64689e8be18359ba"
        },
        new()
        {
            TestFile   = "DSKA0198.IMD.lz",
            MediaType  = MediaType.ACORN_525_SS_DD_80,
            Sectors    = 1280,
            SectorSize = 256,
            Md5        = "5c4e555b29a264f2a81f8a2b58bfc442"
        },
        new()
        {
            TestFile   = "DSKA0199.IMD.lz",
            MediaType  = MediaType.ACORN_525_DS_DD,
            Sectors    = 2560,
            SectorSize = 256,
            Md5        = "64ae73ac812bbf473a5d443de4d5dfbf"
        },
        new()
        {
            TestFile   = "DSKA0200.IMD.lz",
            MediaType  = MediaType.ACORN_35_DS_HD,
            Sectors    = 1600,
            SectorSize = 1024,
            Md5        = "a481bd5a8281dad089edbef390c136ed"
        },
        new()
        {
            TestFile   = "DSKA0201.IMD.lz",
            MediaType  = MediaType.ACORN_35_DS_DD,
            Sectors    = 800,
            SectorSize = 1024,
            Md5        = "85574aebeef03eb355bf8541955d06ea"
        },
        new()
        {
            TestFile   = "DSKA0202.IMD.lz",
            MediaType  = MediaType.ACORN_35_DS_HD,
            Sectors    = 1600,
            SectorSize = 1024,
            Md5        = "a481bd5a8281dad089edbef390c136ed"
        },
        new()
        {
            TestFile   = "DSKA0203.IMD.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 1232,
            SectorSize = 1024,
            Md5        = "908fd31b013b7d89a2aa47630adf24dd"
        },
        new()
        {
            TestFile   = "DSKA0204.IMD.lz",
            MediaType  = MediaType.DOS_525_SS_DD_9,
            Sectors    = 360,
            SectorSize = 512,
            Md5        = "46fce47baf08c6f093f2c355a603543d"
        },
        new()
        {
            TestFile   = "DSKA0205.IMD.lz",
            MediaType  = MediaType.DOS_35_DS_DD_9,
            Sectors    = 1440,
            SectorSize = 512,
            Md5        = "517cdd5e42a4673f733d1aedfb46770f"
        },
        new()
        {
            TestFile   = "DSKA0206.IMD.lz",
            MediaType  = MediaType.CBM_35_DD,
            Sectors    = 1600,
            SectorSize = 512,
            Md5        = "b3bdbc62fb96e3893dac3bccbde59ab0"
        },
        new()
        {
            TestFile   = "DSKA0207.IMD.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 3200,
            SectorSize = 512,
            Md5        = "02942b9dc9d3b1bc9335b73c99e6da2e"
        },
        new()
        {
            TestFile   = "DSKA0208.IMD.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 480,
            SectorSize = 1024,
            Md5        = "dfc9e8c7bd3d50f404d6f0b6ada20b0c"
        },
        new()
        {
            TestFile   = "DSKA0209.IMD.lz",
            MediaType  = MediaType.CBM_35_DD,
            Sectors    = 1600,
            SectorSize = 512,
            Md5        = "85574aebeef03eb355bf8541955d06ea"
        },
        new()
        {
            TestFile   = "DSKA0210.IMD.lz",
            MediaType  = MediaType.CBM_35_DD,
            Sectors    = 1600,
            SectorSize = 512,
            Md5        = "85574aebeef03eb355bf8541955d06ea"
        },
        new()
        {
            TestFile   = "DSKA0211.IMD.lz",
            MediaType  = MediaType.DOS_35_DS_DD_9,
            Sectors    = 1440,
            SectorSize = 512,
            Md5        = "647f14749f59be471aac04a71a079a64"
        },
        new()
        {
            TestFile   = "DSKA0212.IMD.lz",
            MediaType  = MediaType.DOS_35_DS_DD_9,
            Sectors    = 1440,
            SectorSize = 512,
            Md5        = "517cdd5e42a4673f733d1aedfb46770f"
        },
        new()
        {
            TestFile   = "DSKA0213.IMD.lz",
            MediaType  = MediaType.ACORN_35_DS_DD,
            Sectors    = 800,
            SectorSize = 1024,
            Md5        = "6ad92e9522e4ba902c01beecb5943bb1"
        },
        new()
        {
            TestFile   = "DSKA0214.IMD.lz",
            MediaType  = MediaType.ACORN_35_DS_HD,
            Sectors    = 1600,
            SectorSize = 1024,
            Md5        = "9a1a7d8f53fcfad7603fe585c6c7214c"
        },
        new()
        {
            TestFile   = "DSKA0215.IMD.lz",
            MediaType  = MediaType.ACORN_35_DS_HD,
            Sectors    = 1600,
            SectorSize = 1024,
            Md5        = "2a7a9b48551fd4d8b166bcfcbe1ca132"
        },
        new()
        {
            TestFile   = "DSKA0216.IMD.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 2880,
            SectorSize = 512,
            Md5        = "40199611e6e75bbc37ad6c52a5b77eae"
        },
        new()
        {
            TestFile   = "DSKA0218.IMD.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 5080,
            SectorSize = 512,
            Md5        = "fabacd63bd25f4c3db71523c21242bfb"
        },
        new()
        {
            TestFile   = "DSKA0219.IMD.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 9144,
            SectorSize = 512,
            Md5        = "0d1a1dfa4482422ff11fea76f8cef3a9"
        },
        new()
        {
            TestFile   = "DSKA0220.IMD.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 13716,
            SectorSize = 512,
            Md5        = "a6a67106457a20b46d05f2d9b27244f1"
        },
        new()
        {
            TestFile   = "DSKA0221.IMD.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 5120,
            SectorSize = 256,
            Md5        = "f92b2e52259531d50bfb403dc1274ab1"
        },
        new()
        {
            TestFile   = "DSKA0222.IMD.lz",
            MediaType  = MediaType.CBM_35_DD,
            Sectors    = 1600,
            SectorSize = 512,
            Md5        = "85574aebeef03eb355bf8541955d06ea"
        },
        new()
        {
            TestFile   = "DSKA0223.IMD.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 1600,
            SectorSize = 256,
            Md5        = "a5dc382d75ec46434b313e289c281d8c"
        },
        new()
        {
            TestFile   = "DSKA0224.IMD.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 1120,
            SectorSize = 256,
            Md5        = "f7f3775e74b8dee3a81130c6e3f3f92f"
        },
        new()
        {
            TestFile   = "DSKA0225.IMD.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 1056,
            SectorSize = 256,
            Md5        = "447efa963c19474508c503d037a3b429"
        },
        new()
        {
            TestFile   = "DSKA0226.IMD.lz",
            MediaType  = MediaType.ACORN_525_DS_DD,
            Sectors    = 2560,
            SectorSize = 256,
            Md5        = "b7669fa76ecf5634313675b001bb7fa2"
        },
        new()
        {
            TestFile   = "DSKA0227.IMD.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 5120,
            SectorSize = 256,
            Md5        = "676f1bc7764899912ab6ad8257c63a16"
        },
        new()
        {
            TestFile   = "DSKA0228.IMD.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 1120,
            SectorSize = 256,
            Md5        = "d72e86324d4d518996f6671751614800"
        },
        new()
        {
            TestFile   = "DSKA0232.IMD.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 621,
            SectorSize = 512,
            Md5        = "b76bd117ce24d933cdefe09b1de2164a"
        },
        new()
        {
            TestFile   = "DSKA0233.IMD.lz",
            MediaType  = MediaType.ATARI_525_SD,
            Sectors    = 720,
            SectorSize = 128,
            Md5        = "a769b7642a222d97a56c46f53833fafa"
        },
        new()
        {
            TestFile   = "DSKA0234.IMD.lz",
            MediaType  = MediaType.ACORN_525_DS_DD,
            Sectors    = 2560,
            SectorSize = 256,
            Md5        = "dfa733d034bb1f83d694dfa217910081"
        },
        new()
        {
            TestFile   = "DSKA0235.IMD.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 1600,
            SectorSize = 256,
            Md5        = "8260ee01a245aec2de162ee0d85f4b7f"
        },
        new()
        {
            TestFile   = "DSKA0236.IMD.lz",
            MediaType  = MediaType.ACORN_525_SS_SD_80,
            Sectors    = 800,
            SectorSize = 256,
            Md5        = "261c7a5a4298e9f050928dd770097c77"
        },
        new()
        {
            TestFile   = "DSKA0238.IMD.lz",
            MediaType  = MediaType.CBM_35_DD,
            Sectors    = 1600,
            SectorSize = 512,
            Md5        = "a47068ff73dfbea58c25daa5b9132a9e"
        },
        new()
        {
            TestFile   = "DSKA0240.IMD.lz",
            MediaType  = MediaType.ATARI_525_DD,
            Sectors    = 720,
            SectorSize = 256,
            Md5        = "d1ab955f0961ab94e6cf69f78134a84b"
        },
        new()
        {
            TestFile   = "DSKA0241.IMD.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 714,
            SectorSize = 256,
            Md5        = "8b62738f15bcc916a668eaa67eec86e7"
        },
        new()
        {
            TestFile   = "DSKA0242.IMD.lz",
            MediaType  = MediaType.NEC_35_HD_8,
            Sectors    = 1232,
            SectorSize = 1024,
            Md5        = "87a432496cb23b5c2299545500df3553",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 1232
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0243.IMD.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 1280,
            SectorSize = 256,
            Md5        = "9866ab8e58fa4be25010184aec4ad3aa"
        },
        new()
        {
            TestFile   = "DSKA0244.IMD.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 1280,
            SectorSize = 256,
            Md5        = "9dab329ae098b29889ab08278de38f95"
        },
        new()
        {
            TestFile   = "DSKA0245.IMD.lz",
            MediaType  = MediaType.CBM_35_DD,
            Sectors    = 1600,
            SectorSize = 512,
            Md5        = "0d71b4952dadbfb1061acc1f4640c787"
        },
        new()
        {
            TestFile   = "DSKA0246.IMD.lz",
            MediaType  = MediaType.CBM_35_DD,
            Sectors    = 1600,
            SectorSize = 512,
            Md5        = "af7ac6b5b9d2d57dad22dbb64ef7de38"
        },
        new()
        {
            TestFile   = "DSKA0247.IMD.lz",
            MediaType  = MediaType.ACORN_525_SS_DD_80,
            Sectors    = 1280,
            SectorSize = 256,
            Md5        = "f8f81f945aaad6fbfe7e2db1905302c1"
        },
        new()
        {
            TestFile   = "DSKA0248.IMD.lz",
            MediaType  = MediaType.ACORN_525_SS_DD_80,
            Sectors    = 1280,
            SectorSize = 256,
            Md5        = "f6f81c75b5ba45d91c1886c6dda9caee"
        },
        new()
        {
            TestFile   = "DSKA0250.IMD.lz",
            MediaType  = MediaType.ACORN_35_DS_DD,
            Sectors    = 800,
            SectorSize = 1024,
            Md5        = "d4809467b321991a9c772ad87fc8aa19"
        },
        new()
        {
            TestFile   = "DSKA0251.IMD.lz",
            MediaType  = MediaType.ACORN_525_DS_DD,
            Sectors    = 2560,
            SectorSize = 256,
            Md5        = "d075e50705f4ddca7ba4dbc981ec1176"
        },
        new()
        {
            TestFile   = "DSKA0252.IMD.lz",
            MediaType  = MediaType.ACORN_525_SS_DD_80,
            Sectors    = 1280,
            SectorSize = 256,
            Md5        = "9f86480c86bae33a5b444e4a7ed55048"
        },
        new()
        {
            TestFile   = "DSKA0253.IMD.lz",
            MediaType  = MediaType.ACORN_35_DS_DD,
            Sectors    = 800,
            SectorSize = 1024,
            Md5        = "629971775d902d1cc2658fc76f57e072"
        },
        new()
        {
            TestFile   = "DSKA0254.IMD.lz",
            MediaType  = MediaType.DOS_525_SS_DD_9,
            Sectors    = 360,
            SectorSize = 512,
            Md5        = "5dc0d482a773043d8683a84c8220df95",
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
            TestFile   = "DSKA0255.IMD.lz",
            MediaType  = MediaType.ACORN_525_DS_DD,
            Sectors    = 2560,
            SectorSize = 256,
            Md5        = "1ffb9d35fc8cd47fca44995f8f3ba6f0"
        },
        new()
        {
            TestFile   = "DSKA0258.IMD.lz",
            MediaType  = MediaType.NEC_35_HD_8,
            Sectors    = 1232,
            SectorSize = 1024,
            Md5        = "855943f9caecdcce9b06f0098d773c6b",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 1232
                }
            ]
        },
        new()
        {
            TestFile   = "DSKA0262.IMD.lz",
            MediaType  = MediaType.DOS_35_DS_DD_9,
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
            TestFile   = "DSKA0263.IMD.lz",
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
            TestFile   = "DSKA0264.IMD.lz",
            MediaType  = MediaType.FDFORMAT_35_DD,
            Sectors    = 1640,
            SectorSize = 512,
            Md5        = "77a1167b1b9043496e32b8578cde0ff0"
        },
        new()
        {
            TestFile   = "DSKA0265.IMD.lz",
            MediaType  = MediaType.DOS_35_DS_DD_9,
            Sectors    = 1640,
            SectorSize = 512,
            Md5        = "0bb420220e46e92f328aa82697decc05",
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
            TestFile   = "DSKA0266.IMD.lz",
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
            TestFile   = "DSKA0267.IMD.lz",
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
            TestFile   = "DSKA0268.IMD.lz",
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
            TestFile   = "DSKA0269.IMD.lz",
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
            TestFile   = "DSKA0270.IMD.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 3320,
            SectorSize = 512,
            Md5        = "1aef0a0ba233476db6567878c3c2b266"
        },
        new()
        {
            TestFile   = "DSKA0271.IMD.lz",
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
            TestFile   = "DSKA0272.IMD.lz",
            MediaType  = MediaType.FDFORMAT_35_HD,
            Sectors    = 3444,
            SectorSize = 512,
            Md5        = "a4f461af7fda5e93a7ab63fcbb7e7683"
        },
        new()
        {
            TestFile   = "DSKA0273.IMD.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 3444,
            SectorSize = 512,
            Md5        = "84e3f59e328f2e7fe50e3bfc2afcb915",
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
            TestFile   = "DSKA0280.IMD.lz",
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
            TestFile   = "DSKA0281.IMD.lz",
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
            TestFile   = "DSKA0282.IMD.lz",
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
            TestFile   = "DSKA0283.IMD.lz",
            MediaType  = MediaType.DOS_525_DS_DD_9,
            Sectors    = 720,
            SectorSize = 512,
            Md5        = "b81a4987f89936630b8ebc62e4bbce6e"
            /* TODO: IndexOutOfRangeException
            Partitions = new[]
            {
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 720
                }
            }
            */
        },
        new()
        {
            TestFile   = "DSKA0284.IMD.lz",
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
            TestFile   = "DSKA0285.IMD.lz",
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
            TestFile   = "DSKA0287.IMD.lz",
            MediaType  = MediaType.DOS_35_DS_DD_9,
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
            TestFile   = "DSKA0288.IMD.lz",
            MediaType  = MediaType.DOS_35_DS_DD_9,
            Sectors    = 1440,
            SectorSize = 512,
            Md5        = "1858c6cf93871bdac91e4c69c6511b2e",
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
            TestFile   = "DSKA0289.IMD.lz",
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
            TestFile   = "DSKA0290.IMD.lz",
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
            TestFile   = "DSKA0291.IMD.lz",
            MediaType  = MediaType.DOS_35_DS_DD_9,
            Sectors    = 1640,
            SectorSize = 512,
            Md5        = "8d5345c001d50ff81c683a20536a862f",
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
            TestFile   = "DSKA0299.IMD.lz",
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
            TestFile   = "DSKA0300.IMD.lz",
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
            TestFile   = "DSKA0301.IMD.lz",
            MediaType  = MediaType.DOS_525_DS_DD_8,
            Sectors    = 640,
            SectorSize = 512,
            Md5        = "56af9256cf71d5aac5fd5d363674bc49"
        },
        new()
        {
            TestFile   = "DSKA0302.IMD.lz",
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
            TestFile   = "DSKA0303.IMD.lz",
            MediaType  = MediaType.NEC_35_HD_15,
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
            TestFile   = "DSKA0304.IMD.lz",
            MediaType  = MediaType.DOS_35_DS_DD_9,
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
            TestFile   = "DSKA0305.IMD.lz",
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
            TestFile   = "DSKA0307.IMD.lz",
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
            TestFile   = "DSKA0308.IMD.lz",
            MediaType  = MediaType.CBM_35_DD,
            Sectors    = 1600,
            SectorSize = 512,
            Md5        = "bbe58e26b8f8f822cd3edfd37a4e4924"
        },
        new()
        {
            TestFile   = "DSKA0311.IMD.lz",
            MediaType  = MediaType.FDFORMAT_35_HD,
            Sectors    = 3444,
            SectorSize = 512,
            Md5        = "b9b6ebdf711364c979de7cf70c3a438a"
        },
        new()
        {
            TestFile   = "DSKA0314.IMD.lz",
            MediaType  = MediaType.DOS_35_DS_DD_9,
            Sectors    = 1440,
            SectorSize = 512,
            Md5        = "d37424f367f545acbb397f2bed766843"
        },
        new()
        {
            TestFile   = "DSKA0316.IMD.lz",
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
            TestFile   = "DSKA0317.IMD.lz",
            MediaType  = MediaType.DMF,
            Sectors    = 3360,
            SectorSize = 512,
            Md5        = "acf6604559ae8217f7869823e2429024",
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
            TestFile   = "DSKA0318.IMD.lz",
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
            TestFile   = "DSKA0319.IMD.lz",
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
            TestFile   = "DSKA0320.IMD.lz",
            MediaType  = MediaType.DMF,
            Sectors    = 3360,
            SectorSize = 512,
            Md5        = "4f2a8d036fefd6c6c88d99eda3aa12b7",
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
            TestFile   = "DSKA0322.IMD.lz",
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
            TestFile   = "md1dd_rx01.imd.lz",
            MediaType  = MediaType.RX01,
            Sectors    = 2002,
            SectorSize = 128,
            Md5        = "5b4e36d92b180c3845387391cb5a1c64"
        },
        new()
        {
            TestFile   = "md1qd_rx50.imd.lz",
            MediaType  = MediaType.RX50,
            Sectors    = 800,
            SectorSize = 512,
            Md5        = "ccd4431139755c58f340681f63510642",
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
            TestFile   = "md2hd_nec.imd.lz",
            MediaType  = MediaType.NEC_35_HD_8,
            Sectors    = 1232,
            SectorSize = 1024,
            Md5        = "fd54916f713d01b670c1a5df5e74a97f",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 1232
                }
            ]
        },
        new()
        {
            TestFile   = "mf2dd_2mgui.imd.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 164,
            SectorSize = 16384,
            Md5        = "623b224f63d65ae3b6c3ddadadf3b836"
        },
        new()
        {
            TestFile   = "mf2dd_2m.imd.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 987,
            SectorSize = 1024,
            Md5        = "08b530d8c25d785b20c93a1a7a6468a0"
        },
        new()
        {
            TestFile   = "mf2dd_fdformat_800.imd.lz",
            MediaType  = MediaType.CBM_35_DD,
            Sectors    = 1600,
            SectorSize = 512,
            Md5        = "c533488a21098a62c85f1649abda2803",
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
            TestFile   = "mf2dd_fdformat_820.imd.lz",
            MediaType  = MediaType.FDFORMAT_35_DD,
            Sectors    = 1640,
            SectorSize = 512,
            Md5        = "db9cfb6eea18820b7a7e0b5b45594471",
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
            TestFile   = "mf2dd_freedos.imd.lz",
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
            TestFile   = "mf2dd.imd.lz",
            MediaType  = MediaType.DOS_35_DS_DD_9,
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
            TestFile   = "mf2hd_2mgui.imd.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 164,
            SectorSize = 16384,
            Md5        = "adafed1fac3d1a181380bdb590249385"
        },
        new()
        {
            TestFile   = "mf2hd_2m.imd.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 1812,
            SectorSize = 1024,
            Md5        = "c741c78eecd673f8fc49e77459871940"
        },
        new()
        {
            TestFile   = "mf2hd_fdformat_168.imd.lz",
            MediaType  = MediaType.DMF,
            Sectors    = 3360,
            SectorSize = 512,
            Md5        = "03c2af6a8ebf4bd6f530335de34ae5dd",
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
            TestFile   = "mf2hd_fdformat_172.imd.lz",
            MediaType  = MediaType.FDFORMAT_35_HD,
            Sectors    = 3444,
            SectorSize = 512,
            Md5        = "9dea1e119a73a21a38d134f36b2e5564"
        },
        new()
        {
            TestFile   = "mf2hd_freedos.imd.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 3444,
            SectorSize = 512,
            Md5        = "00037cbdffce26d5c2deec3d58455061",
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
            TestFile   = "mf2hd.imd.lz",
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
            TestFile   = "mf2hd_xdf.imd.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 670,
            SectorSize = 2048,
            Md5        = "4c3dcc7d2d325f55f35643d929cfba91"
        }
    ];
}