// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Zip.cs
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

namespace Aaru.Tests.Archives.X1;

/// <summary>ZIP archives created by X1</summary>
[TestFixture]
public class Zip : ArchiveTest
{
    public override string   DataFolder => Path.Combine(Consts.TestFilesRoot, "Archive formats", "X1");
    public override IArchive Plugin     => new Aaru.Archives.Zip();

    public override ArchiveTestExpected[] Tests =>
    [
        new()
        {
            TestFile   = Path.Combine("ZIP", "1FILE", "DEFAULTS.ZIP"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("ZIP", "1FILE", "M0.ZIP"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("ZIP", "1FILE", "M1.ZIP"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("ZIP", "1FILE", "M8.ZIP"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("ZIP", "CORPUS", "DEFAULTS.ZIP"),
            EntryCount = 29
        },
        new()
        {
            TestFile   = Path.Combine("ZIP", "CORPUS", "M0.ZIP"),
            EntryCount = 29
        },
        new()
        {
            TestFile   = Path.Combine("ZIP", "CORPUS", "M1.ZIP"),
            EntryCount = 29
        },
        new()
        {
            TestFile   = Path.Combine("ZIP", "CORPUS", "M8.ZIP"),
            EntryCount = 29
        }
    ];
}