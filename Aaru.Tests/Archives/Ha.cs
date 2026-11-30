// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Ha.cs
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

/// <summary>HA archives</summary>
[TestFixture]
public class Ha : ArchiveTest
{
    public override string   DataFolder => Path.Combine(Consts.TestFilesRoot, "Archive formats", "HA");
    public override IArchive Plugin     => new Aaru.Archives.Ha();

    public override ArchiveTestExpected[] Tests =>
    [
        new()
        {
            TestFile   = Path.Combine("1FILE", "ASC.HA"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "CPY.HA"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "DEFAULTS.HA"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "HSC.HA"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "ASC.HA"),
            EntryCount = 29
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "CPY.HA"),
            EntryCount = 29
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "DEFAULTS.HA"),
            EntryCount = 29
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "HSC.HA"),
            EntryCount = 29
        },
        new()
        {
            TestFile   = "FSSETTER.HA",
            EntryCount = 1059
        }
    ];
}