// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : NWFS386.cs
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

namespace Aaru.Tests.Filesystems.NWFS386;

[TestFixture]
public class MBR() : ReadOnlyFilesystemTest("nwfs386")
{
    public override string DataFolder =>
        Path.Combine(Consts.TestFilesRoot, "Filesystems", "NetWare File System (32-bit)");
    public override IFilesystem Plugin     => new Aaru.Filesystems.NWFS386();
    public override bool        Partitions => true;

    public override FileSystemTest[] Tests =>
    [
        new()
        {
            TestFile    = "netware_3.12.aif",
            MediaType   = MediaType.GENERIC_HDD,
            Sectors     = 2097152,
            SectorSize  = 512,
            Clusters    = 256316,
            ClusterSize = 4096,
            VolumeName  = "VOLUMELABEL"
        },
        new()
        {
            TestFile    = "netware-3.12d-fssetter.aif",
            MediaType   = MediaType.GENERIC_HDD,
            Sectors     = 4194304,
            SectorSize  = 512,
            Clusters    = 513609,
            ClusterSize = 4096,
            VolumeName  = "FSSETTER"
        },
        new()
        {
            TestFile    = "netware-4.11sp9-fssetter.aif",
            MediaType   = MediaType.GENERIC_HDD,
            Sectors     = 4194304,
            SectorSize  = 512,
            Clusters    = 32688,
            ClusterSize = 65536,
            VolumeName  = "FSSETTER"
        },
        new()
        {
            TestFile    = "netware-4.2sp9-fssetter.aif",
            MediaType   = MediaType.GENERIC_HDD,
            Sectors     = 4194304,
            SectorSize  = 512,
            Clusters    = 32690,
            ClusterSize = 65536,
            VolumeName  = "FSSETTER"
        },
        new()
        {
            TestFile    = "netware-5.0sp6a-fssetter.aif",
            MediaType   = MediaType.GENERIC_HDD,
            Sectors     = 4194304,
            SectorSize  = 512,
            Clusters    = 32691,
            ClusterSize = 65536,
            VolumeName  = "FSSETTER"
        },
        new()
        {
            TestFile    = "netware-5.1sp8-fssetter.aif",
            MediaType   = MediaType.GENERIC_HDD,
            Sectors     = 4194304,
            SectorSize  = 512,
            Clusters    = 32691,
            ClusterSize = 65536,
            VolumeName  = "FSSETTER"
        },
        new()
        {
            TestFile    = "netware-5.1sp8-fssetter-compressed.aif",
            MediaType   = MediaType.GENERIC_HDD,
            Sectors     = 4194304,
            SectorSize  = 512,
            Clusters    = 32691,
            ClusterSize = 65536,
            VolumeName  = "FSSETTER"
        }
    ];
}