// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : PfiTests.cs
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
using Aaru.Flux;
using Aaru.Images;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Images;

/// <summary>Writing and reading the PCE emulator's flux images</summary>
[TestFixture]
[Category("Unit")]
public class PfiTests
{
    [SetUp]
    public void SetUp() => _directory = Directory.CreateTempSubdirectory("aaru-pfi-").FullName;

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, true);

    string _directory;

    /// <summary>Duration of a tick of KryoFlux's sample clock, as Aaru rounds it</summary>
    const ulong KRYOFLUX_RESOLUTION = 41619;

    /// <summary>Flux of every size the format encodes differently</summary>
    static uint[] Flux(int seed)
    {
        Random     random = new(seed);
        List<uint> flux   = [1, 7, 8, 255, 256, 1023, 1024, 65535, 65536, 0xFFFFFF, 0x1000000, 0x2000000];

        for(int i = 0; i < 5000; i++) flux.Add((uint)random.Next(40, 400));

        return flux.ToArray();
    }

    Pfi Create(out string path)
    {
        path = Path.Combine(_directory, "test.pfi");
        Pfi image = new();

        image.Create(path, MediaType.Unknown, new Dictionary<string, string>(), 0, 0, 0, 0)
             .Should()
             .BeTrue(image.ErrorMessage);

        return image;
    }

    static Pfi Open(string path)
    {
        ZZZNoFilter filter = new();
        filter.Open(path).Should().Be(ErrorNumber.NoError);

        Pfi image = new();
        image.Identify(filter).Should().BeTrue();
        image.Open(filter).Should().Be(ErrorNumber.NoError);

        return image;
    }

    /// <summary>A chunk as the format stores it, with its CRC-32C</summary>
    static byte[] Chunk(string id, byte[] data)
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

    static byte[] BigEndian(params uint[] values)
    {
        byte[] bytes = new byte[values.Length * 4];

        for(int i = 0; i < values.Length; i++) BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(i * 4), values[i]);

        return bytes;
    }

    [Test]
    public void CapturesRoundTrip()
    {
        Pfi image = Create(out string path);

        for(ushort t = 0; t < 3; t++)
        {
            for(uint h = 0; h < 2; h++)
            {
                image.WriteFluxCapture(KRYOFLUX_RESOLUTION, KRYOFLUX_RESOLUTION,
                                       FluxCodec.Encode([1000u + t, 4_800_000, 4_800_001]),
                                       FluxCodec.Encode(Flux(t * 2 + (int)h)), h, t, 0, 0)
                     .Should()
                     .Be(ErrorNumber.NoError, image.ErrorMessage);
            }
        }

        image.SetImageInfo(new ImageInfo
              {
                  Comments = "A comment\nin two lines"
              })
             .Should()
             .BeTrue();

        image.Close().Should().BeTrue(image.ErrorMessage);

        // KryoFlux's clock, as PCE writes it
        byte[] file = File.ReadAllBytes(path);
        BinaryPrimitives.ReadUInt32BigEndian(file.AsSpan(file.AsSpan().IndexOf("TRAK"u8) + 16)).Should().Be(24027428);

        image = Open(path);
        image.Info.Comments.Should().Be("A comment\nin two lines");
        image.Info.Cylinders.Should().Be(3);
        image.Info.Heads.Should().Be(2);
        image.GetAllFluxCaptures(out List<FluxCapture> captures).Should().Be(ErrorNumber.NoError);
        captures.Should().HaveCount(6);

        for(ushort t = 0; t < 3; t++)
        {
            for(uint h = 0; h < 2; h++)
            {
                image.ReadFluxCapture(h, t, 0, 0, out ulong indexResolution, out ulong dataResolution,
                                      out byte[] index, out byte[] data)
                     .Should()
                     .Be(ErrorNumber.NoError);

                indexResolution.Should().Be(KRYOFLUX_RESOLUTION);
                dataResolution.Should().Be(KRYOFLUX_RESOLUTION);
                FluxCodec.Decode(data).Should().Equal(Flux(t * 2 + (int)h));
                FluxCodec.Decode(index).Should().Equal(1000u + t, 4_800_000, 4_800_001);
            }
        }

        image.CapturesLength(0, 0, 0, out uint length).Should().Be(ErrorNumber.NoError);
        length.Should().Be(1);
        image.ReadFluxCapture(0, 3, 0, 0, out _, out _, out _, out _).Should().Be(ErrorNumber.OutOfRange);
    }

    [Test]
    public void IndexAtAnotherResolutionIsTakenToTheData()
    {
        Pfi image = Create(out string path);

        // Index ticks of 1 µs, flux ticks of 25 ns (SuperCard Pro's 40 MHz)
        image.WriteFluxCapture(1_000_000, 25_000, FluxCodec.Encode([200_000u, 200_000]),
                               FluxCodec.Encode([80u, 120, 160]), 0, 0, 0, 0)
             .Should()
             .Be(ErrorNumber.NoError, image.ErrorMessage);

        image.Close().Should().BeTrue(image.ErrorMessage);

        image = Open(path);
        image.ReadFluxCapture(0, 0, 0, 0, out ulong indexResolution, out ulong dataResolution, out byte[] index,
                              out byte[] data)
             .Should()
             .Be(ErrorNumber.NoError);

        indexResolution.Should().Be(25_000);
        dataResolution.Should().Be(25_000);
        FluxCodec.Decode(index).Should().Equal(8_000_000u, 8_000_000);
        FluxCodec.Decode(data).Should().Equal(80u, 120, 160);
    }

    [Test]
    public void OneCapturePerTrack()
    {
        Pfi image = Create(out _);

        image.WriteFluxCapture(25_000, 25_000, [], FluxCodec.Encode([80u]), 0, 0, 0, 0)
             .Should()
             .Be(ErrorNumber.NoError);

        image.WriteFluxCapture(25_000, 25_000, [], FluxCodec.Encode([80u]), 0, 0, 0, 1)
             .Should()
             .Be(ErrorNumber.NotSupported);

        image.WriteFluxCapture(25_000, 25_000, [], FluxCodec.Encode([80u]), 0, 0, 2, 0)
             .Should()
             .Be(ErrorNumber.NotSupported);

        image.Close().Should().BeTrue(image.ErrorMessage);
    }

    [Test]
    public void ReadsEveryFluxEncoding()
    {
        // 0x00 xx and 0x04-0x07 xx are one byte after a prefix; 0x01-0x03 take two to four bytes
        byte[] flux = [0x00, 0x05, 0x04, 0x03, 0x07, 0xFF, 0x08, 0xFF, 0x01, 0x12, 0x34, 0x02, 0x12, 0x34, 0x56,
                       0x03, 0x12, 0x34, 0x56, 0x78];

        string path = Path.Combine(_directory, "handmade.pfi");

        File.WriteAllBytes(path,
                           [
                               .. Chunk("PFI ", BigEndian(0)), .. Chunk("TRAK", BigEndian(5, 1, 1_000_000)),
                               .. Chunk("INDX", BigEndian(10, 210)), .. Chunk("DATA", flux),
                               .. Chunk("END ", [])
                           ]);

        Pfi image = Open(path);

        image.ReadFluxCapture(1, 5, 0, 0, out _, out ulong resolution, out byte[] index, out byte[] data)
             .Should()
             .Be(ErrorNumber.NoError);

        resolution.Should().Be(1_000_000);
        FluxCodec.Decode(index).Should().Equal(10u, 200);
        FluxCodec.Decode(data).Should().Equal(5u, 3, 0x3FF, 8, 255, 0x1234, 0x123456, 0x12345678);
    }

    [Test]
    public void IdentifyIsStrict()
    {
        string path = Path.Combine(_directory, "other.pfi");
        ZZZNoFilter filter;

        // A PRI header
        File.WriteAllBytes(path, [.. Chunk("PRI ", BigEndian(0)), .. Chunk("END ", [])]);
        filter = new ZZZNoFilter();
        filter.Open(path);
        new Pfi().Identify(filter).Should().BeFalse();

        // A PFI header with a wrong CRC
        byte[] header = Chunk("PFI ", BigEndian(0));
        header[^1] ^= 1;
        File.WriteAllBytes(path, [.. header, .. Chunk("END ", [])]);
        filter = new ZZZNoFilter();
        filter.Open(path);
        new Pfi().Identify(filter).Should().BeFalse();

        // An unknown version
        File.WriteAllBytes(path, [.. Chunk("PFI ", BigEndian(1)), .. Chunk("END ", [])]);
        filter = new ZZZNoFilter();
        filter.Open(path);
        new Pfi().Identify(filter).Should().BeFalse();
    }
}