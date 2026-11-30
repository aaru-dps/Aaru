// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : V12.cs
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
// ReSharper disable CheckNamespace

using System.IO;
using Aaru.CommonTypes.Interfaces;
using NUnit.Framework;

namespace Aaru.Tests.Archives.ACE;

/// <summary>ACE archives created by ACE 1.2</summary>
[TestFixture]
public class V12 : ArchiveTest
{
    public override string   DataFolder => Path.Combine(Consts.TestFilesRoot, "Archive formats", "ACE", "1.2");
    public override IArchive Plugin     => new Aaru.Archives.Ace();

    public override ArchiveTestExpected[] Tests =>
    [
        new()
        {
            TestFile   = Path.Combine("1FILE", "NOPASS", "DEFAULTS.ACE"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "NOPASS", "M0_D1024.ACE"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "NOPASS", "M0_D128.ACE"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "NOPASS", "M0_D256.ACE"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "NOPASS", "M0_D32.ACE"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "NOPASS", "M0_D512.ACE"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "NOPASS", "M0_D64.ACE"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "NOPASS", "M1_D1024.ACE"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "NOPASS", "M1_D128.ACE"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "NOPASS", "M1_D256.ACE"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "NOPASS", "M1_D32.ACE"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "NOPASS", "M1_D512.ACE"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "NOPASS", "M1_D64.ACE"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "NOPASS", "M2_D1024.ACE"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "NOPASS", "M2_D128.ACE"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "NOPASS", "M2_D256.ACE"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "NOPASS", "M2_D32.ACE"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "NOPASS", "M2_D512.ACE"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "NOPASS", "M2_D64.ACE"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "NOPASS", "M3_D1024.ACE"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "NOPASS", "M3_D128.ACE"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "NOPASS", "M3_D256.ACE"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "NOPASS", "M3_D32.ACE"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "NOPASS", "M3_D512.ACE"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "NOPASS", "M3_D64.ACE"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "NOPASS", "M4_D1024.ACE"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "NOPASS", "M4_D128.ACE"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "NOPASS", "M4_D256.ACE"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "NOPASS", "M4_D32.ACE"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "NOPASS", "M4_D512.ACE"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "NOPASS", "M4_D64.ACE"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "NOPASS", "M5_D1024.ACE"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "NOPASS", "M5_D128.ACE"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "NOPASS", "M5_D256.ACE"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "NOPASS", "M5_D32.ACE"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "NOPASS", "M5_D32RR.ACE"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "NOPASS", "M5_D512.ACE"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "NOPASS", "M5_D64.ACE"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "PASSWORD", "M5_D32RR.ACE"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "NOSOLID", "NOPASS", "DEFAULTS.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "NOSOLID", "NOPASS", "M0_D32.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "NOSOLID", "NOPASS", "M1_D1024.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "NOSOLID", "NOPASS", "M1_D128.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "NOSOLID", "NOPASS", "M1_D256.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "NOSOLID", "NOPASS", "M1_D32.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "NOSOLID", "NOPASS", "M1_D512.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "NOSOLID", "NOPASS", "M1_D64.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "NOSOLID", "NOPASS", "M2_D1024.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "NOSOLID", "NOPASS", "M2_D128.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "NOSOLID", "NOPASS", "M2_D256.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "NOSOLID", "NOPASS", "M2_D32.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "NOSOLID", "NOPASS", "M2_D512.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "NOSOLID", "NOPASS", "M2_D64.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "NOSOLID", "NOPASS", "M3_D1024.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "NOSOLID", "NOPASS", "M3_D128.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "NOSOLID", "NOPASS", "M3_D256.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "NOSOLID", "NOPASS", "M3_D32.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "NOSOLID", "NOPASS", "M3_D512.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "NOSOLID", "NOPASS", "M3_D64.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "NOSOLID", "NOPASS", "M4_D1024.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "NOSOLID", "NOPASS", "M4_D128.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "NOSOLID", "NOPASS", "M4_D256.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "NOSOLID", "NOPASS", "M4_D32.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "NOSOLID", "NOPASS", "M4_D512.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "NOSOLID", "NOPASS", "M4_D64.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "NOSOLID", "NOPASS", "M5_D1024.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "NOSOLID", "NOPASS", "M5_D128.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "NOSOLID", "NOPASS", "M5_D256.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "NOSOLID", "NOPASS", "M5_D32.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "NOSOLID", "NOPASS", "M5_D512.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "NOSOLID", "NOPASS", "M5_D64.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "NOSOLID", "PASSWORD", "DEFAULTS.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "SOLID", "NOPASS", "M0_D32.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "SOLID", "NOPASS", "M1_D1024.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "SOLID", "NOPASS", "M1_D128.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "SOLID", "NOPASS", "M1_D256.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "SOLID", "NOPASS", "M1_D32.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "SOLID", "NOPASS", "M1_D512.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "SOLID", "NOPASS", "M1_D64.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "SOLID", "NOPASS", "M2_D1024.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "SOLID", "NOPASS", "M2_D128.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "SOLID", "NOPASS", "M2_D256.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "SOLID", "NOPASS", "M2_D32.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "SOLID", "NOPASS", "M2_D512.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "SOLID", "NOPASS", "M2_D64.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "SOLID", "NOPASS", "M3_D1024.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "SOLID", "NOPASS", "M3_D128.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "SOLID", "NOPASS", "M3_D256.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "SOLID", "NOPASS", "M3_D32.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "SOLID", "NOPASS", "M3_D512.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "SOLID", "NOPASS", "M3_D64.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "SOLID", "NOPASS", "M4_D1024.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "SOLID", "NOPASS", "M4_D128.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "SOLID", "NOPASS", "M4_D256.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "SOLID", "NOPASS", "M4_D32.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "SOLID", "NOPASS", "M4_D512.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "SOLID", "NOPASS", "M4_D64.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "SOLID", "NOPASS", "M5_D1024.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "SOLID", "NOPASS", "M5_D128.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "SOLID", "NOPASS", "M5_D256.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "SOLID", "NOPASS", "M5_D32.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "SOLID", "NOPASS", "M5_D512.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "SOLID", "NOPASS", "M5_D64.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "SOLID", "PASSWORD", "DEFAULTS.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = "FSSETTER.ACE",
            EntryCount = 1079
        }
    ];
}