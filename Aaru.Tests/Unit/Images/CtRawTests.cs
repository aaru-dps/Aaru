// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : CtRawTests.cs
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

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Hashing;
using System.Linq;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;
using Aaru.Filters;
using Aaru.Images;
using FluentAssertions;
using NUnit.Framework;
using static Aaru.Tests.Unit.Images.SpsFiles;

namespace Aaru.Tests.Unit.Images;

/// <summary>CT RAW: tracks packed here, unpacked and turned into flux by the reader</summary>
[TestFixture]
[Category("Unit")]
public class CtRawTests
{
    [SetUp]
    public void SetUp() => _directory = Directory.CreateTempSubdirectory("aaru-ctraw-").FullName;

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, true);

    string _directory;

    /// <summary>A compressed block: the PACK header with its CRCs, then the packed bytes</summary>
    static byte[] Pack(uint unpackedSize, uint unpackedCrc, byte[] packed)
    {
        byte[] header = Words(0, unpackedSize, unpackedCrc, (uint)packed.Length, Crc32.HashToUInt32(packed), 0);
        "PACK"u8.ToArray().CopyTo(header, 0);
        Words(Crc32.HashToUInt32(header)).CopyTo(header, 20);

        return Concat(header, packed);
    }

    /// <summary>
    ///     Packs a timing table whose entries all have one value: a literal for the last entry, then a short copy of
    ///     the entry after for the others. The packed bytes are read backwards.
    /// </summary>
    static byte[] PackDensity(int count, byte value)
    {
        List<byte> readingOrder = [0x00, value, (byte)((count - 2) << 2 | 1), 0x00];
        byte[]     packed       = readingOrder.AsEnumerable().Reverse().ToArray();

        return Pack((uint)count * 4, Crc32.HashToUInt32(Words(Enumerable.Repeat((uint)value, count).ToArray())),
                    packed);
    }

    /// <summary>
    ///     Packs two revolutions: the first as it is, the second as a copy of its first byte, a copy of its first two
    ///     bytes shifted right by 4 bits, and a literal byte
    /// </summary>
    static byte[] PackRevolutions(byte[] first, out byte[] second)
    {
        second = [first[0], (byte)((first[0] << 8 | first[1]) >> 4), 0x81];

        byte[] packed = Concat([2, 0, (byte)first.Length, 0, 3],
                               first,
                               [0x80, 0x01, 0x00, 0x00],
                               [0xC0, 0x01, 0x00, 0x00],
                               [0x00, 0x01, 0x81]);

        return Pack((uint)(first.Length + 3), Crc32.HashToUInt32(Concat(first, second)), packed);
    }

    static byte[] Track(uint cylinder, uint head, uint key, byte[] density, byte[] cells)
    {
        byte[] area = Concat(Words((uint)density.Length, (uint)cells.Length), density, cells);

        return Concat(Data(key, area), Chunk("TRCK", Words(0, cylinder, head, key)));
    }

    CTRaw Open(byte[] file)
    {
        string path = Path.Combine(_directory, "test.ctr");
        File.WriteAllBytes(path, file);

        ZZZNoFilter filter = new();
        filter.Open(path).Should().Be(ErrorNumber.NoError);

        CTRaw image = new();
        image.Identify(filter).Should().BeTrue();
        image.Open(filter).Should().Be(ErrorNumber.NoError);

        return image;
    }

    /// <summary>Intervals of Aaru's flux representation</summary>
    static List<uint> Intervals(byte[] flux)
    {
        List<uint> intervals = [];
        uint       sum       = 0;

        foreach(byte b in flux)
        {
            sum += b;

            if(b == 255) continue;

            intervals.Add(sum);
            sum = 0;
        }

        return intervals;
    }

    [Test]
    public void CellsBecomeFlux()
    {
        // 2 µs cells: 16 µs per 8 cells, 16 ticks of 125 ns per cell
        byte[] first = [0x88, 0x91, 0x22];
        byte[] file = Concat(Caps(),
                             Track(0, 0, 1, PackDensity(3, 16), PackRevolutions(first, out byte[] second)),
                             Track(1, 1, 2, PackDensity(3, 16), PackRevolutions(first, out _)));

        CTRaw image = Open(file);

        image.Info.Cylinders.Should().Be(2);
        image.Info.Heads.Should().Be(2);
        image.GetAllFluxCaptures(out List<FluxCapture> captures).Should().Be(ErrorNumber.NoError);
        captures.Should().HaveCount(2);
        captures[0].DataResolution.Should().Be(125_000);

        image.CapturesLength(0, 0, 0, out uint length).Should().Be(ErrorNumber.NoError);
        length.Should().Be(1);

        image.ReadFluxCapture(0, 0, 0, 0, out ulong indexResolution, out ulong dataResolution, out byte[] index,
                              out byte[] data)
             .Should()
             .Be(ErrorNumber.NoError);

        indexResolution.Should().Be(125_000);
        dataResolution.Should().Be(125_000);

        // An index at the start and after each revolution of 24 cells
        Intervals(index).Should().Equal(0u, 24 * 16, 24 * 16);

        // A transition at the end of every cell that is 1, both revolutions one after the other
        List<uint> expected = [];
        uint       cells    = 0;

        foreach(byte b in Concat(first, second))
        {
            for(int bit = 7; bit >= 0; bit--)
            {
                cells++;

                if((b >> bit & 1) == 0) continue;

                expected.Add(cells * 16);
                cells = 0;
            }
        }

        Intervals(data).Should().Equal(expected);
        second.Should().Equal(0x88, 0x89, 0x81);

        image.ReadFluxCapture(0, 1, 0, 0, out _, out _, out _, out _).Should().Be(ErrorNumber.OutOfRange);
        image.ReadFluxCapture(0, 0, 0, 1, out _, out _, out _, out _).Should().Be(ErrorNumber.OutOfRange);
    }

    [Test]
    public void TimingTableSetsTheCellWidth()
    {
        // The second byte's 8 cells took 20 µs: 20 ticks each
        List<byte> readingOrder = [0x20, 16, 20, 16];
        byte[] density = Pack(12, Crc32.HashToUInt32(Words(16, 20, 16)),
                              readingOrder.AsEnumerable().Reverse().ToArray());

        byte[] revolution = [0x01, 0x01, 0x01];
        byte[] cells = Pack(3, Crc32.HashToUInt32(revolution), Concat([1, 0, 3], revolution));

        CTRaw image = Open(Concat(Caps(), Track(0, 0, 1, density, cells)));

        image.ReadFluxDataCapture(0, 0, 0, 0, out byte[] data).Should().Be(ErrorNumber.NoError);
        Intervals(data).Should().Equal(8u * 16, 8u * 20, 8u * 16);
    }

    [Test]
    public void DamagedTrackIsNotRead()
    {
        byte[] track = Track(0, 0, 1, PackDensity(3, 16), PackRevolutions([0x88, 0x91, 0x22], out _));

        // A byte of the packed cells changed, the data area CRC made right again
        track[^40] ^= 0x10;
        byte[] area = track[28..^28];
        track = Concat(Data(1, area), Chunk("TRCK", Words(0, 0, 0, 1)));

        CTRaw image = Open(Concat(Caps(), track));

        image.ReadFluxDataCapture(0, 0, 0, 0, out _).Should().Be(ErrorNumber.InvalidArgument);
    }
}