// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : HTFS.cs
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

namespace Aaru.Tests.Filesystems;

[TestFixture]
public class HPUXIntegral() : ReadOnlyFilesystemTest("hpux_integral")
{
    public override string DataFolder =>
        Path.Combine(Consts.TestFilesRoot, "Filesystems", "HP-UX Integral PC");

    public override IFilesystem Plugin     => new Aaru.Filesystems.HPUXIntegral();
    public override bool        Partitions => false;

    public override FileSystemTest[] Tests =>
    [
        new()
        {
            TestFile    = "Memomaker.img",
            MediaType   = MediaType.ECMA_100,
            Sectors     = 1440,
            SectorSize  = 512,
            Clusters    = 262,
            ClusterSize = 1024,
            VolumeName  = "Memo"
        },
        new()
        {
            TestFile    = "HP-UX 1.0.0 Apps [3.5].scp.td0",
            MediaType   = MediaType.Unknown,
            Sectors     = 1404,
            SectorSize  = 512,
            Clusters    = 693,
            ClusterSize = 1024,
            VolumeName  = "apps"
        },
        new()
        {
            TestFile    = "HP-UX 1.0.0 Commands [3.5].scp.td0",
            MediaType   = MediaType.Unknown,
            Sectors     = 1404,
            SectorSize  = 512,
            Clusters    = 693,
            ClusterSize = 1024,
            VolumeName  = "hp-ux"
        },
        new()
        {
            TestFile    = "HP-UX 1.0.0 Diagnostic [3.5].scp.td0",
            MediaType   = MediaType.Unknown,
            Sectors     = 1404,
            SectorSize  = 512,
            Clusters    = 264,
            ClusterSize = 1024,
            VolumeName  = "diag"
        },
        new()
        {
            TestFile    = "HP-UX 1.0.0 System [3.5].scp.td0",
            MediaType   = MediaType.Unknown,
            Sectors     = 1404,
            SectorSize  = 512,
            Clusters    = 693,
            ClusterSize = 1024,
            VolumeName  = "System"
        },
        new()
        {
            TestFile    = "HP-UX Basic interpreter 5.0 [3.5].scp.td0",
            MediaType   = MediaType.Unknown,
            Sectors     = 1404,
            SectorSize  = 512,
            Clusters    = 693,
            ClusterSize = 1024,
            VolumeName  = "hptb"
        },
        new()
        {
            TestFile    = "HP-UX Basic utilities 5.0 [3.5].scp.td0",
            MediaType   = MediaType.Unknown,
            Sectors     = 1404,
            SectorSize  = 512,
            Clusters    = 693,
            ClusterSize = 1024,
            VolumeName  = "hptb_u"
        }
    ];
}