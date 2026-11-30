// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Pak.cs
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

/// <summary>ARC-format archives created by PAK</summary>
[TestFixture]
public class Pak : ArchiveTest
{
    public override string   DataFolder => Path.Combine(Consts.TestFilesRoot, "Archive formats", "PAK");
    public override IArchive Plugin     => new Aaru.Archives.Arc();

    public override ArchiveTestExpected[] Tests =>
    [
        new()
        {
            TestFile   = Path.Combine("1FILE", "C.PAK"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "CR.PAK"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "DEFAULTS.PAK"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "O.PAK"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "PASSWORD.PAK"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "S.PAK"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "Z_C.PAK"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "Z_CR.PAK"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "Z_S.PAK"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "ZS_C.PAK"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "ZS_CR.PAK"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "ZS_S.PAK"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "C.PAK"),
            EntryCount = 29
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "CR.PAK"),
            EntryCount = 29
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "DEFAULTS.PAK"),
            EntryCount = 29
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "O.PAK"),
            EntryCount = 29
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "P.PAK"),
            EntryCount = 29
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "S.PAK"),
            EntryCount = 29
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "Z_C.PAK"),
            EntryCount = 29
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "Z_CR.PAK"),
            EntryCount = 29
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "Z_S.PAK"),
            EntryCount = 29
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "ZS_C.PAK"),
            EntryCount = 29
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "ZS_CR.PAK"),
            EntryCount = 29
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "ZS_S.PAK"),
            EntryCount = 29
        },
        new()
        {
            TestFile   = "FSSETTER.PAK",
            EntryCount = 1054
        }
    ];
}