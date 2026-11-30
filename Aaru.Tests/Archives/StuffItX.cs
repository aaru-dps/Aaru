// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : StuffItX.cs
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

/// <summary>StuffIt X archives</summary>
[TestFixture]
public class StuffItX : ArchiveTest
{
    public override string   DataFolder => Path.Combine(Consts.TestFilesRoot, "Archive formats", "StuffIt X");
    public override IArchive Plugin     => new Aaru.Archives.StuffItX();

    public override ArchiveTestExpected[] Tests =>
    [
        new()
        {
            TestFile   = Path.Combine("1FILE", "analysis.sitx"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "binary.sitx"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "defaults.sitx"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "fastest.sitx"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "none.sitx"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "text.sitx"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "tradeoff.sitx"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "analysis.sitx"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "binary.sitx"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "defaults.sitx"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "fastest.sitx"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "none.sitx"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "text.sitx"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "tradeoff.sitx"),
            EntryCount = 31
        }
    ];
}