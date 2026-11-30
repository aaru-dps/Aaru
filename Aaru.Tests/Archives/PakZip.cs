// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : PakZip.cs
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

/// <summary>ZIP archives created by PAK</summary>
[TestFixture]
public class PakZip : ArchiveTest
{
    public override string   DataFolder => Path.Combine(Consts.TestFilesRoot, "Archive formats", "PAK");
    public override IArchive Plugin     => new Aaru.Archives.Zip();

    public override ArchiveTestExpected[] Tests =>
    [
        new()
        {
            TestFile   = Path.Combine("1FILE", "Z.ZIP"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "Z_O.ZIP"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "ZS.ZIP"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "ZS_O.ZIP"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "Z.ZIP"),
            EntryCount = 29
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "Z_O.ZIP"),
            EntryCount = 29
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "ZS.ZIP"),
            EntryCount = 29
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "ZS_O.ZIP"),
            EntryCount = 29
        },
        new()
        {
            TestFile   = Path.Combine("ZIP", "FSSETTER.ZIP"),
            EntryCount = 1054
        }
    ];
}