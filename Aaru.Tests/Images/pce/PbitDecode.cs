// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : PbitDecode.cs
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

using System.Collections.Generic;
using System.IO;
using NUnit.Framework;

namespace Aaru.Tests.Images.pce;

/// <summary>Decoding the PCE emulator's older bitstream images of HxC's reference disks</summary>
[TestFixture]
public class PbitDecode : BitstreamDecodeTest
{
    /// <inheritdoc />
    public override string DataFolder => Path.Combine(Consts.TestFilesRoot, "Media image formats", "pce", "pbit");

    /// <inheritdoc />
    public override string ReferenceFolder => Path.Combine(Consts.TestFilesRoot, "Media image formats", "pce", "raw");

    /// <inheritdoc />
    public override IEnumerable<string> Images() => Find("*.pbit.lz");
}