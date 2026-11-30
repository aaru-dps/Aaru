// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : OffsetStreamTests.cs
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

using System.IO;
using System.IO.Compression;
using System.Linq;
using Aaru.Helpers.IO;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Helpers;

[TestFixture]
[Category("Unit")]
public class OffsetStreamTests
{
    // 0x00..0xFF, the window [10, 19] holds bytes 10..19
    static readonly byte[] _data = Enumerable.Range(0, 256).Select(static i => (byte)i).ToArray();

    const int START = 10;
    const int END   = 19;

    static OffsetStream CreateWindow() => new(new MemoryStream(_data), START, END);

    [Test]
    public void LengthIncludesLastByte() => CreateWindow().Length.Should().Be(END - START + 1);

    [Test]
    public void ReadLargerThanWindowReturnsWholeWindow()
    {
        using OffsetStream stream = CreateWindow();
        var                buffer = new byte[100];

        int read = stream.Read(buffer, 0, buffer.Length);

        read.Should().Be(END - START + 1);
        buffer[..read].Should().Equal(_data[START..(END + 1)]);
    }

    [Test]
    public void ChunkedReadsCrossingEndReturnLastByte()
    {
        using OffsetStream stream = CreateWindow();
        var                output = new MemoryStream();
        var                buffer = new byte[3];
        int                read;

        while((read = stream.Read(buffer, 0, buffer.Length)) > 0) output.Write(buffer, 0, read);

        output.ToArray().Should().Equal(_data[START..(END + 1)]);
    }

    [Test]
    public void ReadAtEndReturnsZero()
    {
        using OffsetStream stream = CreateWindow();
        var                buffer = new byte[100];

        _ = stream.Read(buffer, 0, buffer.Length);

        stream.Read(buffer, 0, buffer.Length).Should().Be(0);
    }

    [Test]
    public void DeflateOverWindowDecompressesFully()
    {
        // "CLAUNIA" repeated to 1024 bytes, deflated by PKZIP 2.50. Its last byte is needed to finish the stream and
        // DeflateStream asks for more input than there is, so a window that drops it truncates the output.
        byte[] compressed =
        [
            0xED, 0xC5, 0x31, 0x0D, 0x00, 0x00, 0x0C, 0x02, 0x41, 0x6D, 0x84, 0xA9, 0x09, 0xE9, 0x56, 0xFD, 0x5A,
            0x2A, 0x84, 0x9F, 0xCE, 0xD1, 0xED, 0x08, 0x00, 0x0A, 0x79
        ];

        byte[] plain = Enumerable.Repeat("CLAUNIA"u8.ToArray(), 147).SelectMany(static b => b).Take(1024).ToArray();

        // Surround the compressed data with other bytes, like an archive does
        byte[] container = [0xAA, 0xBB, .. compressed, 0xCC, 0xDD];

        var window = new OffsetStream(new MemoryStream(container), 2, 2 + compressed.Length - 1);

        using var inflate = new DeflateStream(window, CompressionMode.Decompress);
        var       output  = new MemoryStream();
        inflate.CopyTo(output);

        output.ToArray().Should().Equal(plain);
    }
}