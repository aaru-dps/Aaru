// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : D86fTests.cs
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
using System.Text;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;
using Aaru.Filters;
using Aaru.Images;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Images;

/// <summary>
///     86Box floppy images: bitstreams written and read back, weak cells, cell times, 48 tpi disks, versions
/// </summary>
[TestFixture]
[Category("Unit")]
public class D86fTests
{
    [SetUp]
    public void SetUp() => _directory = Directory.CreateTempSubdirectory("aaru-86f-").FullName;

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

    D86F Create(out string path)
    {
        path = Path.Combine(_directory, "test.86f");
        D86F image = new();
        image.Create(path, MediaType.Unknown, new Dictionary<string, string>(), 0, 0, 0, 0)
             .Should()
             .BeTrue(image.ErrorMessage);

        return image;
    }

    static D86F Open(string path)
    {
        ZZZNoFilter filter = new();
        filter.Open(path).Should().Be(ErrorNumber.NoError);

        D86F image = new();
        image.Identify(filter).Should().BeTrue();
        image.Open(filter).Should().Be(ErrorNumber.NoError);

        return image;
    }

    /// <summary>Copies every bitstream of an image into a new one, as a conversion does</summary>
    string Copy(D86F source, string name)
    {
        string path  = Path.Combine(_directory, name);
        D86F   image = new();
        image.Create(path, MediaType.Unknown, new Dictionary<string, string>(), 0, 0, 0, 0).Should().BeTrue();

        source.GetAllBitstreams(out List<BitstreamInfo> list).Should().Be(ErrorNumber.NoError);

        foreach(BitstreamInfo listed in list)
        {
            source.ReadBitstream(listed.Head, listed.Track, 0, out BitstreamInfo info, out byte[] bits,
                                 out uint[] index);
            source.ReadBitstreamWeakMask(info.Head, info.Track, 0, out byte[] weak);
            source.ReadBitstreamCellTimes(info.Head, info.Track, 0, out BitstreamCellRun[] runs);
            source.ReadBitstreamProvenance(info.Head, info.Track, 0, out string provenance);

            image.WriteBitstream(info, bits, index, weak, runs, null, provenance)
                 .Should()
                 .Be(ErrorNumber.NoError, image.ErrorMessage);
        }

        image.Close().Should().BeTrue(image.ErrorMessage);

        return path;
    }

    /// <summary>
    ///     A file as 86Box writes it: header, track table and each track with its flags, cell count if the disk has
    ///     them, index and cells; null tracks are absent
    /// </summary>
    static byte[] Build(ushort                                                version, ushort diskFlags,
                        IReadOnlyList<(ushort flags, int? extra, byte[] cells)?> tracks)
    {
        int sides   = (diskFlags & 8) != 0 ? 2 : 1;
        int entries = 256 * sides;

        using MemoryStream file = new();
        file.Write("86BF"u8);
        file.Write(BitConverter.GetBytes(version));
        file.Write(BitConverter.GetBytes(diskFlags));

        byte[]     table = new byte[entries * 4];
        List<byte> data  = [];

        for(int t = 0; t < tracks.Count; t++)
        {
            if(tracks[t] is not { } track) continue;

            BitConverter.GetBytes((uint)(8 + table.Length + data.Count)).CopyTo(table, t * 4);
            data.AddRange(BitConverter.GetBytes(track.flags));

            if(track.extra is { } extra) data.AddRange(BitConverter.GetBytes(extra));

            data.AddRange(BitConverter.GetBytes(0u));
            data.AddRange(track.cells);
        }

        file.Write(table);
        file.Write(data.ToArray());

        return file.ToArray();
    }

    [Test]
    public void DoubleSidedDiskRoundTrips()
    {
        D86F image = Create(out string path);

        for(ushort t = 0; t < 80; t++)
            for(uint h = 0; h < 2; h++)
                image.WriteBitstream(Info(h, t, 100_003), Cells(100_003, t * 2 + (int)h), [t], null, null, null, null)
                     .Should()
                     .Be(ErrorNumber.NoError, image.ErrorMessage);

        image.Close().Should().BeTrue(image.ErrorMessage);

        // Version 2.12, two sides, each track with its whole cell count
        byte[] file = File.ReadAllBytes(path);
        Encoding.ASCII.GetString(file, 0, 4).Should().Be("86BF");
        BitConverter.ToUInt16(file, 4).Should().Be(0x020C);
        BitConverter.ToUInt16(file, 6).Should().Be(0x1088);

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

                bits.Should().Equal(Cells(100_003, t * 2 + (int)h));
                index.Should().Equal((uint)t);
                info.BitLength.Should().Be(100_003);
                info.NominalCellTime.Should().Be(DD_CELL);
                info.Encoding.Should().Be(FloppyEncoding.Mfm);
                info.Construction.Should().Be(BitstreamConstruction.Imported);
            }

        image.ReadBitstreamWeakMask(0, 0, 0, out _).Should().Be(ErrorNumber.NoData);
        image.ReadBitstreamCellTimes(0, 0, 0, out _).Should().Be(ErrorNumber.NoData);
        image.ReadBitstream(0, 80, 0, out _, out _, out _).Should().Be(ErrorNumber.SectorNotFound);
        image.ReadBitstreamProvenance(0, 0, 0, out string provenance).Should().Be(ErrorNumber.NoError);
        provenance.Should().Contain("\"format\":\"86F\"").And.Contain("\"version\":\"2.12\"");
    }

    /// <summary>Weak cells are kept in the surface cells, with the cells under them</summary>
    [Test]
    public void WeakCellsRoundTrip()
    {
        D86F   image = Create(out string path);
        byte[] weak  = new byte[(50_000 + 7) / 8];
        weak[100] = 0xFF;
        weak[200] = 0x0F;

        image.WriteBitstream(Info(0, 0, 50_000, FloppyEncoding.Fm, 4_000_000), Cells(50_000, 1), [0], weak, null, null,
                             null)
             .Should()
             .Be(ErrorNumber.NoError, image.ErrorMessage);

        image.Close().Should().BeTrue(image.ErrorMessage);

        (BitConverter.ToUInt16(File.ReadAllBytes(path), 6) & 1).Should().Be(1, "the disk has surface cells");

        image = Open(path);
        image.ReadBitstream(0, 0, 0, out BitstreamInfo info, out byte[] bits, out _).Should().Be(ErrorNumber.NoError);
        info.Encoding.Should().Be(FloppyEncoding.Fm);
        info.NominalCellTime.Should().Be(4_000_000);
        info.Flags.Should().HaveFlag(BitstreamFlags.HasWeakMask);
        bits.Should().Equal(Cells(50_000, 1));
        image.ReadBitstreamWeakMask(0, 0, 0, out byte[] mask).Should().Be(ErrorNumber.NoError);
        mask.Should().Equal(weak);
    }

    /// <summary>A track whose cell time changes is stored with a clock table at a variable bit rate</summary>
    [Test]
    public void CellTimesRoundTrip()
    {
        D86F image = Create(out string path);

        BitstreamCellRun[] runs =
        [
            new() { FirstCell = 0, CellTime      = DD_CELL },
            new() { FirstCell = 40_000, CellTime = 1_000_000 },
            new() { FirstCell = 60_000, CellTime = DD_CELL }
        ];

        image.WriteBitstream(Info(0, 0, 100_000), Cells(100_000, 3), [0], null, runs, null, null)
             .Should()
             .Be(ErrorNumber.NoError, image.ErrorMessage);

        image.Close().Should().BeTrue(image.ErrorMessage);

        image = Open(path);
        image.ReadBitstream(0, 0, 0, out BitstreamInfo info, out byte[] bits, out _).Should().Be(ErrorNumber.NoError);
        bits.Should().Equal(Cells(100_000, 3));
        info.NominalCellTime.Should().Be(DD_CELL);
        image.ReadBitstreamCellTimes(0, 0, 0, out BitstreamCellRun[] read).Should().Be(ErrorNumber.NoError);
        read.Should().Equal(runs);
    }

    /// <summary>A 40-track disk takes two tracks each of the 96 tpi drive 86Box emulates, read back as 40</summary>
    [Test]
    public void ThickTracksAreDoubled()
    {
        D86F image = Create(out string path);

        for(ushort t = 0; t < 40; t++)
            image.WriteBitstream(Info(0, t, 100_000, cellTime: 1_666_667), Cells(100_000, t), [0], null, null, null,
                                 null)
                 .Should()
                 .Be(ErrorNumber.NoError, image.ErrorMessage);

        image.Close().Should().BeTrue(image.ErrorMessage);

        byte[] file = File.ReadAllBytes(path);
        BitConverter.ToUInt32(file, 8 + 79 * 4).Should().NotBe(0, "track 39 is at tracks 78 and 79");
        BitConverter.ToUInt32(file, 8 + 80 * 4).Should().Be(0);

        // 300 kbit/s, MFM, at 360 rpm: 100,000 cells last 1/6 s
        BitConverter.ToUInt16(file, (int)BitConverter.ToUInt32(file, 8)).Should().Be(0x29);

        image = Open(path);
        image.Info.Cylinders.Should().Be(40);
        image.GetAllBitstreams(out List<BitstreamInfo> list).Should().Be(ErrorNumber.NoError);
        list.Should().HaveCount(40);
        image.ReadBitstream(0, 39, 0, out _, out byte[] bits, out _).Should().Be(ErrorNumber.NoError);
        bits.Should().Equal(Cells(100_000, 39));
        image.ReadBitstreamProvenance(0, 0, 0, out string provenance);
        provenance.Should().Contain("\"thick\":\"doubled\"");
    }

    /// <summary>
    ///     Version 2.11 images have no cell counts: a track is as long as its bit rate and rotation speed make it.
    ///     86Box wrote 48 tpi disks with the odd tracks empty. Written back, the image is the same byte for byte.
    /// </summary>
    [Test]
    public void Version211ImagesRoundTripByteForByte()
    {
        string path = Path.Combine(_directory, "v211.86f");

        // Hole DD: 12,500 words a track; 300 kbit/s at 360 rpm is 100,000 cells, 250 kbit/s at 300 rpm too
        List<(ushort flags, int? extra, byte[] cells)?> tracks = [];

        for(int t = 0; t < 80; t++)
        {
            byte[] cells = new byte[25_000];

            if(t % 2 == 0) Cells(100_000, t).CopyTo(cells, 0);

            tracks.Add(((ushort)(t % 2 == 0 ? 0x29 : 0x0A), null, cells));
        }

        File.WriteAllBytes(path, Build(0x020B, 0x0000, tracks));

        D86F image = Open(path);
        image.Info.Cylinders.Should().Be(40);
        image.Info.Version.Should().Be("2.11");
        image.ReadBitstream(0, 20, 0, out BitstreamInfo info, out byte[] bits, out _).Should().Be(ErrorNumber.NoError);
        info.BitLength.Should().Be(100_000);
        info.NominalCellTime.Should().Be(1_666_667);
        bits.Should().Equal(Cells(100_000, 40));

        File.ReadAllBytes(Copy(image, "copy.86f")).Should().Equal(File.ReadAllBytes(path));
    }

    /// <summary>Cell counts added to the nominal length, and little-endian words, as the disk's flags say</summary>
    [Test]
    public void ExtraCellsAndReversedBytes()
    {
        string path  = Path.Combine(_directory, "extra.86f");
        byte[] cells = Cells(100_016, 5);
        byte[] words = new byte[(12_500 + 1) * 2];
        cells.CopyTo(words, 0);

        for(int i = 0; i + 1 < words.Length; i += 2) (words[i], words[i + 1]) = (words[i + 1], words[i]);

        // Extra cells and reversed bytes: 250 kbit/s MFM, 100,000 cells and 16 more
        File.WriteAllBytes(path, Build(0x020C, 0x0880, [((ushort)0x0A, 16, words)]));

        D86F image = Open(path);
        image.ReadBitstream(0, 0, 0, out BitstreamInfo info, out byte[] bits, out _).Should().Be(ErrorNumber.NoError);
        info.BitLength.Should().Be(100_016);
        bits.Should().Equal(cells);

        File.ReadAllBytes(Copy(image, "copy.86f")).Should().Equal(File.ReadAllBytes(path));
    }

    /// <summary>
    ///     Images written by other tools keep, written back, what their arrays hold past each track's length, a track
    ///     with less room than 86Box reads for it and the order of the tracks in the file
    /// </summary>
    [Test]
    public void ImagesOfOtherToolsRoundTripByteForByte()
    {
        string path = Path.Combine(_directory, "other.86f");

        // Whole cell counts: 99,992 cells in 6,250 words with a stray cell after them, 49,864 cells in 6,233 bytes
        // where 86Box reads 3,117 words
        byte[] first = new byte[12_500];
        Cells(99_992, 1).CopyTo(first, 0);
        first[^1] = 0x40;

        byte[] second = Cells(49_864, 2);

        File.WriteAllBytes(path,
                           Build(0x020C, 0x1080, [((ushort)0x0A, 99_992, first), ((ushort)0x02, 49_864, second)]));

        // The second track first in the file
        byte[] file   = File.ReadAllBytes(path);
        int    start  = 8 + 1024;
        int    length = 10 + first.Length;
        byte[] moved  = [..file[..start], ..file[(start + length)..], ..file[start..(start + length)]];
        BitConverter.GetBytes((uint)(start + file.Length - start - length)).CopyTo(moved, 8);
        BitConverter.GetBytes((uint)start).CopyTo(moved, 12);
        File.WriteAllBytes(path, moved);

        D86F image = Open(path);
        image.ReadBitstream(0, 1, 0, out BitstreamInfo info, out byte[] bits, out _).Should().Be(ErrorNumber.NoError);
        info.BitLength.Should().Be(49_864);
        bits.Should().Equal(second);

        File.ReadAllBytes(Copy(image, "copy.86f")).Should().Equal(moved);
    }

    [Test]
    public void TracksItCannotStoreAreRefused()
    {
        D86F image = Create(out _);

        image.WriteBitstream(Info(2, 0, 1000), Cells(1000, 1), [0], null, null, null, null)
             .Should()
             .Be(ErrorNumber.NotSupported);

        BitstreamInfo half = Info(0, 0, 1000);
        half.SubTrack = 2;
        image.WriteBitstream(half, Cells(1000, 1), [0], null, null, null, null).Should().Be(ErrorNumber.NotSupported);

        image.WriteBitstream(Info(0, 0, 1000), Cells(1000, 1), [0, 100], null, null, null, null)
             .Should()
             .Be(ErrorNumber.NotSupported, "hard-sectored tracks have more than one index");

        image.WriteBitstream(Info(0, 0, 1000, cellTime: 0), Cells(1000, 1), [0], null, null, null, null)
             .Should()
             .Be(ErrorNumber.NotSupported);
    }

    [Test]
    public void IdentifyIsStrict()
    {
        string path  = Path.Combine(_directory, "bad.86f");
        D86F   image = new();
        byte[] cells = new byte[25_000];

        File.WriteAllBytes(path, Build(0x020A, 0, [((ushort)0x0A, null, cells)]));
        image.Identify(Filter(path)).Should().BeFalse("86Box no longer loads development versions");

        File.WriteAllBytes(path, Build(0x020C, 0x4000, [((ushort)0x0A, null, cells)]));
        image.Identify(Filter(path)).Should().BeFalse("bit 14 is not defined");

        byte[] file = Build(0x020C, 0, [((ushort)0x0A, null, cells)]);
        file[0] = (byte)'X';
        File.WriteAllBytes(path, file);
        image.Identify(Filter(path)).Should().BeFalse();

        File.WriteAllBytes(path, Build(0x020B, 0, [((ushort)0x0A, null, cells)]));
        image.Identify(Filter(path)).Should().BeTrue();
    }

    static ZZZNoFilter Filter(string path)
    {
        ZZZNoFilter filter = new();
        filter.Open(path).Should().Be(ErrorNumber.NoError);

        return filter;
    }
}