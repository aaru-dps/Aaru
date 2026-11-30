// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Rar.cs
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

/// <summary>RAR archives</summary>
[TestFixture]
public class Rar : ArchiveTest
{
    public override string   DataFolder => Path.Combine(Consts.TestFilesRoot, "Archive formats", "RAR");
    public override IArchive Plugin     => new Aaru.Archives.Rar();

    public override ArchiveTestExpected[] Tests =>
    [
        new()
        {
            TestFile   = Path.Combine("1FILE", "DEFAULTS.RAR"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "M0.RAR"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "M1.RAR"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "M2.RAR"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "M3.RAR"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "M4.RAR"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "M5.RAR"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "M5_MM.RAR"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "DEFAULTS.RAR"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "M0.RAR"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "M1.RAR"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "M2.RAR"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "M3.RAR"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "M4.RAR"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "M5.RAR"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "M5_MM.RAR"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "M5_MM_S.RAR"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = "FSSETTER.RAR",
            EntryCount = 1072
        }
    ];
}