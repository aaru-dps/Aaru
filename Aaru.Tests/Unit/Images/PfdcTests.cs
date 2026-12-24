// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : PfdcTests.cs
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
using System.Linq;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;
using Aaru.Filters;
using Aaru.Images;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Images;

/// <summary>Writing and reading the PCE emulator's older sector images, in all their versions</summary>
[TestFixture]
[Category("Unit")]
public class PfdcTests
{
    [SetUp]
    public void SetUp() => _directory = Directory.CreateTempSubdirectory("aaru-pfdc-").FullName;

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, true);

    string _directory;

    PFDC Open(byte[] file)
    {
        string path = Path.Combine(_directory, "handmade.pfdc");
        File.WriteAllBytes(path, file);

        return Open(path);
    }

    static PFDC Open(string path)
    {
        ZZZNoFilter filter = new();
        filter.Open(path).Should().Be(ErrorNumber.NoError);

        PFDC image = new();
        image.Identify(filter).Should().BeTrue();
        image.Open(filter).Should().Be(ErrorNumber.NoError);

        return image;
    }

    static byte[] Header(uint second, uint third) =>
    [
        (byte)'P', (byte)'F', (byte)'D', (byte)'C', .. PriTests.BigEndian(second, third, 16)
    ];

    /// <summary>Version 2's CRC: generator 0x04C11DB7, most significant bit first, not negated</summary>
    static uint Crc(uint crc, IEnumerable<byte> data)
    {
        foreach(byte b in data)
        {
            crc ^= (uint)b << 24;

            for(int i = 0; i < 8; i++) crc = (crc & 0x80000000) != 0 ? crc << 1 ^ 0x04C11DB7 : crc << 1;
        }

        return crc;
    }

    /// <summary>A version 2 chunk: 16-bit ID and size, data and CRC</summary>
    static byte[] Chunk2(ushort id, byte[] data)
    {
        byte[] chunk = new byte[8 + data.Length];
        BinaryPrimitives.WriteUInt16BigEndian(chunk,             id);
        BinaryPrimitives.WriteUInt16BigEndian(chunk.AsSpan(2), (ushort)data.Length);
        data.CopyTo(chunk, 4);
        BinaryPrimitives.WriteUInt32BigEndian(chunk.AsSpan(4 + data.Length), Crc(0, chunk.Take(4 + data.Length)));

        return chunk;
    }

    [Test]
    public void TracksRoundTrip()
    {
        string path  = Path.Combine(_directory, "test.pfdc");
        PFDC   image = new();

        image.Create(path, MediaType.Unknown, new Dictionary<string, string>(), 0, 0, 0, 512)
             .Should()
             .BeTrue(image.ErrorMessage);

        PsiTests.WriteDisk(image, false);

        image.SetImageInfo(new ImageInfo
              {
                  Comments = "Version 4"
              })
             .Should()
             .BeTrue();

        image.Close().Should().BeTrue(image.ErrorMessage);

        image = Open(path);
        image.Info.Version.Should().Be("4");
        image.Info.Comments.Should().Be("Version 4");
        PsiTests.CheckDisk(image, false, false);
    }

    [Test]
    public void ReadsVersion0()
    {
        byte[] sector1 = PsiTests.Data(256, 1);

        PFDC image = Open([
                              .. Header(0, 2),

                              // Cylinder 2, head 1, ID 2/1/1, MFM, 256 bytes at 250 kbit/s
                              2, 1, 2, 1, 1, 0x02, 1, 0, .. PriTests.BigEndian(250_000), .. sector1,

                              // ID 2/1/2, FM, deleted, 128 bytes of 0xE5
                              2, 1, 2, 1, 2, 0x91, 0, 128, .. PriTests.BigEndian(125_000), 0xE5
                          ]);

        image.Info.Version.Should().Be("0");
        image.GetFloppyTrackLayout(1, 2, 0, out _, out FloppySectorInfo[] sectors).Should().Be(ErrorNumber.NoError);
        sectors.Should().HaveCount(2);
        sectors[1].Encoding.Should().Be(FloppyEncoding.Fm);
        sectors[1].Flags.Should().HaveFlag(FloppySectorFlags.DeletedMark);
        image.ReadFloppySector(1, 2, 0, 0, out byte[] data, out _).Should().Be(ErrorNumber.NoError);
        data.Should().Equal(sector1);
        image.ReadFloppySector(1, 2, 0, 1, out data, out _).Should().Be(ErrorNumber.NoError);
        data.Should().HaveCount(128).And.AllBeEquivalentTo((byte)0xE5);
    }

    [Test]
    public void ReadsVersion1()
    {
        byte[] sector1 = PsiTests.Data(512, 2);

        PFDC image = Open([
                              .. Header(0x00010000, 3),

                              // Cylinder 0, head 0, ID 0/0/1, 512 bytes, MFM at 500 kbit/s, data CRC error
                              (byte)'S', 0, 0, 0, 0, 1, 2, 0, 2, 0x07, 0xA1, 0x20, .. PriTests.BigEndian(0x08),
                              .. sector1,

                              // Another reading of it, compressed
                              (byte)'S', 0, 0, 0, 0, 1, 2, 0, 2, 0x07, 0xA1, 0x20, .. PriTests.BigEndian(0x81),
                              0x00,

                              // ID 0/0/2
                              (byte)'S', 0, 0, 0, 0, 2, 2, 0, 2, 0x07, 0xA1, 0x20, .. PriTests.BigEndian(0x80), 0xAA
                          ]);

        image.Info.Version.Should().Be("1");
        image.GetFloppyTrackLayout(0, 0, 0, out FloppyTrackInfo track, out FloppySectorInfo[] sectors)
             .Should()
             .Be(ErrorNumber.NoError);

        track.Encoding.Should().Be(FloppyEncoding.Mfm);
        track.DataRateKbps.Should().Be(500);
        sectors.Select(static s => s.IdSector).Should().Equal(1, 1, 2);
        sectors[0].Status.Should().Be(SectorStatus.Errored);
        sectors[1].TwinIndex.Should().Be(1);
        image.ReadFloppySector(0, 0, 0, 0, out byte[] data, out _).Should().Be(ErrorNumber.NoError);
        data.Should().Equal(sector1);
        image.ReadFloppySector(0, 0, 0, 1, out data, out _).Should().Be(ErrorNumber.NoError);
        data.Should().AllBeEquivalentTo((byte)0);
    }

    [Test]
    public void ReadsVersion2()
    {
        byte[] sector1 = PsiTests.Data(128, 3);
        byte[] tags    = PsiTests.Data(12, 4);

        List<byte> file =
        [
            .. Header(0x00020000, 0), .. Chunk2(0x434D, "\nVersion 2\n"u8.ToArray()),

            // Cylinder 4, head 0, ID 4/0/1, 128 bytes, FM at 125 kbit/s
            .. Chunk2(0x5343, [0, 4, 0, 4, 0, 1, 0, 128, 0x01, 0x01, 0xE8, 0x48, .. sector1]),

            // ID 4/0/2, no data mark, with tags
            .. Chunk2(0x5343, [0x08, 4, 0, 4, 0, 2, 0, 128, 0x01, 0x01, 0xE8, 0x48, .. new byte[128]]),
            .. Chunk2(0x5447, tags), .. Chunk2(0x454E, [])
        ];

        file.AddRange(PriTests.BigEndian(Crc(0xFFFFFFFF, file)));

        PFDC image = Open(file.ToArray());
        image.Info.Version.Should().Be("2");
        image.Info.Comments.Should().Be("Version 2");
        image.GetFloppyTrackLayout(0, 4, 0, out FloppyTrackInfo track, out FloppySectorInfo[] sectors)
             .Should()
             .Be(ErrorNumber.NoError);

        track.Encoding.Should().Be(FloppyEncoding.Fm);
        track.DataRateKbps.Should().Be(125);
        sectors.Should().HaveCount(2);
        sectors[1].Flags.Should().HaveFlag(FloppySectorFlags.NoDataField);
        image.ReadFloppySector(0, 4, 0, 0, out byte[] data, out _).Should().Be(ErrorNumber.NoError);
        data.Should().Equal(sector1);
    }

    [Test]
    public void IdentifyIsStrict()
    {
        string      path = Path.Combine(_directory, "other.pfdc");
        ZZZNoFilter filter;

        // Version 4 with a wrong CRC in its header chunk
        byte[] chunk = PriTests.Chunk("PFDC", [0, 4, 0, 0]);
        chunk[^1] ^= 1;
        File.WriteAllBytes(path, [.. chunk, .. PriTests.Chunk("END ", [])]);
        filter = new ZZZNoFilter();
        filter.Open(path);
        new PFDC().Identify(filter).Should().BeFalse();

        // Version 1 whose sectors would start past the end of the file
        File.WriteAllBytes(path,
                           [(byte)'P', (byte)'F', (byte)'D', (byte)'C', .. PriTests.BigEndian(0x00010000, 1, 64)]);
        filter = new ZZZNoFilter();
        filter.Open(path);
        new PFDC().Identify(filter).Should().BeFalse();

        // A PSI file
        File.WriteAllBytes(path, [.. PriTests.Chunk("PSI ", [0, 0, 2, 0]), .. PriTests.Chunk("END ", [])]);
        filter = new ZZZNoFilter();
        filter.Open(path);
        new PFDC().Identify(filter).Should().BeFalse();
    }
}