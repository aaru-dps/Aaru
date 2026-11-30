// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : StuffIt50.cs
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

/// <summary>StuffIt 5 archives</summary>
[TestFixture]
public class StuffIt50 : ArchiveTest
{
    public override string   DataFolder => Path.Combine(Consts.TestFilesRoot, "Archive formats", "StuffIt", "5.0");
    public override IArchive Plugin     => new Aaru.Archives.StuffIt5();

    public override ArchiveTestExpected[] Tests =>
    [
        new()
        {
            TestFile   = Path.Combine("1FILE", "FAST.SIT"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "MAXIMUM.SIT"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "NONE.SIT"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "FAST.SIT"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "MAXIMUM.SIT"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "NONE.SIT"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = "FSSETTER.SIT",
            EntryCount = 317
        }
    ];
}