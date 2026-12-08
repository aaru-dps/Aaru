// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : NetWareCompressionTests.cs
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

using System.Linq;
using Aaru.CommonTypes.Enums;
using Aaru.Filesystems;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Filesystems;

[TestFixture]
[Category("Unit")]
public class NetWareCompressionTests
{
    // A 32768 byte file filled with "CLAUNIA", as NetWare 5.1 compressed it
    static readonly byte[] _compressed =
    [
        0x01, 0x01, 0x00, 0x00, 0x00, 0x80, 0x00, 0x00, 0x3C, 0x00, 0x00, 0x00, 0x0B, 0x00, 0x00, 0x00, 0x01, 0x00,
        0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x4A, 0x81, 0x00, 0x00, 0x1C, 0x1A, 0xC4, 0xAA,
        0x4E, 0x32, 0x4D, 0xEA, 0x1F, 0x20, 0xD7, 0xD9, 0x6F, 0xFC, 0xFF, 0xE3, 0xFF, 0x1F, 0xFF, 0xFF, 0xD8, 0xFF,
        0x07, 0x00, 0x9D, 0x74, 0x0F, 0xAD
    ];

    [Test]
    public void ExpandsPattern()
    {
        ErrorNumber errno = NWFS386.Decompress(_compressed, out byte[] output);

        errno.Should().Be(ErrorNumber.NoError);
        output.Should().HaveCount(32768);
        output.Select((b, i) => b == "CLAUNIA"[i % 7]).Should().AllBeEquivalentTo(true);
    }

    [Test]
    public void RejectsTruncatedStream()
    {
        ErrorNumber errno = NWFS386.Decompress(_compressed[..40], out _);

        errno.Should().Be(ErrorNumber.InvalidArgument);
    }

    [Test]
    public void RejectsUnknownVersion()
    {
        byte[] compressed = (byte[])_compressed.Clone();
        compressed[1] = 2;

        ErrorNumber errno = NWFS386.Decompress(compressed, out _);

        errno.Should().Be(ErrorNumber.NotSupported);
    }
}