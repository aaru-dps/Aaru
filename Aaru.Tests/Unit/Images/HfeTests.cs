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

    HFE Create(out string path, string version = null)
    {
        path = Path.Combine(_directory, "test.hfe");
        var image = new HFE();

        Dictionary<string, string> options = version is null ? [] : new Dictionary<string, string>
        {
            ["version"] = version
        };

        image.Create(path, MediaType.Unknown, options, 0, 0, 0, 0)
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
        HFE image = Create(out _, "1");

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

    /// <summary>A track of FM cells: bytes of 0xFF data are all set cells, which version 3 must escape</summary>
    static byte[] FmCells(uint bitLength, int seed)
    {
        byte[] bits = Cells(bitLength, seed);

        for(int i = 100; i < 400; i++) bits[i] = 0xFF;

        return bits;
    }

    static (BitstreamInfo info, byte[] bits, uint[] index, byte[] weak, BitstreamCellRun[] runs) ReadBack(HFE image,
        uint head, ushort track)
    {
        image.ReadBitstream(head, track, 0, out BitstreamInfo info, out byte[] bits, out uint[] index)
             .Should()
             .Be(ErrorNumber.NoError);

        image.ReadBitstreamWeakMask(head, track, 0, out byte[] weak);
        image.ReadBitstreamCellTimes(head, track, 0, out BitstreamCellRun[] runs);

        return (info, bits, index, weak, runs);
    }

    /// <summary>
    ///     Version 3 keeps what version 1 cannot: weak cells, sector holes, cell times that change along a track and
    ///     tracks of another bit rate; cells that look like opcodes and lengths that are not whole bytes too. Left to
    ///     choose, the writer writes version 3 for them.
    /// </summary>
    [Test]
    public void Version3RoundTrips()
    {
        HFE image = Create(out string path);

        image.BitstreamCapabilities.Should()
             .HaveFlag(BitstreamImageCapabilities.CanStoreWeakMasks)
             .And.HaveFlag(BitstreamImageCapabilities.CanStoreCellTimes)
             .And.HaveFlag(BitstreamImageCapabilities.CanStoreSectorHoles);

        // Weak cells from 1001 to 1203 and from 5000 to 5007, not at byte boundaries
        byte[] weak = new byte[100_003 / 8 + 1];

        for(int c = 1001; c < 1204; c++) weak[c >> 3] |= (byte)(0x80 >> (c & 7));

        for(int c = 5000; c < 5008; c++) weak[c >> 3] |= (byte)(0x80 >> (c & 7));

        byte[] fm = FmCells(100_003, 1);

        image.WriteBitstream(Info(0, 0, 100_003, FloppyEncoding.Fm), fm, [0], weak, null, null, null)
             .Should()
             .Be(ErrorNumber.NoError, image.ErrorMessage);

        // Index not at the first cell, and the sector holes of a hard-sectored disk
        image.WriteBitstream(Info(1, 0, 100_000), Cells(100_000, 2), [40_000, 52_501, 65_000], null, null, null, null)
             .Should()
             .Be(ErrorNumber.NoError, image.ErrorMessage);

        // Cell time changing along the track, as zoned GCR
        BitstreamCellRun[] runs =
        [
            new() { FirstCell = 0, CellTime      = DD_CELL },
            new() { FirstCell = 30_001, CellTime = 1_750_000 },
            new() { FirstCell = 60_000, CellTime = 1_500_000 }
        ];

        image.WriteBitstream(Info(0, 1, 90_000), Cells(90_000, 3), [0], null, runs, null, null)
             .Should()
             .Be(ErrorNumber.NoError, image.ErrorMessage);

        // Another bit rate: a high density track
        image.WriteBitstream(Info(0, 2, 200_000, cellTime: DD_CELL / 2), Cells(200_000, 4), [0], null, null, null,
                             null)
             .Should()
             .Be(ErrorNumber.NoError, image.ErrorMessage);

        image.Close().Should().BeTrue(image.ErrorMessage);

        File.ReadAllBytes(path)[..8].Should().Equal("HXCHFEV3"u8.ToArray());

        HFE back = Open(path);
        back.Info.Version.Should().Be("3");

        (BitstreamInfo info, byte[] bits, uint[] index, byte[] readWeak, BitstreamCellRun[] readRuns) =
            ReadBack(back, 0, 0);

        info.BitLength.Should().Be(100_003);
        info.Encoding.Should().Be(FloppyEncoding.Fm);
        index.Should().Equal(0u);
        readWeak.Should().Equal(weak);
        readRuns.Should().BeNull();

        // Weak cells are no flux; the others as written
        for(int i = 0; i < bits.Length; i++) bits[i].Should().Be((byte)(fm[i] & ~weak[i]), $"byte {i}");

        // Stored from the first index: the holes are where they were from it
        (info, bits, index, _, _) = ReadBack(back, 1, 0);
        info.BitLength.Should().Be(100_000);
        index.Should().Equal(0u, 12_501u, 25_000u);
        bits.Should().Equal(Rotate(Cells(100_000, 2), 100_000, 40_000));

        (info, bits, _, _, readRuns) = ReadBack(back, 0, 1);
        bits.Should().Equal(Cells(90_000, 3));
        info.NominalCellTime.Should().Be(DD_CELL);
        readRuns.Select(static r => r.FirstCell).Should().Equal(0u, 30_001u, 60_000u);

        // In steps of 1/36 µs: 2 µs, 1.75 µs (63/36) and 1.5 µs are exact
        readRuns.Select(static r => r.CellTime).Should().Equal(DD_CELL, 1_750_000UL, 1_500_000UL);

        (info, bits, _, _, _) = ReadBack(back, 0, 2);
        info.NominalCellTime.Should().Be(DD_CELL / 2);
        bits.Should().Equal(Cells(200_000, 4));
    }

    static byte[] Rotate(byte[] bits, uint length, uint first)
    {
        byte[] rotated = new byte[(length + 7) / 8];

        for(uint i = 0; i < length; i++)
        {
            uint from = (first + i) % length;

            if((bits[from >> 3] & 0x80 >> (int)(from & 7)) != 0) rotated[i >> 3] |= (byte)(0x80 >> (int)(i & 7));
        }

        return rotated;
    }

    /// <summary>
    ///     Left to choose, tracks version 1 holds are written as version 1; versions 2 and 3 when asked for
    /// </summary>
    [TestCase(null, "HXCPICFE", 0, "1")]
    [TestCase("1", "HXCPICFE", 0, "1")]
    [TestCase("2", "HXCPICFE", 1, "2")]
    [TestCase("3", "HXCHFEV3", 0, "3")]
    public void VersionAskedForIsWritten(string version, string signature, byte revision, string read)
    {
        HFE image = Create(out string path, version);

        for(ushort t = 0; t < 3; t++)
        {
            for(uint h = 0; h < 2; h++)
            {
                image.WriteBitstream(Info(h, t, 100_000), Cells(100_000, t * 2 + (int)h), [0], null, null, null, null)
                     .Should()
                     .Be(ErrorNumber.NoError, image.ErrorMessage);
            }
        }

        image.Close().Should().BeTrue(image.ErrorMessage);

        byte[] file = File.ReadAllBytes(path);
        file[..8].Should().Equal(System.Text.Encoding.ASCII.GetBytes(signature));
        file[8].Should().Be(revision);

        HFE back = Open(path);
        back.Info.Version.Should().Be(read);

        for(ushort t = 0; t < 3; t++)
        {
            for(uint h = 0; h < 2; h++)
            {
                (BitstreamInfo info, byte[] bits, uint[] index, byte[] weak, _) = ReadBack(back, h, t);
                info.BitLength.Should().Be(100_000);
                bits.Should().Equal(Cells(100_000, t * 2 + (int)h));
                index.Should().Equal(0u);
                weak.Should().BeNull();
            }
        }
    }

    /// <summary>
    ///     An extra-density track does not fit any version: the track list counts both sides of a track in 16 bits in
    ///     all of them, as HxC's and FlashFloppy's readers take it
    /// </summary>
    [TestCase("1")]
    [TestCase("3")]
    [TestCase(null)]
    public void ExtraDensityTrackFitsNoVersion(string version)
    {
        HFE image = Create(out _, version);

        image.WriteBitstream(Info(0, 0, 400_000, cellTime: 500_000), Cells(400_000, 1), [0], null, null, null, null)
             .Should()
             .Be(ErrorNumber.NotSupported);
    }

    [Test]
    public void VersionOtherThan0To3IsRefused()
    {
        var image = new HFE();

        image.Create(Path.Combine(_directory, "bad.hfe"), MediaType.Unknown,
                     new Dictionary<string, string> { ["version"] = "4" }, 0, 0, 0, 0)
             .Should()
             .BeFalse();

        image.ErrorMessage.Should().NotBeNullOrEmpty();
    }

    /// <summary>
    ///     The bitstreams of a version 3 image, written again with their provenance and left to choose, give a
    ///     version 3 image
    /// </summary>
    [Test]
    public void ImportedVersion3StaysVersion3()
    {
        HFE image = Create(out string path, "3");
        image.WriteBitstream(Info(0, 0, 100_000), Cells(100_000, 1), [0], null, null, null, null)
             .Should()
             .Be(ErrorNumber.NoError);

        image.Close().Should().BeTrue();

        HFE source = Open(path);
        source.ReadBitstreamProvenance(0, 0, 0, out string provenance).Should().Be(ErrorNumber.NoError);
        provenance.Should().Contain("\"version\":3");

        string copy  = Path.Combine(_directory, "copy.hfe");
        HFE    again = new();
        again.Create(copy, MediaType.Unknown, [], 0, 0, 0, 0).Should().BeTrue();
        (BitstreamInfo info, byte[] bits, uint[] index, _, _) = ReadBack(source, 0, 0);
        again.WriteBitstream(info, bits, index, null, null, null, provenance).Should().Be(ErrorNumber.NoError);
        again.Close().Should().BeTrue();

        Open(copy).Info.Version.Should().Be("3");
    }
}