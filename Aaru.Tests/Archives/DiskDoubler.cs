// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : DiskDoubler.cs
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

/// <summary>DiskDoubler archives</summary>
[TestFixture]
public class DiskDoubler : ArchiveTest
{
    public override string   DataFolder => Path.Combine(Consts.TestFilesRoot, "Archive formats", "DiskDoubler");
    public override IArchive Plugin     => new Aaru.Archives.DiskDoubler();

    public override ArchiveTestExpected[] Tests =>
    [
        new()
        {
            TestFile   = Path.Combine("1FILE", "AD1.DD"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "AD2.DD"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "DD1.DD"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "DD2.DD"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "DD3.DD"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "AD1.DD"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "AD2.DD"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "DD1.DD"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "DD2.DD"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "DD3.DD"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = "FSSETTER.DD",
            EntryCount = 317
        }
    ];
}