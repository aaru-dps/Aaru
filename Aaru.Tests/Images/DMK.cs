// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : DMK.cs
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

/// <summary>TRS-80 DMK images, each with the IMD made of the same disk in <c>raw/</c> where there is one</summary>
[TestFixture]
public class Dmk : BlockMediaImageTest
{
    public override string      DataFolder => Path.Combine(Consts.TestFilesRoot, "Media image formats", "DMK");
    public override IMediaImage Plugin     => new Aaru.Images.Dmk();

    public override BlockImageTestExpected[] Tests =>
    [
        new()
        {
            TestFile   = "md1dd_trs80_mixed_mmsforth_24.dmk.lz",
            MediaType  = MediaType.Unknown,
            Sectors    = 205,
            SectorSize = 1024,
            Md5        = "17e08fd736007921469b4ddb801974be"
        },
        new()
        {
            TestFile   = "md1dd_trs80_model3_trsdos_13.dmk.lz",
            MediaType  = MediaType.ATARI_525_DD,
            Sectors    = 720,
            SectorSize = 256,
            Md5        = "8a925bd00029c144e1e42f861234f784"
        },
        new()
        {
            TestFile   = "md1dd_trs80_model4_trsdos_60.dmk.lz",
            MediaType  = MediaType.TRS80_525_SS_DD,
            Sectors    = 720,
            SectorSize = 256,
            Md5        = "80cb37116a1825de91519adc760eb263"
        },
        new()
        {
            TestFile   = "md1dd_trs80_trsdos_62f.dmk.lz",
            MediaType  = MediaType.TRS80_525_SS_DD,
            Sectors    = 720,
            SectorSize = 256,
            Md5        = "056c0f891e795e11131f64eff50fe45f"
        },
        new()
        {
            TestFile   = "md1sd_8_cpm_zsid.dmk.lz",
            MediaType  = MediaType.RX01,
            Sectors    = 2002,
            SectorSize = 128,
            Md5        = "0b1760c7b6331f45fb328b2a8c9f48e9"
        },
        new()
        {
            TestFile   = "md1sd_trs80_disk_scope.dmk.lz",
            MediaType  = MediaType.TRS80_525_SS_SD_35,
            Sectors    = 350,
            SectorSize = 256,
            Md5        = "642fa188ec0baec11cd78d3f47d028c1"
        },
        new()
        {
            TestFile   = "md1sd_trs80_ldos_514.dmk.lz",
            MediaType  = MediaType.TRS80_525_SS_SD_35,
            Sectors    = 350,
            SectorSize = 256,
            Md5        = "8ea71c9b426446ae2caf4c9821be354b"
        },
        new()
        {
            TestFile   = "md1sd_trs80_newdos_plus.dmk.lz",
            MediaType  = MediaType.TRS80_525_SS_SD_35,
            Sectors    = 350,
            SectorSize = 256,
            Md5        = "fce73a6fa848edec872dbd6abd8a936c"
        }
    ];
}