// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : SnappyTests.cs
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
using System.Text;
using Aaru.Compression;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Compression;

[TestFixture]
[Category("Unit")]
public class SnappyTests
{
    static byte[] Decode(byte[] source, int size)
    {
        byte[] destination = new byte[size];
        int    decoded     = Snappy.DecodeBuffer(source, destination);

        decoded.Should().Be(size);

        return destination;
    }

    [Test]
    public void Literal()
    {
        byte[] source = [0x0B, 0x28, .. "hello world"u8.ToArray()];

        Encoding.ASCII.GetString(Decode(source, 11)).Should().Be("hello world");
    }

    [Test]
    public void LongLiteral()
    {
        byte[] data   = Enumerable.Range(0, 100).Select(static i => (byte)i).ToArray();
        byte[] source = [0x64, 0xF0, 99, .. data];

        Decode(source, 100).Should().Equal(data);
    }

    [Test]
    public void OverlappingCopyOneByteOffset()
    {
        // "ab" followed by a copy of 10 bytes from 2 bytes back
        byte[] source = [0x0C, 0x04, (byte)'a', (byte)'b', 0x19, 0x02];

        Encoding.ASCII.GetString(Decode(source, 12)).Should().Be("abababababab");
    }

    [Test]
    public void CopyTwoByteOffset()
    {
        // "abcd" followed by a copy of 8 bytes from 4 bytes back
        byte[] source = [0x0C, 0x0C, (byte)'a', (byte)'b', (byte)'c', (byte)'d', 0x1E, 0x04, 0x00];

        Encoding.ASCII.GetString(Decode(source, 12)).Should().Be("abcdabcdabcd");
    }

    [Test]
    public void CopyFourByteOffset()
    {
        byte[] source = [0x08, 0x0C, (byte)'w', (byte)'x', (byte)'y', (byte)'z', 0x0F, 0x04, 0x00, 0x00, 0x00];

        Encoding.ASCII.GetString(Decode(source, 8)).Should().Be("wxyzwxyz");
    }

    [Test]
    public void UncompressedLength() => Snappy.GetUncompressedLength([0x80, 0x80, 0x02]).Should().Be(32768);

    [Test]
    public void OffsetBeyondOutputFails()
    {
        byte[] source = [0x0C, 0x04, (byte)'a', (byte)'b', 0x19, 0x03];

        Snappy.DecodeBuffer(source, new byte[12]).Should().Be(-1);
    }

    [Test]
    public void ShortOutputFails()
    {
        byte[] source = [0x0C, 0x28, .. "hello world"u8.ToArray()];

        Snappy.DecodeBuffer(source, new byte[12]).Should().Be(-1);
    }

    [Test]
    public void TruncatedLiteralFails()
    {
        byte[] source = [0x0B, 0x28, .. "hello"u8.ToArray()];

        Snappy.DecodeBuffer(source, new byte[11]).Should().Be(-1);
    }

    [Test]
    public void DestinationTooSmallFails() =>
        Snappy.DecodeBuffer([0x0B, 0x28, .. "hello world"u8.ToArray()], new byte[5]).Should().Be(-1);
}