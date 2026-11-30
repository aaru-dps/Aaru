// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Amg.cs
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

/// <summary>AMG archives</summary>
[TestFixture]
public class Amg : ArchiveTest
{
    public override string   DataFolder => Path.Combine(Consts.TestFilesRoot, "Archive formats", "AMG");
    public override IArchive Plugin     => new Aaru.Archives.Amg();

    public override ArchiveTestExpected[] Tests =>
    [
        new()
        {
            TestFile   = Path.Combine("1FILE", "DEFAULTS.AMG"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "MF.AMG"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "ML.AMG"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "MM.AMG"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "MN.AMG"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "MS.AMG"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "DEFAULTS.AMG"),
            EntryCount = 29
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "MF.AMG"),
            EntryCount = 29
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "ML.AMG"),
            EntryCount = 29
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "MM.AMG"),
            EntryCount = 29
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "MN.AMG"),
            EntryCount = 29
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "MS.AMG"),
            EntryCount = 29
        },
        new()
        {
            TestFile   = "FSSETTER.AMG",
            EntryCount = 1065
        }
    ];
}