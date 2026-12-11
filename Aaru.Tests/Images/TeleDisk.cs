// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : TeleDisk.cs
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
public class TeleDisk : BlockMediaImageTest
{
    public override string      DataFolder => Path.Combine(Consts.TestFilesRoot, "Media image formats", "TeleDisk");
    public override IMediaImage Plugin     => new Aaru.Images.TeleDisk();

    public override BlockImageTestExpected[] Tests =>
    [
        new()
        {
            TestFile   = "md2dd8.td0.lz",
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
            TestFile   = "md2dd_fdformat_f400.td0.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 800,
            SectorSize = 512,
            Md5        = "0aef12c906b744101b932d799ca88a78"
        },
        new()
        {
            TestFile   = "md2dd_fdformat_f410.td0.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 820,
            SectorSize = 512,
            Md5        = "348d12add1ed226cd712a4a6a10d1a34",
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
            TestFile   = "md2dd_fdformat_f720.td0.lz",
            MediaType  = MediaType.ECMA_78_2,
            Sectors    = 1440,
            SectorSize = 512,
            Md5        = "1c36b819cfe355c11360bc120c9216fe",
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
            TestFile   = "md2dd_fdformat_f800.td0.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 1600,
            SectorSize = 512,
            Md5        = "25114403c11e337480e2afc4e6e32108",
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
            TestFile   = "md2dd_fdformat_f820.td0.lz",
            MediaType  = MediaType.FDFORMAT_525_DD,
            Sectors    = 1640,
            SectorSize = 512,
            Md5        = "3d7760ddaa55cd258057773d15106b78",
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
            TestFile   = "md2dd_freedos_800s.td0.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 800,
            SectorSize = 512,
            Md5        = "29054ef703394ee3b35e849468a412ba"
        },
        new()
        {
            TestFile   = "md2dd_maxiform_1640s.td0.lz",
            MediaType  = MediaType.FDFORMAT_525_DD,
            Sectors    = 1640,
            SectorSize = 512,
            Md5        = "c91e852828c2aeee2fc94a6adbeed0ae",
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
            TestFile   = "md2dd_maxiform_840s.td0.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 840,
            SectorSize = 512,
            Md5        = "efb6cfe53a6770f0ae388cb2c7f46264",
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
            TestFile   = "md2dd_qcopy_1476s.td0.lz",
            MediaType  = MediaType.Unknown,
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
            TestFile   = "md2dd_qcopy_1600s.td0.lz",
            MediaType  = MediaType.Unknown,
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
            TestFile   = "md2dd_qcopy_1640s.td0.lz",
            MediaType  = MediaType.FDFORMAT_525_DD,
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
            TestFile   = "md2dd.td0.lz",
            MediaType  = MediaType.DOS_525_DS_DD_9,
            Sectors    = 720,
            SectorSize = 512,
            Md5        = "6213897b7dbf263f12abf76901d43862"
        },
        new()
        {
            TestFile   = "md2hd_fdformat_f144.td0.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 2880,
            SectorSize = 512,
            Md5        = "073a172879a71339ef4b00ebb47b67fc",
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
            TestFile   = "md2hd_fdformat_f148.td0.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 2952,
            SectorSize = 512,
            Md5        = "d9890897130d0fc1eee3dbf4d9b0440f",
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
            TestFile   = "md2hd_maxiform_2788s.td0.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 2788,
            SectorSize = 512,
            Md5        = "09ca721aa883d5bbaa422c7943b0782c",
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
            TestFile   = "md2hd.td0.lz",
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
            TestFile   = "md2hd_xdf.td0.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 32,
            SectorSize = 512,
            Md5        = "c3510de539f3bbb34a734b3d653f482f"
        },
        new()
        {
            TestFile   = "mf2dd_fdformat_800.td0.lz",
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
            TestFile   = "mf2dd_fdformat_820.td0.lz",
            MediaType  = MediaType.Unknown,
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
            TestFile   = "mf2dd_fdformat_f800.td0.lz",
            MediaType  = MediaType.CBM_35_DD,
            Sectors    = 1600,
            SectorSize = 512,
            Md5        = "26532a62985b51a2c3b877a57f6d257b",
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
            TestFile   = "mf2dd_fdformat_f820.td0.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 1640,
            SectorSize = 512,
            Md5        = "a7771acff766557cc23b8c6943b588f9",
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
            TestFile   = "mf2dd_freedos_1600s.td0.lz",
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
            TestFile   = "mf2dd_freedos.td0.lz",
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
            TestFile   = "mf2dd_maxiform_1600s.td0.lz",
            MediaType  = MediaType.CBM_35_DD,
            Sectors    = 1600,
            SectorSize = 512,
            Md5        = "56af87802a9852e6e01e08d544740816",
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
            TestFile   = "mf2dd_qcopy_1494s.td0.lz",
            MediaType  = MediaType.Unknown,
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
            TestFile   = "mf2dd_qcopy_1600s.td0.lz",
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
            TestFile   = "mf2dd_qcopy_1660s.td0.lz",
            MediaType  = MediaType.Unknown,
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
            TestFile   = "mf2dd.td0.lz",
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
            TestFile   = "mf2hd_2m_max.td0.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 1160,
            SectorSize = 2048,
            Md5        = "0393fbfee10e47c71e0fb7b39237be49"
        },
        new()
        {
            TestFile   = "mf2hd_2m.td0.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 1812,
            SectorSize = 1024,
            Md5        = "c741c78eecd673f8fc49e77459871940"
        },
        new()
        {
            TestFile   = "mf2hd_alt_adv.td0.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 2880,
            SectorSize = 512,
            Md5        = "1d32a686b7675c7a4f88c15522738432"
        },
        new()
        {
            TestFile   = "mf2hd_alt_dos_adv.td0.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 2880,
            SectorSize = 512,
            Md5        = "8aea37782c507baf6b294467249b4608"
        },
        new()
        {
            TestFile   = "mf2hd_alt_dos.td0.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 2880,
            SectorSize = 512,
            Md5        = "8aea37782c507baf6b294467249b4608"
        },
        new()
        {
            TestFile   = "mf2hd_alt.td0.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 2880,
            SectorSize = 512,
            Md5        = "1d32a686b7675c7a4f88c15522738432"
        },
        new()
        {
            TestFile   = "mf2hd_dmf.td0.lz",
            MediaType  = MediaType.DMF,
            Sectors    = 3360,
            SectorSize = 512,
            Md5        = "28764d4f69c3865e2af71a41ca3f432f"
        },
        new()
        {
            TestFile   = "mf2hd_fdformat_168.td0.lz",
            MediaType  = MediaType.DMF,
            Sectors    = 3360,
            SectorSize = 512,
            Md5        = "03c2af6a8ebf4bd6f530335de34ae5dd"
        },
        new()
        {
            TestFile   = "mf2hd_fdformat_172.td0.lz",
            MediaType  = MediaType.DMF_82,
            Sectors    = 3444,
            SectorSize = 512,
            Md5        = "9dea1e119a73a21a38d134f36b2e5564"
        },
        new()
        {
            TestFile   = "mf2hd_fdformat_f168.td0.lz",
            MediaType  = MediaType.DMF,
            Sectors    = 3360,
            SectorSize = 512,
            Md5        = "7e3bf04f3660dd1052a335dc99441e44",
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
            TestFile   = "mf2hd_fdformat_f16.td0.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 3200,
            SectorSize = 512,
            Md5        = "8eb8cb310feaf03c69fffd4f6e729847",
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
            TestFile   = "mf2hd_fdformat_f172.td0.lz",
            MediaType  = MediaType.DMF_82,
            Sectors    = 3444,
            SectorSize = 512,
            Md5        = "a58fd062f024b95714f1223a8bc2232f",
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
            TestFile   = "mf2hd_freedos_3360s.td0.lz",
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
            TestFile   = "mf2hd_freedos_3486s.td0.lz",
            MediaType  = MediaType.Unknown,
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
            TestFile   = "mf2hd_freedos.td0.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 3486,
            SectorSize = 512,
            Md5        = "dbd52e9e684f97d9e2292811242bb24e",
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
            TestFile   = "mf2hd_maxiform_3200s.td0.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 3200,
            SectorSize = 512,
            Md5        = "3c4becd695ed25866d39966a9a93c2d9",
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
            TestFile   = "mf2hd_qcopy_2460s.td0.lz",
            MediaType  = MediaType.Unknown,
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
            TestFile   = "mf2hd_qcopy_2720s.td0.lz",
            MediaType  = MediaType.Unknown,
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
            TestFile   = "mf2hd_qcopy_2788s.td0.lz",
            MediaType  = MediaType.Unknown,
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
            TestFile   = "mf2hd_qcopy_2880s.td0.lz",
            MediaType  = MediaType.Unknown,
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
            TestFile   = "mf2hd_qcopy_2952s.td0.lz",
            MediaType  = MediaType.Unknown,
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
            TestFile   = "mf2hd_qcopy_3200s.td0.lz",
            MediaType  = MediaType.Unknown,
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
            TestFile   = "mf2hd_qcopy_3320s.td0.lz",
            MediaType  = MediaType.Unknown,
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
            TestFile   = "mf2hd_qcopy_3360s.td0.lz",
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
            TestFile   = "mf2hd_qcopy_3486s.td0.lz",
            MediaType  = MediaType.Unknown,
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
            TestFile   = "mf2hd.td0.lz",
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
            TestFile   = "mf2hd_xdf_adv.td0.lz",
            MediaType  = MediaType.XDF_35,
            Sectors    = 672,
            SectorSize = 512,
            Md5        = "2b4eff2b001e10958d0744ed65694abc"
        },
        new()
        {
            TestFile   = "mf2hd_xdf.td0.lz",
            MediaType  = MediaType.XDF_35,
            Sectors    = 672,
            SectorSize = 512,
            Md5        = "2b4eff2b001e10958d0744ed65694abc"
        },
        new()
        {
            TestFile   = "fm/8inch__zobx-ssd.td0.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 1232,
            SectorSize = 512,
            Md5        = "ca881b296d3becc680eb21dbb460cfbe"
        },
        new()
        {
            TestFile   = "fm/Altos__Altos_8000_Family_disk_images__Non-DMA_Version_-_single_density_format__ALTS8CPM.TD0.lz",
            MediaType  = MediaType.ECMA_54,
            Sectors    = 2002,
            SectorSize = 128,
            Md5        = "7e1ebf455128f1ef8628c97820b44526"
        },
        new()
        {
            TestFile   = "fm/amstrad1512__2-GEM1.TD0.lz",
            MediaType  = MediaType.DOS_525_DS_DD_9,
            Sectors    = 720,
            SectorSize = 512,
            Md5        = "ecdb190b4d857aaeea14020b384e8bfe"
        },
        new()
        {
            TestFile   = "fm/atari__800basic.td0.lz",
            MediaType  = MediaType.ATARI_525_SD,
            Sectors    = 720,
            SectorSize = 128,
            Md5        = "e479a1c9fa22e77a81de264ad65e2e79"
        },
        new()
        {
            TestFile   = "fm/bigboard__60kcpm22.td0.lz",
            MediaType  = MediaType.ECMA_54,
            Sectors    = 2002,
            SectorSize = 128,
            Md5        = "cc6b96a9b83a6db81a6142a113a928ba"
        },
        new()
        {
            TestFile   = "fm/cpt__cpt2365.td0.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 1232,
            SectorSize = 256,
            Md5        = "07f5ba613e0246c1aa4457439ff30966"
        },
        new()
        {
            TestFile   = "fm/cromemco__cdos256a.td0.lz",
            MediaType  = MediaType.ATARI_525_SD,
            Sectors    = 720,
            SectorSize = 128,
            Md5        = "eebc4d7a82eaad656ab4f6255a1d9367"
        },
        new()
        {
            TestFile   = "fm/eagle__avleagle.td0.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 630,
            SectorSize = 128,
            Md5        = "416f46ab6c74ab99803747d13f6177f0"
        },
        new()
        {
            TestFile   = "fm/Intel__MDS__MDS_II__isis_II__16210701.td0.lz",
            MediaType  = MediaType.ECMA_54,
            Sectors    = 2002,
            SectorSize = 128,
            Md5        = "1359d5c584206fcda06f2bb3dc902199"
        },
        new()
        {
            TestFile   = "fm/lnw__dos-boot.td0.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 350,
            SectorSize = 256,
            Md5        = "d3d40cac674cd33ce3065fddc704a4dc"
        },
        new()
        {
            TestFile   = "fm/magnum__fc100dis.td0.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 1968,
            SectorSize = 128,
            Md5        = "ec84d5bd858f03a863d75c3b60cab645"
        },
        new()
        {
            TestFile   = "fm/osborne__os1basic.td0.lz",
            MediaType  = MediaType.ACORN_525_SS_SD_40,
            Sectors    = 400,
            SectorSize = 256,
            Md5        = "34c7de608bd84081cd2cc34d624969d9"
        },
        new()
        {
            TestFile   = "fm/sage__cpm68kb1.td0.lz",
            MediaType  = MediaType.ECMA_54,
            Sectors    = 2002,
            SectorSize = 128,
            Md5        = "c9d5c3a55a99c77087ff6057e4446fa6"
        },
        new()
        {
            TestFile   = "fm/xerox-820-cpm__disks__820-I__teledisk__sssd.td0.lz",
            MediaType  = MediaType.ATARI_525_SD,
            Sectors    = 720,
            SectorSize = 128,
            Md5        = "ec6215d07394c6fbf0f3680a298798d4"
        },
        new()
        {
            TestFile   = "fm/xerox-820-cpm__disks__820-II__teledisk__8202wp8.td0.lz",
            MediaType  = MediaType.ECMA_54,
            Sectors    = 2002,
            SectorSize = 128,
            Md5        = "37d51326d852c2c1bd2b6b1201f2ea67"
        },
        new()
        {
            TestFile   = "fm/xerox-820-cpm__disks__other-xerox__860__teledisk__860-d3.td0.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 634,
            SectorSize = 512,
            Md5        = "38af6b0630dd78a7a444921b58c51250"
        },
        new()
        {
            TestFile   = "lzw_1x/dec__decdstar.td0.lz",
            MediaType  = MediaType.RX50,
            Sectors    = 800,
            SectorSize = 512,
            Md5        = "578daf200bbd0dcbcd7a8e3be5856673"
        },
        new()
        {
            TestFile   = "lzw_1x/dec__decovrbw.td0.lz",
            MediaType  = MediaType.RX50,
            Sectors    = 800,
            SectorSize = 512,
            Md5        = "fac0b708aebce5601a4b39e357d16c60"
        },
        new()
        {
            TestFile   = "lzw_1x/dec__decrbw86.td0.lz",
            MediaType  = MediaType.RX50,
            Sectors    = 800,
            SectorSize = 512,
            Md5        = "f943e548503ecd2a0fda80b453581469"
        },
        new()
        {
            TestFile   = "lzw_1x/dec__decrbw96.td0.lz",
            MediaType  = MediaType.RX50,
            Sectors    = 800,
            SectorSize = 512,
            Md5        = "d34dae94d0a01cb54fc4d8c95a4ba607"
        },
        new()
        {
            TestFile   = "lzw_1x/dec__decrstar.td0.lz",
            MediaType  = MediaType.RX50,
            Sectors    = 800,
            SectorSize = 512,
            Md5        = "7e90590d07274f985b77367b865f6cb0"
        },
        new()
        {
            TestFile   = "lzw_1x/dec__decwstar.td0.lz",
            MediaType  = MediaType.RX50,
            Sectors    = 800,
            SectorSize = 512,
            Md5        = "35034299110f89586c4d4f35a2a57a54"
        },
        new()
        {
            TestFile   = "v1x_normal/md2__mombasic.td0.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 200,
            SectorSize = 1024,
            Md5        = "6c9d447c42b7a658a4636e5a4a41f95b"
        },
        new()
        {
            TestFile   = "v1x_normal/misc__coco2.td0.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 630,
            SectorSize = 256,
            Md5        = "8105ecbed57c381536b79a024ecb5aa1"
        }
    ];
}