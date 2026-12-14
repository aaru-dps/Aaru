// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : WozTests.cs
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
using System.Linq;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;
using Aaru.Filters;
using Aaru.Flux;
using Aaru.Images;
using FluentAssertions;
using NUnit.Framework;
using Language = Aaru.CommonTypes.AaruMetadata.Language;
using Metadata = Aaru.CommonTypes.AaruMetadata.Metadata;

namespace Aaru.Tests.Unit.Images;

/// <summary>WOZ: bitstreams and flux tracks written and read back, quarter tracks, and what it cannot store</summary>
[TestFixture]
[Category("Unit")]
public class WozTests
{
    /// <summary>4 µs cells of 5.25" disks</summary>
    const ulong CELL_525 = 4_000_000;
    /// <summary>2 µs cells of 3.5" disks</summary>
    const ulong CELL_35 = 2_000_000;

    string _directory;

    [SetUp]
    public void SetUp()
    {
        _directory = Directory.CreateTempSubdirectory("aaru-woz-").FullName;
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_directory, true);
    }

    static BitstreamInfo Info(uint head, ushort track, byte subTrack, uint bitLength,
                              FloppyEncoding encoding = FloppyEncoding.AppleGcr62, ulong cellTime = CELL_525)
    {
        return new BitstreamInfo
        {
            Head            = head,
            Track           = track,
            SubTrack        = subTrack,
            Construction    = BitstreamConstruction.SingleRevolution,
            Encoding        = encoding,
            BitLength       = bitLength,
            NominalCellTime = cellTime
        };
    }

    static byte[] Cells(uint bitLength, int seed)
    {
        byte[] bits = new byte[(bitLength + 7) / 8];
        new Random(seed).NextBytes(bits);

        if(bitLength % 8 != 0) bits[^1] &= (byte)(0xFF << (int)(8 - bitLength % 8));

        return bits;
    }

    Woz Create(MediaType mediaType, out string path)
    {
        path = Path.Combine(_directory, "test.woz");
        Woz image = new();

        image.Create(path, mediaType, new Dictionary<string, string>(), 0, 0, 0, 0)
             .Should()
             .BeTrue(image.ErrorMessage);

        return image;
    }

    static Woz Open(string path)
    {
        ZZZNoFilter filter = new();
        filter.Open(path).Should().Be(ErrorNumber.NoError);

        Woz image = new();
        image.Identify(filter).Should().BeTrue();
        image.Open(filter).Should().Be(ErrorNumber.NoError);

        return image;
    }

    [Test]
    public void FiveInchDiskRoundTrips()
    {
        Woz image = Create(MediaType.Apple33SS, out string path);

        for(ushort t = 0; t < 35; t++)
        {
            image.WriteBitstream(Info(0, t, 0, 51_200u + t), Cells(51_200u + t, t), [0], null, null, null, null)
                 .Should()
                 .Be(ErrorNumber.NoError, image.ErrorMessage);
        }

        image.Close().Should().BeTrue(image.ErrorMessage);

        image = Open(path);
        image.VerifyMediaImage().Should().BeTrue();
        image.Info.Version.Should().Be("2.0");
        image.Info.Cylinders.Should().Be(35);
        image.Info.Heads.Should().Be(1);
        image.GetAllBitstreams(out List<BitstreamInfo> list).Should().Be(ErrorNumber.NoError);
        list.Should().HaveCount(35);

        for(ushort t = 0; t < 35; t++)
        {
            image.ReadBitstream(0, t, 0, out BitstreamInfo info, out byte[] bits, out uint[] index)
                 .Should()
                 .Be(ErrorNumber.NoError);

            info.BitLength.Should().Be(51_200u + t);
            info.NominalCellTime.Should().Be(CELL_525);
            info.Construction.Should().Be(BitstreamConstruction.Imported);
            bits.Should().Equal(Cells(51_200u + t, t));
            index.Should().Equal(0u);
        }

        // A whole track is read from the quarter tracks beside it, not from the half track between two
        image.ReadBitstream(0, 1, 1, out BitstreamInfo quarter, out byte[] quarterBits, out _)
             .Should()
             .Be(ErrorNumber.NoError);

        quarter.SubTrack.Should().Be(1);
        quarterBits.Should().Equal(Cells(51_201, 1));
        image.ReadBitstream(0, 0, 3, out _, out byte[] before, out _).Should().Be(ErrorNumber.NoError);
        before.Should().Equal(Cells(51_201, 1));
        image.ReadBitstream(0, 1, 2, out _, out _, out _).Should().Be(ErrorNumber.SectorNotFound);
    }

    [Test]
    public void HalfTracksKeepTheirPlace()
    {
        Woz image = Create(MediaType.Apple33SS, out string path);

        image.WriteBitstream(Info(0, 0, 0, 50_000), Cells(50_000, 1), null, null, null, null, null)
             .Should()
             .Be(ErrorNumber.NoError, image.ErrorMessage);

        image.WriteBitstream(Info(0, 0, 2, 50_000), Cells(50_000, 2), null, null, null, null, null)
             .Should()
             .Be(ErrorNumber.NoError, image.ErrorMessage);

        image.WriteBitstream(Info(0, 1, 0, 50_000), Cells(50_000, 3), null, null, null, null, null)
             .Should()
             .Be(ErrorNumber.NoError, image.ErrorMessage);

        image.Close().Should().BeTrue(image.ErrorMessage);

        image = Open(path);
        image.GetAllBitstreams(out List<BitstreamInfo> list).Should().Be(ErrorNumber.NoError);
        list.Select(static b => (b.Track, b.SubTrack)).Should().Equal((0, 0), (0, 2), (1, 0));

        image.ReadBitstream(0, 0, 2, out _, out byte[] half, out uint[] index).Should().Be(ErrorNumber.NoError);
        half.Should().Equal(Cells(50_000, 2));

        // Written without an index, read without one
        index.Should().BeEmpty();

        // Quarter tracks between a track and a half track belong to neither
        image.ReadBitstream(0, 0, 1, out _, out _, out _).Should().Be(ErrorNumber.SectorNotFound);
        image.ReadBitstream(0, 0, 3, out _, out _, out _).Should().Be(ErrorNumber.SectorNotFound);
        image.ReadBitstream(0, 1, 1, out _, out byte[] after, out _).Should().Be(ErrorNumber.NoError);
        after.Should().Equal(Cells(50_000, 3));
    }

    [Test]
    public void ImagesWrittenBackKeepTheirTrackMap()
    {
        Woz image = Create(MediaType.Apple33SS, out string path);

        for(ushort t = 0; t < 3; t++)
        {
            image.WriteBitstream(Info(0, t, 0, 50_000), Cells(50_000, t), [0], null, null, null, null)
                 .Should()
                 .Be(ErrorNumber.NoError, image.ErrorMessage);
        }

        image.Close().Should().BeTrue(image.ErrorMessage);

        // The map is the second chunk, after the header and INFO
        byte[] first = File.ReadAllBytes(path);
        image = Open(path);

        string copy   = Path.Combine(_directory, "copy.woz");
        Woz    output = new();
        output.Create(copy, image.Info.MediaType, new Dictionary<string, string>(), 0, 0, 0, 0).Should().BeTrue();
        image.GetAllBitstreams(out List<BitstreamInfo> list).Should().Be(ErrorNumber.NoError);

        foreach(BitstreamInfo listed in list)
        {
            image.ReadBitstream(listed.Head, listed.Track, listed.SubTrack, out BitstreamInfo info, out byte[] bits,
                                out uint[] index)
                 .Should()
                 .Be(ErrorNumber.NoError);

            image.ReadBitstreamProvenance(listed.Head, listed.Track, listed.SubTrack, out string provenance)
                 .Should()
                 .Be(ErrorNumber.NoError);

            output.WriteBitstream(info, bits, index, null, null, null, provenance)
                  .Should()
                  .Be(ErrorNumber.NoError, output.ErrorMessage);
        }

        output.Close().Should().BeTrue(output.ErrorMessage);

        File.ReadAllBytes(copy).AsSpan(80, 168).SequenceEqual(first.AsSpan(80, 168)).Should().BeTrue();
    }

    [Test]
    public void ThreeAndHalfInchDiskRoundTrips()
    {
        Woz image = Create(MediaType.AppleSonyDS, out string path);

        for(ushort t = 0; t < 80; t++)
        {
            for(uint h = 0; h < 2; h++)
            {
                uint length = 60_000u + (uint)(t / 16) * 1000;

                image.WriteBitstream(Info(h, t, 0, length, FloppyEncoding.SonyGcr, CELL_35),
                                     Cells(length, t * 2 + (int)h), [0], null, null, null, null)
                     .Should()
                     .Be(ErrorNumber.NoError, image.ErrorMessage);
            }
        }

        image.Close().Should().BeTrue(image.ErrorMessage);

        image = Open(path);
        image.Info.MediaType.Should().Be(MediaType.AppleSonyDS);
        image.Info.Heads.Should().Be(2);
        image.GetAllBitstreams(out List<BitstreamInfo> list).Should().Be(ErrorNumber.NoError);
        list.Should().HaveCount(160);
        list.Should().OnlyContain(static b => b.Encoding == FloppyEncoding.SonyGcr && b.NominalCellTime == CELL_35);

        image.ReadBitstream(1, 79, 0, out BitstreamInfo info, out byte[] bits, out _).Should().Be(ErrorNumber.NoError);
        info.BitLength.Should().Be(64_000);
        bits.Should().Equal(Cells(64_000, 159));
    }

    [Test]
    public void TracksAreStoredFromTheirIndex()
    {
        Woz image = Create(MediaType.Apple33SS, out string path);

        byte[] cells = Cells(51_200, 5);

        image.WriteBitstream(Info(0, 0, 0, 51_200), cells, [800], null, null, null, null)
             .Should()
             .Be(ErrorNumber.NoError, image.ErrorMessage);

        image.Close().Should().BeTrue(image.ErrorMessage);

        image = Open(path);
        image.ReadBitstream(0, 0, 0, out _, out byte[] bits, out uint[] index).Should().Be(ErrorNumber.NoError);
        index.Should().Equal(0u);

        // The 800th cell is now the first: 100 bytes in, on a byte boundary
        bits.Should().Equal(cells.Skip(100).Concat(cells.Take(100)));
    }

    [Test]
    public void WriteSplicesRoundTrip()
    {
        Woz image = Create(MediaType.Apple33SS, out string path);

        BitstreamInfo info = Info(0, 0, 0, 51_200);
        info.Flags       = BitstreamFlags.HasWriteSplice;
        info.WriteSplice = 1234;

        image.WriteBitstream(info, Cells(51_200, 9), [0], null, null, null, null)
             .Should()
             .Be(ErrorNumber.NoError, image.ErrorMessage);

        image.Close().Should().BeTrue(image.ErrorMessage);

        image = Open(path);
        image.ReadBitstream(0, 0, 0, out BitstreamInfo read, out _, out _).Should().Be(ErrorNumber.NoError);
        read.Flags.Should().HaveFlag(BitstreamFlags.HasWriteSplice);
        read.WriteSplice.Should().Be(1234);
    }

    [Test]
    public void FluxTracksRoundTrip()
    {
        Woz image = Create(MediaType.AppleSonyDS, out string path);

        image.WriteBitstream(Info(0, 0, 0, 60_000, FloppyEncoding.SonyGcr, CELL_35), Cells(60_000, 1), [0], null, null,
                             null, null)
             .Should()
             .Be(ErrorNumber.NoError, image.ErrorMessage);

        // 125 ns ticks, a revolution of transitions 16, 32 and 48 ticks apart, the last at the index
        List<uint> intervals = [];
        Random     random    = new(3);

        for(int i = 0; i < 20_000; i++) intervals.Add((uint)(16 * random.Next(1, 4)));

        intervals.Add(300);
        uint   total = (uint)intervals.Sum(static i => i);
        byte[] data  = FluxCodec.Encode(intervals);
        byte[] index = FluxCodec.Encode([0, total]);

        image.WriteFluxCapture(125_000, 125_000, index, data, 1, 0, 0, 0).Should().Be(ErrorNumber.NoError);
        image.WriteFluxCapture(125_000, 125_000, index, data, 1, 0, 0, 1).Should().Be(ErrorNumber.NotSupported);
        image.Close().Should().BeTrue(image.ErrorMessage);

        image = Open(path);
        image.Info.Version.Should().Be("2.1");
        image.GetAllFluxCaptures(out List<FluxCapture> captures).Should().Be(ErrorNumber.NoError);
        captures.Should().ContainSingle().Which.Head.Should().Be(1);
        image.GetAllBitstreams(out List<BitstreamInfo> list).Should().Be(ErrorNumber.NoError);
        list.Should().ContainSingle();

        image.ReadFluxCapture(1, 0, 0, 0, out ulong indexResolution, out ulong dataResolution, out byte[] readIndex,
                              out byte[] readData)
             .Should()
             .Be(ErrorNumber.NoError);

        indexResolution.Should().Be(125_000);
        dataResolution.Should().Be(125_000);
        readData.Should().Equal(data);
        FluxCodec.Decode(readIndex).Should().Equal(0u, total);
    }

    [Test]
    public void FluxIsResampledToItsTicks()
    {
        Woz image = Create(MediaType.Apple33SS, out string path);

        // 25 ns ticks: transitions every 4 µs, 160 ticks, and the index 10 ticks before the first
        List<uint> intervals = [];

        for(int i = 0; i < 100_000; i++) intervals.Add(160);

        byte[] data  = FluxCodec.Encode(intervals);
        byte[] index = FluxCodec.Encode([150, 50_000 * 160]);

        image.WriteFluxCapture(25_000, 25_000, index, data, 0, 0, 0, 0).Should().Be(ErrorNumber.NoError);
        image.Close().Should().BeTrue(image.ErrorMessage);

        image = Open(path);
        image.ReadFluxDataCapture(0, 0, 0, 0, out byte[] read).Should().Be(ErrorNumber.NoError);

        uint[] ticks = FluxCodec.Decode(read);
        ticks.Should().HaveCount(50_000);
        ticks.Should().OnlyContain(static t => t == 32);
    }

    [Test]
    public void WhatItCannotStoreIsRefused()
    {
        Woz image = Create(MediaType.Apple33SS, out _);

        image.WriteBitstream(Info(1, 0, 0, 51_200), Cells(51_200, 1), [0], null, null, null, null)
             .Should()
             .Be(ErrorNumber.NotSupported);

        image.WriteBitstream(Info(0, 40, 0, 51_200), Cells(51_200, 1), [0], null, null, null, null)
             .Should()
             .Be(ErrorNumber.NotSupported);

        image.WriteBitstream(Info(0, 0, 0, 51_200, FloppyEncoding.Mfm), Cells(51_200, 1), [0], null, null, null,
                             null)
             .Should()
             .Be(ErrorNumber.NotSupported);

        image.WriteBitstream(Info(0, 0, 0, 51_200), Cells(51_200, 1), [0, 3000], null, null, null, null)
             .Should()
             .Be(ErrorNumber.NotSupported);

        image.WriteBitstream(Info(0, 0, 0, 51_200), Cells(51_200, 1), [0], null, null, null, null)
             .Should()
             .Be(ErrorNumber.NoError);

        image.WriteBitstream(Info(0, 1, 0, 102_400, FloppyEncoding.AppleGcr62, CELL_35), Cells(102_400, 1), [0], null,
                             null, null, null)
             .Should()
             .Be(ErrorNumber.NotSupported);

        image.Close().Should().BeTrue(image.ErrorMessage);

        Woz threeInch = Create(MediaType.AppleSonySS, out _);

        threeInch.WriteBitstream(Info(0, 0, 1, 60_000, FloppyEncoding.SonyGcr, CELL_35), Cells(60_000, 1), [0], null,
                                 null, null, null)
                 .Should()
                 .Be(ErrorNumber.NotSupported);
    }

    [Test]
    public void MetadataRoundTrips()
    {
        Woz image = Create(MediaType.Apple33SS, out string path);

        image.WriteBitstream(Info(0, 0, 0, 51_200), Cells(51_200, 1), [0], null, null, null, null)
             .Should()
             .Be(ErrorNumber.NoError);

        image.SetImageInfo(new ImageInfo
              {
                  Comments = "Some notes",
                  Creator  = "Somebody"
              })
             .Should()
             .BeTrue();

        image.SetMetadata(new Metadata
              {
                  Name       = "A game",
                  Version    = "1.1",
                  Publishers = ["A publisher"],
                  Developers = ["One", "Two"],
                  Languages  = [Language.eng]
              })
             .Should()
             .BeTrue();

        image.Close().Should().BeTrue(image.ErrorMessage);

        image = Open(path);
        image.Info.MediaTitle.Should().Be("A game");
        image.Info.Comments.Should().Be("Some notes");
        image.Info.Creator.Should().Be("Somebody");
        image.Info.Application.Should().Be("Aaru");
        image.AaruMetadata.Name.Should().Be("A game");
        image.AaruMetadata.Version.Should().Be("1.1");
        image.AaruMetadata.Publishers.Should().Equal("A publisher");
        image.AaruMetadata.Developers.Should().Equal("One", "Two");
        image.AaruMetadata.Languages.Should().Equal(Language.eng);
    }

    [Test]
    public void IdentifyIsStrictAndTheCrcIsChecked()
    {
        Woz image = Create(MediaType.Apple33SS, out string path);

        image.WriteBitstream(Info(0, 0, 0, 51_200), Cells(51_200, 1), [0], null, null, null, null)
             .Should()
             .Be(ErrorNumber.NoError);

        image.Close().Should().BeTrue(image.ErrorMessage);

        byte[] file = File.ReadAllBytes(path);

        // A bit changed in the track data
        file[2000] ^= 1;
        string damaged = Path.Combine(_directory, "damaged.woz");
        File.WriteAllBytes(damaged, file);
        Open(damaged).VerifyMediaImage().Should().BeFalse();

        // Line endings translated: not a WOZ any more
        file[6] = 0x0A;
        string translated = Path.Combine(_directory, "translated.woz");
        File.WriteAllBytes(translated, file);

        ZZZNoFilter filter = new();
        filter.Open(translated).Should().Be(ErrorNumber.NoError);
        new Woz().Identify(filter).Should().BeFalse();

        filter = new ZZZNoFilter();
        filter.Open(path).Should().Be(ErrorNumber.NoError);
        new Moof().Identify(filter).Should().BeFalse();
    }
}