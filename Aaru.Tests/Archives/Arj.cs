// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Arj.cs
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

/// <summary>ARJ archives</summary>
[TestFixture]
public class Arj : ArchiveTest
{
    public override string   DataFolder => Path.Combine(Consts.TestFilesRoot, "Archive formats", "ARJ");
    public override IArchive Plugin     => new Aaru.Archives.Arj();

    public override ArchiveTestExpected[] Tests =>
    [
        new()
        {
            TestFile   = Path.Combine("1FILE", "NOPASS", "DEFAULTS.ARJ"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "NOPASS", "M0.ARJ"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "NOPASS", "M1.ARJ"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "NOPASS", "M2.ARJ"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "NOPASS", "M3.ARJ"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "NOPASS", "M4.ARJ"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "PASSWORD", "DEFAULTS.ARJ"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "PASSWORD", "M0.ARJ"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "PASSWORD", "M0_HG!.ARJ"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "PASSWORD", "M1.ARJ"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "PASSWORD", "M1_HG!.ARJ"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "PASSWORD", "M2.ARJ"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "PASSWORD", "M2_HG!.ARJ"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "PASSWORD", "M3.ARJ"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "PASSWORD", "M3_HG!.ARJ"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "PASSWORD", "M4.ARJ"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "PASSWORD", "M4_HG!.ARJ"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "NOPASS", "DEFAULTS.ARJ"),
            EntryCount = 29
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "NOPASS", "M0.ARJ"),
            EntryCount = 29
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "NOPASS", "M1.ARJ"),
            EntryCount = 29
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "NOPASS", "M2.ARJ"),
            EntryCount = 29
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "NOPASS", "M3.ARJ"),
            EntryCount = 29
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "NOPASS", "M4.ARJ"),
            EntryCount = 29
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "PASSWORD", "DEFAULTS.ARJ"),
            EntryCount = 29
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "PASSWORD", "M0.ARJ"),
            EntryCount = 29
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "PASSWORD", "M0_HG!.ARJ"),
            EntryCount = 29
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "PASSWORD", "M1.ARJ"),
            EntryCount = 29
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "PASSWORD", "M1_HG!.ARJ"),
            EntryCount = 29
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "PASSWORD", "M2.ARJ"),
            EntryCount = 29
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "PASSWORD", "M2_HG!.ARJ"),
            EntryCount = 29
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "PASSWORD", "M3.ARJ"),
            EntryCount = 29
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "PASSWORD", "M3_HG!.ARJ"),
            EntryCount = 29
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "PASSWORD", "M4.ARJ"),
            EntryCount = 29
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "PASSWORD", "M4_HG!.ARJ"),
            EntryCount = 29
        },
        new()
        {
            TestFile   = "FSSETTER.ARJ",
            EntryCount = 1053
        }
    ];
}