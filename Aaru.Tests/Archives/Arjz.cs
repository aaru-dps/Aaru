// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Arjz.cs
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

/// <summary>ARJ archives created by ARJZ</summary>
[TestFixture]
public class Arjz : ArchiveTest
{
    public override string   DataFolder => Path.Combine(Consts.TestFilesRoot, "Archive formats", "ARJZ");
    public override IArchive Plugin     => new Aaru.Archives.Arj();

    public override ArchiveTestExpected[] Tests =>
    [
        new()
        {
            TestFile   = Path.Combine("1FILE", "DEFAULTS.ARJ"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "MP1.ARJ"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "MP2.ARJ"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "MP3.ARJ"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "MP4.ARJ"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "MP5.ARJ"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "MP6.ARJ"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "MP7.ARJ"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "MP8.ARJ"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "MP9.ARJ"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "DEFAULTS.ARJ"),
            EntryCount = 29
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "MP1.ARJ"),
            EntryCount = 29
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "MP2.ARJ"),
            EntryCount = 29
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "MP3.ARJ"),
            EntryCount = 29
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "MP4.ARJ"),
            EntryCount = 29
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "MP5.ARJ"),
            EntryCount = 29
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "MP6.ARJ"),
            EntryCount = 29
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "MP7.ARJ"),
            EntryCount = 29
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "MP8.ARJ"),
            EntryCount = 29
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "MP9.ARJ"),
            EntryCount = 29
        },
        new()
        {
            TestFile   = "FSSETTER.ARJ",
            EntryCount = 1053
        },
        new()
        {
            TestFile   = Path.Combine("NEW", "1FILE.ARZ"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("NEW", "CORPUS.ARZ"),
            EntryCount = 18
        },
        new()
        {
            TestFile   = Path.Combine("OLD", "1FILE.ARZ"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("OLD", "CORPUS.ARZ"),
            EntryCount = 18
        }
    ];
}