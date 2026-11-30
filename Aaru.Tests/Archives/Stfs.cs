// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Stfs.cs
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

/// <summary>Xbox 360 STFS packages (CON, LIVE and PIRS)</summary>
[TestFixture]
public class Stfs : ArchiveTest
{
    public override string   DataFolder => Path.Combine(Consts.TestFilesRoot, "Archive formats", "STFS");
    public override IArchive Plugin     => new Aaru.Archives.Stfs();

    public override ArchiveTestExpected[] Tests =>
    [
        new()
        {
            TestFile   = Path.Combine("Arcade titles", "DIG DUG", "Content", "0000000000000000", "58410836", "000D0000", "1CB06F2C59A3E025DA79F497A414DCEB0AB2726158"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("Avatar items", "Baby Dragon", "Content", "0000000000000000", "584109DB", "00009000", "00001000000341E3CFE59957584109DB"),
            EntryCount = 3
        },
        new()
        {
            TestFile   = Path.Combine("DLCs", "Zune", "Zune", "Content", "0000000000000000", "584807DC", "00000002", "7BA933FEC98BDEF42BE7185E9717C2EB998FCA1558"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("Gamer pictures", "Aegis Wing", "Content", "0000000000000000", "5841083C", "00020000", "5841083c"),
            EntryCount = 4
        },
        new()
        {
            TestFile   = Path.Combine("Game trailers", "Castle of Illusion", "Content", "0000000000000000", "584112C7", "000C0000", "9D370833EFDAF4D638C58ACE4CD905D30CB51D8458"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("Savegames", "4B4D07DF", "00000001", "save_0"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("Themes", "Halo", "Halo", "Content", "0000000000000000", "4D53084C", "00030000", "49712E0F7CBD7751BFA32EB5C23AF8D2EB01238C4D"),
            EntryCount = 6
        },
        new()
        {
            TestFile   = Path.Combine("Themes", "Halo", "Halo", "Content", "0000000000000000", "FFFE07D1", "00030000", "halo2theme"),
            EntryCount = 6
        },
        new()
        {
            TestFile   = Path.Combine("Title updates", "Youtube", "Content", "0000000000000000", "423607D3", "000B0000", "tu00000002_00000000"),
            EntryCount = 52
        }
    ];
}