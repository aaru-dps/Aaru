// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Pfdc.cs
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

namespace Aaru.Tests.Images.pce;

/// <summary>Reading the PCE emulator's floppy disk container images of HxC's reference disks</summary>
[TestFixture]
public class Pfdc : BlockMediaImageTest
{
    /// <inheritdoc />
    public override string DataFolder => Path.Combine(Consts.TestFilesRoot, "Media image formats", "pce", "pfdc");

    /// <inheritdoc />
    public override IMediaImage Plugin => new PFDC();

    /// <inheritdoc />
    public override BlockImageTestExpected[] Tests =>
    [
        new()
        {
            TestFile   = "md1dd_8.pfdc.lz",
            MediaType  = MediaType.DOS_525_SS_DD_8,
            Sectors    = 320,
            SectorSize = 512,
            Md5        = "8308e749af855a3ded48d474eb7c305e"
        },
        new()
        {
            TestFile   = "md1dd.pfdc.lz",
            MediaType  = MediaType.DOS_525_SS_DD_9,
            Sectors    = 360,
            SectorSize = 512,
            Md5        = "b7b8a69b10ee4ec921aa8eea232fdd75"
        },
        new()
        {
            TestFile   = "md2dd_8.pfdc.lz",
            MediaType  = MediaType.DOS_525_DS_DD_8,
            Sectors    = 640,
            SectorSize = 512,
            Md5        = "f4a77a2d2a1868dc18e8b92032d02fd2"
        },
        new()
        {
            TestFile   = "md2dd.pfdc.lz",
            MediaType  = MediaType.DOS_525_DS_DD_9,
            Sectors    = 720,
            SectorSize = 512,
            Md5        = "099d95ac42d1a8010f914ac64ede7a70"
        },
        new()
        {
            TestFile   = "md2hd_nec.pfdc.lz",
            MediaType  = MediaType.NEC_525_HD,
            Sectors    = 1232,
            SectorSize = 1024,
            Md5        = "fd54916f713d01b670c1a5df5e74a97f"
        },
        new()
        {
            TestFile   = "md2hd.pfdc.lz",
            MediaType  = MediaType.DOS_525_HD,
            Sectors    = 2400,
            SectorSize = 512,
            Md5        = "3df7cd10044af75d77e8936af0dbf9ff"
        },
        new()
        {
            TestFile   = "mf1dd_10.pfdc.lz",
            MediaType  = MediaType.RX50,
            Sectors    = 800,
            SectorSize = 512,
            Md5        = "d75d3e79d9c5051922d4c2226fa4a6ff"
        },
        new()
        {
            TestFile   = "mf1dd_11.pfdc.lz",
            MediaType  = MediaType.ATARI_35_SS_DD_11,
            Sectors    = 880,
            SectorSize = 512,
            Md5        = "e16ed33a1a466826562c681d8bdf3e27"
        },
        new()
        {
            TestFile   = "mf1dd_gcr.pfdc.lz",
            MediaType  = MediaType.AppleSonySS,
            Sectors    = 800,
            SectorSize = 512,
            Md5        = "c5d92544c3e78b7f0a9b4baaa9a64eec"
        },
        new()
        {
            TestFile   = "mf2dd_10.pfdc.lz",
            MediaType  = MediaType.CBM_35_DD,
            Sectors    = 1600,
            SectorSize = 512,
            Md5        = "fd48b2c12097cbc646b4a93ef4f92259"
        },
        new()
        {
            TestFile   = "mf2dd_11.pfdc.lz",
            MediaType  = MediaType.CBM_AMIGA_35_DD,
            Sectors    = 1760,
            SectorSize = 512,
            Md5        = "512f7175e753e2e2ad620d448c42545d"
        },
        new()
        {
            TestFile   = "mf2dd_fdformat_800.pfdc.lz",
            MediaType  = MediaType.CBM_35_DD,
            Sectors    = 1600,
            SectorSize = 512,
            Md5        = "c533488a21098a62c85f1649abda2803"
        },
        new()
        {
            TestFile   = "mf2dd_fdformat_820.pfdc.lz",
            MediaType  = MediaType.FDFORMAT_35_DD,
            Sectors    = 1640,
            SectorSize = 512,
            Md5        = "db9cfb6eea18820b7a7e0b5b45594471"
        },
        new()
        {
            TestFile   = "mf2dd_freedos.pfdc.lz",
            MediaType  = MediaType.CBM_35_DD,
            Sectors    = 1600,
            SectorSize = 512,
            Md5        = "1ff7649b679ba22ff20d39ff717dbec8"
        },
        new()
        {
            TestFile   = "mf2dd_gcr.pfdc.lz",
            MediaType  = MediaType.AppleSonyDS,
            Sectors    = 1600,
            SectorSize = 512,
            Md5        = "93e71b9ecdb39d3ec9245b4f451856d4"
        },
        new()
        {
            TestFile   = "mf2dd.pfdc.lz",
            MediaType  = MediaType.DOS_35_DS_DD_9,
            Sectors    = 1440,
            SectorSize = 512,
            Md5        = "de3f85896f771b7e5bc4c9e3926d64e4"
        },
        new()
        {
            TestFile   = "mf2ed.pfdc.lz",
            MediaType  = MediaType.ECMA_147,
            Sectors    = 5760,
            SectorSize = 512,
            Md5        = "854d0d49a522b64af698e319a24cd68e"
        },
        new()
        {
            TestFile   = "mf2hd_2m_max.pfdc.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 3772,
            SectorSize = 512,
            Md5        = "cf7487f389e6a488fe7762a111981a5b"
        },
        new()
        {
            TestFile   = "mf2hd_2m.pfdc.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 3608,
            SectorSize = 512,
            Md5        = "f79df12896477c15c968b710b0d4e6fb"
        },
        new()
        {
            TestFile   = "mf2hd_fdformat_168.pfdc.lz",
            MediaType  = MediaType.DMF,
            Sectors    = 3360,
            SectorSize = 512,
            Md5        = "03c2af6a8ebf4bd6f530335de34ae5dd"
        },
        new()
        {
            TestFile   = "mf2hd_fdformat_172.pfdc.lz",
            MediaType  = MediaType.FDFORMAT_35_HD,
            Sectors    = 3444,
            SectorSize = 512,
            Md5        = "9dea1e119a73a21a38d134f36b2e5564"
        },
        new()
        {
            TestFile   = "mf2hd_freedos.pfdc.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 3486,
            SectorSize = 512,
            Md5        = "dbd52e9e684f97d9e2292811242bb24e"
        },
        new()
        {
            TestFile   = "mf2hd.pfdc.lz",
            MediaType  = MediaType.DOS_35_HD,
            Sectors    = 2880,
            SectorSize = 512,
            Md5        = "b4a602f67903c46eef62addb0780aa56"
        },
        new()
        {
            TestFile   = "mf2hd_xdf.pfdc.lz",
            MediaType  = MediaType.XDF_35,
            Sectors    = 3680,
            SectorSize = 512,
            Md5        = "6a4781d14a1838ef6f4c8bd72ef8c426"
        },
        new()
        {
            TestFile   = "mf2hd_xdf_teledisk.pfdc.lz",
            MediaType  = MediaType.XDF_35,
            Sectors    = 3680,
            SectorSize = 512,
            Md5        = "74f076e4cda7c075cc784edffc7d9a2a"
        },
        new()
        {
            TestFile   = "rx01.pfdc.lz",
            MediaType  = MediaType.RX01,
            Sectors    = 2002,
            SectorSize = 128,
            Md5        = "5b4e36d92b180c3845387391cb5a1c64"
        },
        new()
        {
            TestFile   = "rx50.pfdc.lz",
            MediaType  = MediaType.RX50,
            Sectors    = 800,
            SectorSize = 512,
            Md5        = "ccd4431139755c58f340681f63510642"
        }
    ];
}