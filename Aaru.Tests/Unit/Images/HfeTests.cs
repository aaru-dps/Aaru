// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : HfeTests.cs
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
using Aaru.Images;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Images;

/// <summary>HFE version 1: bitstreams written and read back, and the tracks it cannot store</summary>
[TestFixture]
[Category("Unit")]
public class HfeTests
{
    [SetUp]
    public void SetUp() => _directory = Directory.CreateTempSubdirectory("aaru-hfe-").FullName;

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, true);

    string _directory;

    /// <summary>2 µs cells: MFM double density, 250 kbit/s</summary>
    const ulong DD_CELL = 2_000_000;

    static BitstreamInfo Info(uint head, ushort track, uint bitLength, FloppyEncoding encoding = FloppyEncoding.Mfm,
                              ulong cellTime = DD_CELL) => new()
    {
        Head            = head,
        Track           = track,
        Construction    = BitstreamConstruction.SingleRevolution,
        Encoding        = encoding,
        BitLength       = bitLength,
        NominalCellTime = cellTime
    };

    static byte[] Cells(uint bitLength, int seed)
    {
        byte[] bits = new byte[(bitLength + 7) / 8];
        new Random(seed).NextBytes(bits);

        if(bitLength % 8 != 0) bits[^1] &= (byte)(0xFF << (int)(8 - bitLength % 8));

        return bits;
    }

    HFE Create(out string path)
    {
        path = Path.Combine(_directory, "test.hfe");
        var image = new HFE();
        image.Create(path, MediaType.Unknown, new Dictionary<string, string>(), 0, 0, 0, 0)
             .Should()
             .BeTrue(image.ErrorMessage);

        return image;
    }

    static HFE Open(string path)
    {
        var filter = new ZZZNoFilter();
        filter.Open(path).Should().Be(ErrorNumber.NoError);

        var image = new HFE();
        image.Identify(filter).Should().BeTrue();
        image.Open(filter).Should().Be(ErrorNumber.NoError);

        return image;
    }

    [Test]
    public void DoubleSidedDiskRoundTrips()
    {
        HFE image = Create(out string path);

        for(ushort t = 0; t < 80; t++)
            for(uint h = 0; h < 2; h++)
                image.WriteBitstream(Info(h, t, 100_000), Cells(100_000, t * 2 + (int)h), [0], null, null, null, null)
                     .Should()
                     .Be(ErrorNumber.NoError, image.ErrorMessage);

        image.Close().Should().BeTrue(image.ErrorMessage);

        image = Open(path);
        image.Info.Cylinders.Should().Be(80);
        image.Info.Heads.Should().Be(2);
        image.GetAllBitstreams(out List<BitstreamInfo> list).Should().Be(ErrorNumber.NoError);
        list.Should().HaveCount(160);

        for(ushort t = 0; t < 80; t++)
            for(uint h = 0; h < 2; h++)
            {
                image.ReadBitstream(h, t, 0, out BitstreamInfo info, out byte[] bits, out uint[] index)
                     .Should()
                     .Be(ErrorNumber.NoError);

                bits.Should().Equal(Cells(100_000, t * 2 + (int)h));
                index.Should().Equal(0u);
                info.BitLength.Should().Be(100_000);
                info.NominalCellTime.Should().Be(DD_CELL);
                info.Encoding.Should().Be(FloppyEncoding.Mfm);
                info.Construction.Should().Be(BitstreamConstruction.Imported);
            }

        image.ReadBitstreamWeakMask(0, 0, 0, out _).Should().Be(ErrorNumber.NoData);
        image.ReadBitstream(0, 80, 0, out _, out _, out _).Should().Be(ErrorNumber.SectorNotFound);
        image.ReadBitstreamProvenance(0, 0, 0, out string provenance).Should().Be(ErrorNumber.NoError);
        provenance.Should().Contain("\"format\":\"HFE\"").And.Contain("\"bitRate\":250");
    }

    /// <summary>A track whose index is not at its start is stored from the index, as HFE tracks are.</summary>
    [Test]
    public void TrackIsStoredFromTheIndex()
    {
        HFE    image = Create(out string path);
        byte[] bits  = Cells(50_000, 7);

        image.WriteBitstream(Info(0, 0, 50_000), bits, [12_345], null, null, null, null)
             .Should()
             .Be(ErrorNumber.NoError, image.ErrorMessage);

        image.Close().Should().BeTrue(image.ErrorMessage);

        Open(path).ReadBitstream(0, 0, 0, out _, out byte[] read, out _).Should().Be(ErrorNumber.NoError);

        for(int i = 0; i < 50_000; i++)
        {
            int source = (12_345 + i) % 50_000;
            ((read[i >> 3] >> (7 - (i & 7)) & 1) == (bits[source >> 3] >> (7 - (source & 7)) & 1))
               .Should()
               .BeTrue($"cell {i}");
        }
    }

    /// <summary>A single-sided disk with an FM track 0, as PC-98 and others have, keeps the encodings.</summary>
    [Test]
    public void SingleSidedDiskWithAnotherTrack0Encoding()
    {
        HFE image = Create(out string path);

        image.WriteBitstream(Info(0, 0, 50_003, FloppyEncoding.Fm), Cells(50_003, 1), [0], null, null, null, null)
             .Should()
             .Be(ErrorNumber.NoError, image.ErrorMessage);

        for(ushort t = 1; t < 40; t++)
            image.WriteBitstream(Info(0, t, 50_003), Cells(50_003, t + 1), [0], null, null, null, null)
                 .Should()
                 .Be(ErrorNumber.NoError, image.ErrorMessage);

        image.Close().Should().BeTrue(image.ErrorMessage);

        image = Open(path);
        image.Info.Heads.Should().Be(1);
        image.GetAllBitstreams(out List<BitstreamInfo> list).Should().Be(ErrorNumber.NoError);
        list.Should().HaveCount(40);
        list.Single(static b => b.Track == 0).Encoding.Should().Be(FloppyEncoding.Fm);
        list.Where(static b => b.Track != 0).Should().OnlyContain(static b => b.Encoding == FloppyEncoding.Mfm);

        // HFE stores whole bytes: the cells past the length are no flux
        image.ReadBitstream(0, 3, 0, out BitstreamInfo info, out byte[] bits, out _).Should().Be(ErrorNumber.NoError);
        info.BitLength.Should().Be(50_008);
        bits.Should().Equal(Cells(50_003, 4));
    }

    /// <summary>What HFE version 1 cannot store is refused, not written wrong.</summary>
    [Test]
    public void TracksHfeCannotStoreAreRefused()
    {
        HFE image = Create(out _);

        // Extra density: 200 ms at 1 Mbit/s is 400 000 cells, 50 000 bytes a side
        image.WriteBitstream(Info(0, 0, 400_000, cellTime: 500_000), Cells(400_000, 1), [0], null, null, null, null)
             .Should()
             .Be(ErrorNumber.NotSupported);

        image.ErrorMessage.Should().NotBeNullOrEmpty();

        image.WriteBitstream(Info(2, 0, 1000), Cells(1000, 1), [0], null, null, null, null)
             .Should()
             .Be(ErrorNumber.NotSupported, "HFE has heads 0 and 1 only");

        BitstreamInfo half = Info(0, 0, 1000);
        half.SubTrack = 1;
        image.WriteBitstream(half, Cells(1000, 1), [0], null, null, null, null)
             .Should()
             .Be(ErrorNumber.NotSupported, "HFE has whole tracks only");

        image.WriteBitstream(Info(0, 0, 1000), Cells(1000, 1), [0, 500], null, null, null, null)
             .Should()
             .Be(ErrorNumber.NotSupported, "HFE has no sector holes");

        image.WriteBitstream(Info(0, 0, 1000), Cells(1000, 1), [0], null, [new() { FirstCell = 0, CellTime = DD_CELL },
                                     new() { FirstCell = 500, CellTime = DD_CELL * 2 }], null, null)
             .Should()
             .Be(ErrorNumber.NotSupported, "HFE has one cell time per track");

        image.WriteBitstream(Info(0, 0, 1000, cellTime: 0), Cells(1000, 1), [0], null, null, null, null)
             .Should()
             .Be(ErrorNumber.NotSupported, "HFE needs the bit rate");

        image.WriteBitstream(Info(0, 0, 1000), Cells(1000, 1), [0], null, null, null, null)
             .Should()
             .Be(ErrorNumber.NoError, image.ErrorMessage);

        image.WriteBitstream(Info(0, 1, 1000, cellTime: DD_CELL / 2), Cells(1000, 2), [0], null, null, null, null)
             .Should()
             .Be(ErrorNumber.NotSupported, "HFE has one bit rate for the whole disk");
    }

    /// <summary>
    ///     Writing an HFE image from the bitstreams of another, with their provenance, gives back that image byte for
    ///     byte: its header, its track list and its padding, here a fixed byte and a first track past the list.
    /// </summary>
    [Test]
    public void RewritingFromProvenanceIsByteIdentical()
    {
        HFE image = Create(out string path);

        for(ushort t = 0; t < 3; t++)
            image.WriteBitstream(Info(0, t, 100_000 - (uint)t * 8), Cells(100_000 - (uint)t * 8, t), [0], null, null, null,
                                 null)
                 .Should()
                 .Be(ErrorNumber.NoError, image.ErrorMessage);

        image.Close().Should().BeTrue(image.ErrorMessage);

        // Another writer's choices: rpm 0, Shugart interface, double step, padding 0x11, first track at block 4
        byte[] file = File.ReadAllBytes(path);
        file[14] = 0;
        file[15] = 0;
        file[16] = 7;
        file[21] = 0;

        int    trackBlocks = (file.Length - 2 * 512) / 512;
        byte[] moved       = new byte[file.Length + 2 * 512];
        Array.Copy(file, moved, 1024);
        Array.Fill(moved, (byte)0xFF, 1024, 1024);
        Array.Copy(file, 1024, moved, 2048, trackBlocks * 512);

        for(int t = 0; t < 3; t++)
        {
            int offset = BitConverter.ToUInt16(moved, 512 + t * 4) + 2;
            BitConverter.GetBytes((ushort)offset).CopyTo(moved, 512 + t * 4);

            int side = BitConverter.ToUInt16(moved, 512 + t * 4 + 2) / 2;
            int last = offset * 512 + side / 256 * 512;

            // The disk is single-sided: the other side's half stays empty
            for(int p = side % 256; p < 256; p++) moved[last + p] = 0x11;
        }

        string original = Path.Combine(_directory, "original.hfe");
        File.WriteAllBytes(original, moved);

        HFE source = Open(original);
        source.GetAllBitstreams(out List<BitstreamInfo> list).Should().Be(ErrorNumber.NoError);

        string copyPath = Path.Combine(_directory, "copy.hfe");
        var    copy     = new HFE();
        copy.Create(copyPath, MediaType.Unknown, new Dictionary<string, string>(), 0, 0, 0, 0).Should().BeTrue();

        foreach(BitstreamInfo b in list)
        {
            source.ReadBitstream(b.Head, b.Track, 0, out BitstreamInfo info, out byte[] bits, out uint[] index)
                  .Should()
                  .Be(ErrorNumber.NoError);

            source.ReadBitstreamProvenance(b.Head, b.Track, 0, out string provenance).Should().Be(ErrorNumber.NoError);
            copy.WriteBitstream(info, bits, index, null, null, null, provenance).Should().Be(ErrorNumber.NoError);
        }

        copy.Close().Should().BeTrue(copy.ErrorMessage);

        File.ReadAllBytes(copyPath).Should().Equal(moved);
    }

    [Test]
    public void ImageWithoutTracksIsNotWritten()
    {
        HFE image = Create(out _);
        image.Close().Should().BeFalse();
        image.ErrorMessage.Should().NotBeNullOrEmpty();
    }
}