// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : UkvFdi.cs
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
public class UkvFdi : BlockMediaImageTest
{
    public override string      DataFolder => Path.Combine(Consts.TestFilesRoot, "Media image formats", "UKV FDI");
    public override IMediaImage Plugin     => new Aaru.Images.UkvFdi();

    public override BlockImageTestExpected[] Tests =>
    [
        new()
        {
            TestFile   = "#Z80_6.fdi.lz",
            MediaType  = MediaType.CompactFloppy,
            Sectors    = 2560,
            SectorSize = 256,
            Md5        = "f3e5e4ec8adbcd64b89a32c7e5702913",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 2560
                }
            ]
        },
        new()
        {
            TestFile   = "BASE.fdi.lz",
            MediaType  = MediaType.CompactFloppy,
            Sectors    = 800,
            SectorSize = 1024,
            Md5        = "4e207777e27e09415c533f63426cacef",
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
            TestFile   = "BIG PAPERBOARD BOX disk121.fdi.lz",
            MediaType  = MediaType.CompactFloppy,
            Sectors    = 1600,
            SectorSize = 512,
            Md5        = "f38fd2a5dd407123103a1a6c07ab1c4c",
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
            TestFile   = "BlackRaven-2 Disk1.fdi.lz",
            MediaType  = MediaType.CompactFloppy,
            Sectors    = 792,
            SectorSize = 1024,
            Md5        = "039440897d91d39b242af927332e9570",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 792
                }
            ]
        },
        new()
        {
            TestFile   = "DomenOS.fdi.lz",
            MediaType  = MediaType.CompactFloppy,
            Sectors    = 2560,
            SectorSize = 256,
            Md5        = "d563559a436791426156d82552b4fc37",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 2560
                }
            ]
        },
        new()
        {
            TestFile   = "GALLOWS.fdi.lz",
            MediaType  = MediaType.CompactFloppy,
            Sectors    = 1670,
            SectorSize = 512,
            Md5        = "a190ba2ebbc824048485fee5b6d2bf9b",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 1670
                }
            ]
        },
        new()
        {
            TestFile   = "IS_BASE.fdi.lz",
            MediaType  = MediaType.CompactFloppy,
            Sectors    = 800,
            SectorSize = 1024,
            Md5        = "e6de11706907dcfc154476827b72321e",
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
            TestFile   = "ISDOS4.fdi.lz",
            MediaType  = MediaType.CompactFloppy,
            Sectors    = 800,
            SectorSize = 1024,
            Md5        = "45234db132524bc89acbe3271f2d7506",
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
            TestFile   = "locomot.fdi.lz",
            MediaType  = MediaType.CompactFloppy,
            Sectors    = 834,
            SectorSize = 1024,
            Md5        = "3182426c2aa022b076955fd1e2852f1f",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 834
                }
            ]
        },
        new()
        {
            TestFile   = "MTVMIX.fdi.lz",
            MediaType  = MediaType.CompactFloppy,
            Sectors    = 2560,
            SectorSize = 256,
            Md5        = "5fc75d65ed1fdd2c39263a531ce3e9d6",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 2560
                }
            ]
        },
        new()
        {
            TestFile   = "MUS54.fdi.lz",
            MediaType  = MediaType.CompactFloppy,
            Sectors    = 2560,
            SectorSize = 256,
            Md5        = "cf4eeb598a48add84749df0094975947",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 2560
                }
            ]
        },
        new()
        {
            TestFile   = "ol_nemo_001-037.fdi.lz",
            MediaType  = MediaType.CompactFloppy,
            Sectors    = 800,
            SectorSize = 1024,
            Md5        = "e193562cab49ed87166d68675d8b4b68",
            Partitions =
            [
                new BlockPartitionVolumes
                {
                    Start  = 0,
                    Length = 800
                }
            ]
        }
    ];
}