// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FdsStickTests.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Aaru unit testing.
//
// --[ Description ] ----------------------------------------------------------
//
//     Tests the FDSStick flux reader and writer on sides built in memory.
//
// --[ License ] --------------------------------------------------------------
//
//     This library is free software; you can redistribute it and/or modify
//     it under the terms of the GNU Lesser General Public License as
//     published by the Free Software Foundation; either version 2.1 of the
//     License, or (at your option) any later version.
//
//     This library is distributed in the hope that it will be useful, but
//     WITHOUT ANY WARRANTY; without even the implied warranty of
//     MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU
//     Lesser General Public License for more details.
//
//     You should have received a copy of the GNU Lesser General Public
//     License along with this library; if not, see <http://www.gnu.org/licenses/>.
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
using Aaru.Core;
using Aaru.Filters;
using Aaru.Flux;
using Aaru.Flux.Decoders;
using Aaru.Flux.Recovery;
using Aaru.Images;
using Aaru.Tests.Unit.Flux;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Images;

/// <summary>FDSStick dumps of Famicom Disk System sides: read, decoded, written and read back</summary>
[TestFixture]
[Category("Unit")]
public class FdsStickTests
{
    /// <summary>The other sides of a disk are opened through the filters</summary>
    [OneTimeSetUp]
    public void InitTest() => PluginBase.Init();

    [SetUp]
    public void SetUp() => _directory = Directory.CreateTempSubdirectory("aaru-fdsstick-").FullName;

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, true);

    string _directory;

    static FdsStick Open(string path, bool identifies = true)
    {
        ZZZNoFilter filter = new();
        filter.Open(path).Should().Be(ErrorNumber.NoError);

        FdsStick image = new();
        image.Identify(filter).Should().Be(identifies);

        if(identifies) image.Open(filter).Should().Be(ErrorNumber.NoError);

        return image;
    }

    /// <summary>The blocks the recovery engine reads from a side of an image</summary>
    static FloppyTrack Decode(FdsStick image, uint head, ushort track)
    {
        image.ReadFluxCapture(head, track, 0, 0, out ulong indexResolution, out ulong dataResolution,
                              out byte[] index, out byte[] data)
             .Should()
             .Be(ErrorNumber.NoError);

        List<Revolution> revolutions = FluxTrack.Revolutions(dataResolution, FluxCodec.Decode(data),
                                                             indexResolution, FluxCodec.Decode(index));

        revolutions.Should().ContainSingle();

        TrackRecoveryResult result = TrackRecovery.Recover(revolutions, FloppyDecoders.All(), new RecoveryOptions());

        result.Decoder.Should().BeOfType<FamicomDiskDecoder>();

        return FloppyTrackBuilder.Build(result, head, track, 0, revolutions);
    }

    static void ShouldHoldBlocks(FloppyTrack floppy, IReadOnlyList<byte[]> blocks)
    {
        floppy.Sectors.Should().HaveCount(blocks.Count);

        foreach(FloppySectorInfo sector in floppy.Sectors)
        {
            sector.Status.Should().Be(SectorStatus.Dumped);

            floppy.Data.AsSpan((int)sector.Offset, (int)sector.Length)
                  .ToArray()
                  .Should()
                  .Equal(blocks[sector.IdSector]);
        }
    }

    /// <summary>Two sides, each a file named with its letter, sampled at either clock</summary>
    [TestCase(6_000_000)]
    [TestCase(9_000_000)]
    public void Both_sides_are_read_at_either_clock(double clock)
    {
        List<byte[]>[] blocks = [SyntheticFamicomDisk.Blocks(3), SyntheticFamicomDisk.Blocks(5)];

        for(int s = 0; s < 2; s++)
        {
            (byte[] bits, uint length) = SyntheticFamicomDisk.Side(blocks[s]);
            File.WriteAllBytes(Path.Combine(_directory, $"disk-{(char)('A' + s)}.raw"),
                               SyntheticFamicomDisk.Raw(bits, length, clock, s));
        }

        FdsStick image = Open(Path.Combine(_directory, "disk-B.raw"));

        image.Info.Heads.Should().Be(2);
        image.Info.MediaType.Should().Be(MediaType.QuickDisk);
        image.GetAllFluxCaptures(out List<FluxCapture> captures).Should().Be(ErrorNumber.NoError);
        captures.Should().HaveCount(2);
        captures.Should().OnlyContain(c => c.DataResolution == (ulong)Math.Round(1e12 / clock));

        for(uint h = 0; h < 2; h++) ShouldHoldBlocks(Decode(image, h, 0), blocks[h]);
    }

    /// <summary>A raw03 side, its classes packed high bits first as the FDSStick sends them or low bits first</summary>
    [TestCase(true)]
    [TestCase(false)]
    public void Raw03_side_is_read(bool highFirst)
    {
        List<byte[]> blocks = SyntheticFamicomDisk.Blocks(4);
        (byte[] bits, uint length) = SyntheticFamicomDisk.Side(blocks);
        byte[] raw = SyntheticFamicomDisk.Raw(bits, length, 6_000_000, 1);

        byte[] packed = new byte[(raw.Length + 3) / 4];

        for(int i = 0; i < raw.Length; i++)
        {
            int c = (int)Math.Round(raw[i] / (6_000_000 / (2 * 96_400.0))) - 2;
            c = c is < 0 or > 2 ? 3 : c;
            packed[i / 4] |= (byte)(c << (highFirst ? 6 - i % 4 * 2 : i % 4 * 2));
        }

        string path = Path.Combine(_directory, "side.raw03");
        File.WriteAllBytes(path, packed);

        ShouldHoldBlocks(Decode(Open(path), 0, 0), blocks);
    }

    /// <summary>Files of the name but not the contents are not FDSStick dumps</summary>
    [Test]
    public void Other_raw_files_are_not_identified()
    {
        string path  = Path.Combine(_directory, "noise.raw");
        byte[] bytes = new byte[300_000];
        new Random(5).NextBytes(bytes);
        File.WriteAllBytes(path, bytes);
        Open(path, false);

        // A side, but named otherwise
        List<byte[]> blocks = SyntheticFamicomDisk.Blocks(1);
        (byte[] bits, uint length) = SyntheticFamicomDisk.Side(blocks);
        path = Path.Combine(_directory, "side.bin");
        File.WriteAllBytes(path, SyntheticFamicomDisk.Raw(bits, length, 6_000_000, 1));
        Open(path, false);
    }

    /// <summary>The bytes of a side as the controller reads them, as an FDSStick binary dump holds them</summary>
    static byte[] Binary(IReadOnlyList<byte[]> blocks, int badCrc = -1)
    {
        List<byte> side = [..new byte[3400]];

        for(int b = 0; b < blocks.Count; b++)
        {
            ushort crc = FamicomDiskDecoder.Crc(blocks[b]);

            if(b == badCrc) crc ^= 0x5A5A;

            side.Add(0x80);
            side.AddRange(blocks[b]);
            side.Add((byte)crc);
            side.Add((byte)(crc >> 8));
            side.AddRange(new byte[122]);
        }

        return side.ToArray();
    }

    /// <summary>Two sides of controller bytes: each block a sector, numbered in order, bad CRCs kept</summary>
    [Test]
    public void Binary_sides_are_read()
    {
        List<byte[]>[] blocks = [SyntheticFamicomDisk.Blocks(3), SyntheticFamicomDisk.Blocks(2)];

        File.WriteAllBytes(Path.Combine(_directory, "disk-A.bin"), Binary(blocks[0], 3));
        File.WriteAllBytes(Path.Combine(_directory, "disk-B.bin"), Binary(blocks[1]));

        ZZZNoFilter filter = new();
        filter.Open(Path.Combine(_directory, "disk-A.bin")).Should().Be(ErrorNumber.NoError);

        FdsStickBin image = new();
        image.Identify(filter).Should().BeTrue();
        image.Open(filter).Should().Be(ErrorNumber.NoError);
        image.Info.Heads.Should().Be(2);

        for(uint h = 0; h < 2; h++)
        {
            image.GetFloppyTrackLayout(h, 0, 0, out _, out FloppySectorInfo[] sectors).Should().Be(ErrorNumber.NoError);
            sectors.Should().HaveCount(blocks[h].Count);

            for(uint s = 0; s < sectors.Length; s++)
            {
                image.ReadFloppySector(h, 0, 0, s, out byte[] data, out FloppySectorInfo info)
                     .Should()
                     .Be(ErrorNumber.NoError);

                info.Status.Should().Be(h == 0 && s == 3 ? SectorStatus.Errored : SectorStatus.Dumped);
                data.Should().Equal(blocks[h][(int)s]);
            }
        }
    }

    /// <summary>A file of controller bytes without the disk information block is not an FDSStick dump</summary>
    [Test]
    public void Other_binary_files_are_not_identified()
    {
        List<byte[]> blocks = SyntheticFamicomDisk.Blocks(2);
        blocks[0][1] = (byte)'#';

        string path = Path.Combine(_directory, "other.bin");
        File.WriteAllBytes(path, Binary(blocks));

        ZZZNoFilter filter = new();
        filter.Open(path).Should().Be(ErrorNumber.NoError);
        new FdsStickBin().Identify(filter).Should().BeFalse();
    }
}