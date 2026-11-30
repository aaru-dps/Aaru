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

namespace Aaru.Tests.Archives._7zip;

/// <summary>ZIP archives created by 7-Zip using BZIP2, DEFLATE64, LZMA and PPMd compression methods.</summary>
[TestFixture]
public class Zip : ArchiveTest
{
    public override string   DataFolder => Path.Combine(Consts.TestFilesRoot, "Archive formats", "7ZIP", "ZIP");
    public override IArchive Plugin     => new Aaru.Archives.Zip();

    public override ArchiveTestExpected[] Tests =>
    [
        new()
        {
            TestFile   = Path.Combine("BZIP2", "1FILE.ZIP"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("DEFLATE64", "1FILE.ZIP"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("LZMA", "1FILE.ZIP"),
            EntryCount = 1
        },
        new()
        {
            TestFile   = Path.Combine("PPMd", "1FILE.ZIP"),
            EntryCount = 1
        }
    ];
}