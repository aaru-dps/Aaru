// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : NWFS286.cs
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

namespace Aaru.Tests.Filesystems.NWFS286;

[TestFixture]
public class MBR() : ReadOnlyFilesystemTest("nwfs286")
{
    public override string DataFolder =>
        Path.Combine(Consts.TestFilesRoot, "Filesystems", "NetWare File System (16-bit)");
    public override IFilesystem Plugin     => new Aaru.Filesystems.NWFS286();
    public override bool        Partitions => true;

    public override FileSystemTest[] Tests =>
    [
        new()
        {
            TestFile    = "netware-2.2-msdos622-fssetter.aif",
            MediaType   = MediaType.GENERIC_HDD,
            Sectors     = 241920,
            SectorSize  = 512,
            Clusters    = 29507,
            ClusterSize = 4096,
            VolumeName  = "FSSETTER"
        },
        new()
        {
            TestFile    = "netware-2.2-macos761-fssetter.aif",
            MediaType   = MediaType.GENERIC_HDD,
            Sectors     = 241920,
            SectorSize  = 512,
            Clusters    = 29507,
            ClusterSize = 4096,
            VolumeName  = "FSSETTER"
        },
        new()
        {
            TestFile    = "netware-2.2-win95-fssetter.aif",
            MediaType   = MediaType.GENERIC_HDD,
            Sectors     = 241920,
            SectorSize  = 512,
            Clusters    = 29507,
            ClusterSize = 4096,
            VolumeName  = "FSSETTER"
        }
    ];
}