// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : MBR.cs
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

namespace Aaru.Tests.Filesystems.NSS;

[TestFixture]
public class MBR() : ReadOnlyFilesystemTest("nss")
{
    public override string DataFolder =>
        Path.Combine(Consts.TestFilesRoot, "Filesystems", "Novell Storage Services");
    public override IFilesystem Plugin     => new Aaru.Filesystems.NSS();
    public override bool        Partitions => true;

    public override FileSystemTest[] Tests =>
    [
        new()
        {
            TestFile    = "netware-6.5sp8-fssetter.aif",
            MediaType   = MediaType.GENERIC_HDD,
            Sectors     = 4194304,
            SectorSize  = 512,
            Clusters    = 523776,
            ClusterSize = 4096,
            VolumeName  = "FSSETTER",
            VolumeSerial = "c16ec560-f354-01f1-8001-e46b813a306a"
        },
        new()
        {
            TestFile     = "netware-6.0sp5-fssetter.aif",
            MediaType    = MediaType.GENERIC_HDD,
            Sectors      = 4194304,
            SectorSize   = 512,
            Clusters     = 524032,
            ClusterSize  = 4096,
            VolumeName   = "FSSETTER",
            VolumeSerial = "48bbcba6-f35c-01f1-8000-16fc69f03c5b"
        },
        new()
        {
            TestFile     = "netware-6.5sp8-fssetter-compressed.aif",
            MediaType    = MediaType.GENERIC_HDD,
            Sectors      = 4194304,
            SectorSize   = 512,
            Clusters     = 523776,
            ClusterSize  = 4096,
            VolumeName   = "FSSETTER",
            VolumeSerial = "ab1783a4-f360-01f1-8000-5184694e8e0e"
        },
        new()
        {
            TestFile     = "netware-6.5sp8-fssetter-multivolume.aif",
            MediaType    = MediaType.GENERIC_HDD,
            Sectors      = 4194304,
            SectorSize   = 512,
            Clusters     = 523776,
            ClusterSize  = 4096,
            VolumeName   = "FSSETTER",
            VolumeSerial = "ae9b894c-f362-01f1-8000-ac42e32d3296"
        },
        new()
        {
            TestFile     = "oes-2-fssetter.aif",
            MediaType    = MediaType.GENERIC_HDD,
            Sectors      = 4194304,
            SectorSize   = 512,
            Clusters     = 523776,
            ClusterSize  = 4096,
            VolumeName   = "FSSETTER",
            VolumeSerial = "70511c00-f377-01f1-8000-3dcb9593ef80"
        }
    ];
}