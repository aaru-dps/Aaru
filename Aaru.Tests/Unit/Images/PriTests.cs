// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : PriTests.cs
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
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;
using Aaru.Filters;
using Aaru.Images;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Images;

/// <summary>Writing and reading the PCE emulator's bitstream images</summary>
[TestFixture]
[Category("Unit")]
public class PriTests
{
    [SetUp]
    public void SetUp() => _directory = Directory.CreateTempSubdirectory("aaru-pri-").FullName;

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, true);

    string _directory;

    /// <summary>2 µs cells: MFM double density, 250 kbit/s</summary>
    const ulong DD_CELL = 2_000_000;

    internal static BitstreamInfo Info(uint head, ushort track, uint bitLength, ulong cellTime = DD_CELL) => new()
    {
        Head            = head,
        Track           = track,
        Construction    = BitstreamConstruction.SingleRevolution,
        Encoding        = FloppyEncoding.Mfm,
        BitLength       = bitLength,
        NominalCellTime = cellTime
    };

    internal static byte[] Cells(uint bitLength, int seed)
    {
        byte[] bits = new byte[(bitLength + 7) / 8];
        new Random(seed).NextBytes(bits);

        if(bitLength % 8 != 0) bits[^1] &= (byte)(0xFF << (int)(8 - bitLength % 8));

        return bits;
    }

    /// <summary>A chunk as the format stores it, with its CRC-32C</summary>
    internal static byte[] Chunk(string id, byte[] data)
    {
        byte[] chunk = new byte[12 + data.Length];
        System.Text.Encoding.ASCII.GetBytes(id).CopyTo(chunk, 0);
        BinaryPrimitives.WriteUInt32BigEndian(chunk.AsSpan(4), (uint)data.Length);
        data.CopyTo(chunk, 8);

        uint crc = 0;

        foreach(byte b in chunk.AsSpan(0, 8 + data.Length))
        {
            crc ^= (uint)b << 24;

            for(int i = 0; i < 8; i++) crc = (crc & 0x80000000) != 0 ? crc << 1 ^ 0x1EDC6F41 : crc << 1;
        }

        BinaryPrimitives.WriteUInt32BigEndian(chunk.AsSpan(8 + data.Length), crc);

        return chunk;
    }

    internal static byte[] BigEndian(params uint[] values)
    {
        byte[] bytes = new byte[values.Length * 4];

        for(int i = 0; i < values.Length; i++) BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(i * 4), values[i]);

        return bytes;
    }

    static bool Cell(byte[] bits, uint cell) => (bits[cell >> 3] & 0x80 >> (int)(cell & 7)) != 0;

    PRI Create(out string path)
    {
        path = Path.Combine(_directory, "test.pri");
        PRI image = new();

        image.Create(path, MediaType.Unknown, new Dictionary<string, string>(), 0, 0, 0, 0)
             .Should()
             .BeTrue(image.ErrorMessage);

        return image;
    }

    static PRI Open(string path)
    {
        ZZZNoFilter filter = new();
        filter.Open(path).Should().Be(ErrorNumber.NoError);

        PRI image = new();
        image.Identify(filter).Should().BeTrue();
        image.Open(filter).Should().Be(ErrorNumber.NoError);

        return image;
    }

    [Test]
    public void TracksRoundTrip()
    {
        PRI image = Create(out string path);

        for(ushort t = 0; t < 40; t++)
        {
            for(uint h = 0; h < 2; h++)
            {
                image.WriteBitstream(Info(h, t, 100_003), Cells(100_003, t * 2 + (int)h), [0], null, null, null,
                                     null)
                     .Should()
                     .Be(ErrorNumber.NoError, image.ErrorMessage);
            }
        }

        image.SetImageInfo(new ImageInfo
              {
                  Comments = "Made by a test"
              })
             .Should()
             .BeTrue();

        image.Close().Should().BeTrue(image.ErrorMessage);

        image = Open(path);
        image.Info.Comments.Should().Be("Made by a test");
        image.Info.Cylinders.Should().Be(40);
        image.Info.Heads.Should().Be(2);
        image.GetAllBitstreams(out List<BitstreamInfo> list).Should().Be(ErrorNumber.NoError);
        list.Should().HaveCount(80);

        for(ushort t = 0; t < 40; t++)
        {
            for(uint h = 0; h < 2; h++)
            {
                image.ReadBitstream(h, t, 0, out BitstreamInfo info, out byte[] bits, out uint[] index)
                     .Should()
                     .Be(ErrorNumber.NoError);

                bits.Should().Equal(Cells(100_003, t * 2 + (int)h));
                index.Should().Equal(0u);
                info.BitLength.Should().Be(100_003);
                info.NominalCellTime.Should().Be(DD_CELL);
                info.Construction.Should().Be(BitstreamConstruction.Imported);
            }
        }

        image.ReadBitstreamWeakMask(0, 0, 0, out _).Should().Be(ErrorNumber.NoData);
        image.ReadBitstreamCellTimes(0, 0, 0, out _).Should().Be(ErrorNumber.NoData);
        image.ReadBitstream(0, 40, 0, out _, out _, out _).Should().Be(ErrorNumber.SectorNotFound);
    }

    [Test]
    public void WeakMasksAndCellTimesRoundTrip()
    {
        PRI    image = Create(out string path);
        byte[] weak  = new byte[(50_000 + 7) / 8];

        // A run of weak cells across two groups of 32, and a lone one
        for(uint cell = 1000; cell < 1050; cell++) weak[cell >> 3] |= (byte)(0x80 >> (int)(cell & 7));

        weak[40_000 >> 3] |= 0x80;

        BitstreamCellRun[] runs =
        [
            new()
            {
                FirstCell = 0,
                CellTime  = DD_CELL
            },
            new()
            {
                FirstCell = 20_000,
                CellTime  = 2_100_000
            },
            new()
            {
                FirstCell = 30_000,
                CellTime  = DD_CELL
            }
        ];

        image.WriteBitstream(Info(0, 0, 50_000), Cells(50_000, 1), [0], weak, runs, null, null)
             .Should()
             .Be(ErrorNumber.NoError, image.ErrorMessage);

        image.Close().Should().BeTrue(image.ErrorMessage);

        image = Open(path);
        image.ReadBitstream(0, 0, 0, out BitstreamInfo info, out _, out _).Should().Be(ErrorNumber.NoError);
        info.Flags.Should().HaveFlag(BitstreamFlags.HasWeakMask);
        image.ReadBitstreamWeakMask(0, 0, 0, out byte[] mask).Should().Be(ErrorNumber.NoError);
        mask.Should().Equal(weak);
        image.ReadBitstreamCellTimes(0, 0, 0, out BitstreamCellRun[] read).Should().Be(ErrorNumber.NoError);
        read.Should().HaveCount(3);
        read[1].FirstCell.Should().Be(20_000);

        // 65536 / 2.1 of the track's rate, rounded, back to a cell time
        read[1].CellTime.Should().BeInRange(2_099_900, 2_100_100);
        read[2].CellTime.Should().Be(DD_CELL);
    }

    [Test]
    public void TrackIsRotatedToItsIndex()
    {
        PRI    image = Create(out string path);
        byte[] cells = Cells(10_000, 7);

        image.WriteBitstream(Info(0, 0, 10_000), cells, [1234], null, null, null, null)
             .Should()
             .Be(ErrorNumber.NoError, image.ErrorMessage);

        image.Close().Should().BeTrue(image.ErrorMessage);

        image = Open(path);
        image.ReadBitstream(0, 0, 0, out _, out byte[] bits, out uint[] index).Should().Be(ErrorNumber.NoError);
        index.Should().Equal(0u);

        for(uint i = 0; i < 10_000; i++) Cell(bits, i).Should().Be(Cell(cells, (i + 1234) % 10_000));
    }

    [Test]
    public void ReadsOlderWeakChunksAndClockChanges()
    {
        string path = Path.Combine(_directory, "handmade.pri");

        File.WriteAllBytes(path,
                           [
                               .. Chunk("PRI ", BigEndian(0)), .. Chunk("TEXT", "\nOld image\n"u8.ToArray()),
                               .. Chunk("TRAK", BigEndian(2, 1, 64, 250_000)), .. Chunk("DATA", [0xFF, 0x00]),
                               .. Chunk("FUZZ", BigEndian(8, 0xC0000000)),
                               .. Chunk("BCLK", BigEndian(16, 32768, 48, 0)), .. Chunk("XTRA", [1, 2, 3]),
                               .. Chunk("END ", [])
                           ]);

        PRI image = Open(path);
        image.Info.Comments.Should().Be("Old image");
        image.ReadBitstream(1, 2, 0, out BitstreamInfo info, out byte[] bits, out _).Should().Be(ErrorNumber.NoError);

        // The data chunk is shorter than the track: the rest is no flux
        info.BitLength.Should().Be(64);
        info.NominalCellTime.Should().Be(4_000_000);
        bits.Should().Equal(0xFF, 0, 0, 0, 0, 0, 0, 0);

        image.ReadBitstreamWeakMask(1, 2, 0, out byte[] mask).Should().Be(ErrorNumber.NoError);
        mask.Should().Equal(0, 0xC0, 0, 0, 0, 0, 0, 0);

        // Half the rate is twice the cell time, and 0 is the track's again
        image.ReadBitstreamCellTimes(1, 2, 0, out BitstreamCellRun[] runs).Should().Be(ErrorNumber.NoError);
        runs.Should().HaveCount(3);
        runs[0].Should().Be(new BitstreamCellRun { FirstCell = 0,  CellTime = 4_000_000 });
        runs[1].Should().Be(new BitstreamCellRun { FirstCell = 16, CellTime = 8_000_000 });
        runs[2].Should().Be(new BitstreamCellRun { FirstCell = 48, CellTime = 4_000_000 });
    }

    [Test]
    public void IdentifyIsStrict()
    {
        string path = Path.Combine(_directory, "other.pri");

        File.WriteAllBytes(path, [.. Chunk("PBIT", new byte[8]), .. Chunk("END ", [])]);
        ZZZNoFilter filter = new();
        filter.Open(path);
        new PRI().Identify(filter).Should().BeFalse();

        File.WriteAllBytes(path, [.. Chunk("PRI ", BigEndian(0x00010000)), .. Chunk("END ", [])]);
        filter = new ZZZNoFilter();
        filter.Open(path);
        new PRI().Identify(filter).Should().BeFalse();
    }
}