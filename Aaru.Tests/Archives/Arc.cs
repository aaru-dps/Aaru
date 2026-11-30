// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Arc.cs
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

namespace Aaru.Tests.Archives;

/// <summary>ARC archives created by SEA ARC and compatible archivers</summary>
[TestFixture]
public class Arc : ArchiveTest
{
    public override string   DataFolder => Path.Combine(Consts.TestFilesRoot, "Archive formats", "ARC");
    public override IArchive Plugin     => new Aaru.Archives.Arc();

    public override ArchiveTestExpected[] Tests =>
    [
        new()
        {
            TestFile   = Path.Combine("3.10", "1FILE.ARC"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("3.10", "CALGARY.ARC"),
            EntryCount = 18
        },
        new()
        {
            TestFile   = Path.Combine("4.20", "1FILE.ARC"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("4.20", "CALGARY.ARC"),
            EntryCount = 18
        },
        new()
        {
            TestFile   = Path.Combine("4.30", "1FILE.ARC"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("4.30", "CALGARY.ARC"),
            EntryCount = 18
        },
        new()
        {
            TestFile   = Path.Combine("4.52", "1FILE.ARC"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("4.52", "CALGARY.ARC"),
            EntryCount = 18
        },
        new()
        {
            TestFile   = Path.Combine("5.10", "1FILE.ARC"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("5.10", "CALGARY.ARC"),
            EntryCount = 18
        },
        new()
        {
            TestFile   = Path.Combine("6.02", "1FILE", "5.ARC"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("6.02", "1FILE", "5S.ARC"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("6.02", "1FILE", "DEFAULTS.ARC"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("6.02", "1FILE", "PASSWORD.ARC"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("6.02", "1FILE", "S.ARC"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("6.02", "CORPUS", "DEFAULTS.ARC"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("6.02", "CORPUS", "S.ARC"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("6.02", "FSSETTER.ARC"),
            EntryCount = 1062
        },
        new()
        {
            TestFile   = Path.Combine("7.10", "1FILE", "5.ARC"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("7.10", "1FILE", "6.ARC"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("7.10", "1FILE", "DEFAULTS.ARC"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("7.10", "1FILE", "Q.ARC"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("7.10", "1FILE", "S.ARC"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("7.10", "CORPUS", "6.ARC"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("7.10", "CORPUS", "DEFAULTS.ARC"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("7.10", "CORPUS", "Q.ARC"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("7.10", "CORPUS", "S.ARC"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("7.10", "FSSETTER.ARC"),
            EntryCount = 1078
        },
        new()
        {
            TestFile   = Path.Combine("Method 3", "1FILE.ARC"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("Method 3", "CALGARY.ARC"),
            EntryCount = 18
        },
        new()
        {
            TestFile   = Path.Combine("Method 8", "1FILE.ARC"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("Method 8", "CALGARY.ARC"),
            EntryCount = 18
        },
        new()
        {
            TestFile   = Path.Combine("Method 9", "1FILE.ARC"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("Method 9", "CALGARY.ARC"),
            EntryCount = 18
        },
        new()
        {
            TestFile   = "method4.arc",
            EntryCount = 1
        },
        new()
        {
            TestFile   = "method6.arc",
            EntryCount = 1
        },
        new()
        {
            TestFile   = "method8.arc",
            EntryCount = 1
        }
    ];
}