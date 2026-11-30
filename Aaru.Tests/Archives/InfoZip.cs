// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : InfoZip.cs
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

/// <summary>ZIP archives created by Info-ZIP</summary>
[TestFixture]
public class InfoZip : ArchiveTest
{
    public override string   DataFolder => Path.Combine(Consts.TestFilesRoot, "Archive formats", "INFOZIP");
    public override IArchive Plugin     => new Aaru.Archives.Zip();

    public override ArchiveTestExpected[] Tests =>
    [
        new()
        {
            TestFile   = Path.Combine("1FILE", "0.ZIP"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "1.ZIP"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "2.ZIP"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "3.ZIP"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "4.ZIP"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "5.ZIP"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "6.ZIP"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "7.ZIP"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "8.ZIP"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "9.ZIP"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "0.ZIP"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "1.ZIP"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "2.ZIP"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "3.ZIP"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "4.ZIP"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "5.ZIP"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "6.ZIP"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "7.ZIP"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "8.ZIP"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "9.ZIP"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = "FSSETTER.ZIP",
            EntryCount = 1079
        }
    ];
}