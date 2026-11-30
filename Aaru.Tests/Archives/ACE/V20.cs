// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : V20.cs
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

namespace Aaru.Tests.Archives.ACE;

/// <summary>ACE archives created by ACE 2.0</summary>
[TestFixture]
public class V20 : ArchiveTest
{
    public override string   DataFolder => Path.Combine(Consts.TestFilesRoot, "Archive formats", "ACE", "2.0");
    public override IArchive Plugin     => new Aaru.Archives.Ace();

    public override ArchiveTestExpected[] Tests =>
    [
        new()
        {
            TestFile   = Path.Combine("1FILE", "DEFAULTS.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "M0.ACE"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "M1.ACE"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "M2.ACE"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "M3.ACE"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "M4.ACE"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "M5.ACE"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "M5_C2-.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "M5_C2D.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "M5_C2E.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "M5_C2P.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "M5_C2S.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "M5_D1024.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "M5_D128.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "M5_D2048.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "M5_D256.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "M5_D32.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "M5_D4096.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "M5_D512.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "M5_D64.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "M5_RR.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "M5_S-.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "M5_S.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "NOPASS", "DEFAULTS.ACE"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("1FILE", "PASSWORD", "DEFAULTS.ACE"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "M0.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "M1.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "M2.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "M3.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "M4.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "M5MD1024.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "M5_MD128.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "M5MD2048.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "M5_MD256.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "M5_MD32.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "M5MD4096.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "M5_MD512.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = Path.Combine("CORPUS", "M5_MD64.ACE"),
            EntryCount = 31
        },
        new()
        {
            TestFile   = "FSSETTER.ACE",
            EntryCount = 1077
        }
    ];
}