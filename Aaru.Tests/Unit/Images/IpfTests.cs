// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : IpfTests.cs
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
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;
using Aaru.Filters;
using Aaru.Images;
using FluentAssertions;
using NUnit.Framework;
using static Aaru.Tests.Unit.Images.SpsFiles;

namespace Aaru.Tests.Unit.Images;

/// <summary>
///     IPF: tracks built from small descriptions written here, checked cell by cell against the cells worked out by
///     hand from the format's rules
/// </summary>
[TestFixture]
[Category("Unit")]
public class IpfTests
{
    [SetUp]
    public void SetUp() => _directory = Directory.CreateTempSubdirectory("aaru-ipf-").FullName;

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, true);

    string _directory;

    const uint CAPS_ENCODER = 1;
    const uint SPS_ENCODER  = 2;

    /// <summary>An INFO chunk: floppy, the encoder, release 132 revision 1, 2015-02-11 13:33:38.935, platform</summary>
    static byte[] Info(uint encoder, uint platform = 1, uint disk = 2, uint creator = 4097) =>
        Chunk("INFO",
              Words(1, encoder, 1, 132, 1, 0xC0D3D4A8, 0, 83, 0, 1, 20150211, 133338935, platform, 0, 0, 0, disk,
                    creator, 0, 0, 0));

    /// <summary>An IMGE chunk</summary>
    static byte[] Imge(uint cylinder, uint head, uint density, uint startBit, uint blocks, uint key, uint flags = 0,
                       uint cells = 0) =>
        Chunk("IMGE",
              Words(cylinder, head, density, 1, (cells + 7) / 8, startBit / 8, startBit, 0, 0, cells, blocks, 0, flags,
                    key, 0, 0, 0));

    /// <summary>A block descriptor</summary>
    static byte[] Block(uint dataCells, uint gapCells, uint gapOffset, uint cellType, uint flags, uint gapValue,
                        uint dataOffset) =>
        Words(dataCells, gapCells, gapOffset, cellType, 1, flags, gapValue, dataOffset);

    string Write(byte[] file)
    {
        string path = Path.Combine(_directory, "test.ipf");
        File.WriteAllBytes(path, file);

        return path;
    }

    static ZZZNoFilter Filter(string path)
    {
        ZZZNoFilter filter = new();
        filter.Open(path).Should().Be(ErrorNumber.NoError);

        return filter;
    }

    static IPF Open(string path)
    {
        ZZZNoFilter filter = Filter(path);
        IPF         image  = new();
        image.Identify(filter).Should().BeTrue();
        image.Open(filter).Should().Be(ErrorNumber.NoError);

        return image;
    }

    /// <summary>
    ///     A CAPS-encoder track of one block: the 4489 mark, then FE and 00 MFM-encoded (48 cells), and a gap of 32
    ///     cells from the 4E gap value, the block at cell 8
    /// </summary>
    static byte[] CapsTrack()
    {
        // Data stream: mark 2 bytes 44 89, data 2 bytes FE 00, end
        byte[] stream = [0x21, 0x02, 0x44, 0x89, 0x22, 0x02, 0xFE, 0x00, 0x00];
        byte[] area   = Concat(Block(48, 32, 6, 4, 0, 0x4E, 32), stream);

        return Concat(Imge(0, 0, 2, 8, 1, 1, 0, 80), Data(1, area));
    }

    [Test]
    public void CapsEncoderTrackIsBuiltCellByCell()
    {
        IPF image = Open(Write(Concat(Caps(), Info(CAPS_ENCODER), CapsTrack())));

        image.ReadBitstream(0, 0, 0, out BitstreamInfo info, out byte[] bits, out uint[] index)
             .Should()
             .Be(ErrorNumber.NoError);

        // The forward gap fill 9254 then the backward one 9254 wrap over the index: its last 8 cells come first
        bits.Should().Equal(0x54, 0x44, 0x89, 0x55, 0x54, 0xAA, 0xAA, 0x92, 0x54, 0x92);
        info.BitLength.Should().Be(80);
        index.Should().Equal(0u);
        info.NominalCellTime.Should().Be(2_000_000);
        info.Encoding.Should().Be(FloppyEncoding.AmigaMfm);
        info.Construction.Should().Be(BitstreamConstruction.Imported);

        // The two fills of the gap meet 16 cells into it
        info.Flags.Should().Be(BitstreamFlags.HasWriteSplice);
        info.WriteSplice.Should().Be(72);

        image.ReadBitstreamWeakMask(0, 0, 0, out _).Should().Be(ErrorNumber.NoData);
        image.ReadBitstreamCellTimes(0, 0, 0, out _).Should().Be(ErrorNumber.NoData);
        image.ReadBitstreamSources(0, 0, 0, out _).Should().Be(ErrorNumber.NoData);
        image.ReadBitstreamProvenance(0, 0, 0, out string provenance).Should().Be(ErrorNumber.NoError);
        provenance.Should().Contain("\"format\":\"IPF\"").And.Contain("\"startBit\":8");
    }

    [Test]
    public void SpsEncoderTrackWithGapStreamsAndWeakBits()
    {
        // Gap streams: forward = length 16 bits, sample 8 bits 4E, end; backward = sample 8 bits FF (a loop), end
        byte[] gaps = [0x21, 0x10, 0x22, 0x08, 0x4E, 0x00, 0x22, 0x08, 0xFF, 0x00];

        // Data stream: data 00, weak 1 byte, data FF, end
        byte[] data = [0x22, 0x01, 0x00, 0x25, 0x01, 0x22, 0x01, 0xFF, 0x00];
        byte[] area = Concat(Block(48, 48, 32, 1, 3, 0, 42), gaps, data);

        IPF image = Open(Write(Concat(Caps(), Info(SPS_ENCODER, 2), Imge(5, 1, 2, 0, 1, 7, 1, 96), Data(7, area))));

        image.ReadBitstream(1, 5, 0, out BitstreamInfo info, out byte[] bits, out _).Should().Be(ErrorNumber.NoError);

        // 00 → AAAA, 16 weak cells as zeros, FF → 5555, forward 4E 4E after a 1 → 1254 9254, backward FF → 5555. The
        // block starts with data after a cell that is 1: its first clock is cleared.
        bits.Should().Equal(0x2A, 0xAA, 0x00, 0x00, 0x55, 0x55, 0x12, 0x54, 0x92, 0x54, 0x55, 0x55);
        info.BitLength.Should().Be(96);
        info.Encoding.Should().Be(FloppyEncoding.Mfm);
        info.Flags.Should().Be(BitstreamFlags.HasWeakMask | BitstreamFlags.HasWriteSplice);

        // The counted forward stream keeps its 32 cells, the backward loop fills the rest
        info.WriteSplice.Should().Be(80);

        image.ReadBitstreamWeakMask(1, 5, 0, out byte[] mask).Should().Be(ErrorNumber.NoError);
        mask.Should().Equal(0x00, 0x00, 0xFF, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00);
    }

    [Test]
    public void TrackGapSplitsAtTheIndex()
    {
        // One block of 32 cells (00 00) at cell 20, a gap of 48 cells spanning the index
        byte[] stream = [0x22, 0x02, 0x00, 0x00, 0x00];
        byte[] area   = Concat(Block(32, 48, 4, 6, 0, 0x4E, 32), stream);

        IPF image = Open(Write(Concat(Caps(), Info(CAPS_ENCODER), Imge(0, 0, 2, 20, 1, 1, 0, 80), Data(1, area))));

        image.ReadBitstream(0, 0, 0, out BitstreamInfo info, out byte[] bits, out _).Should().Be(ErrorNumber.NoError);

        // The forward fill ends at the index, the backward fill from it to the block
        info.WriteSplice.Should().Be(0);
        info.BitLength.Should().Be(80);

        // The block, from cell 20: 00 00 → AAAA AAAA
        Cells(bits, 20, 32).Should().Equal(Cells([0xAA, 0xAA, 0xAA, 0xAA], 0, 32));

        // Forward: 4E 4E after a 0 → 9254 9254, its first 28 cells
        Cells(bits, 52, 28).Should().Equal(Cells([0x92, 0x54, 0x92, 0x54], 0, 28));

        // Backward: 4E 4E after the forward's last cell, 0 → 9254 9254, its last 20 cells
        Cells(bits, 0, 20).Should().Equal(Cells([0x92, 0x54, 0x92, 0x54], 12, 20));
    }

    [Test]
    public void TrackLengthIsNotRoundedToBytes()
    {
        // A single block of 36 data cells (mark 4 bits in bit mode, then 16 data bits) and 10 gap cells
        byte[] stream = [0x21, 0x04, 0x90, 0x22, 0x10, 0xFF, 0xFF, 0x00];
        byte[] area   = Concat(Block(36, 10, 0, 1, 4, 0x00, 32), stream);

        IPF image = Open(Write(Concat(Caps(), Info(SPS_ENCODER), Imge(0, 0, 2, 0, 1, 1, 0, 46), Data(1, area))));

        image.ReadBitstream(0, 0, 0, out BitstreamInfo info, out byte[] bits, out _).Should().Be(ErrorNumber.NoError);

        info.BitLength.Should().Be(46);
        bits.Should().HaveCount(6);

        // 1001, then FF FF after a 1 → 0101…, then the gap: 00 after a 1 → 0010 1010 10
        Cells(bits, 0, 46)
           .Should()
           .Equal(Cells([0x95, 0x55, 0x55, 0x55, 0x52, 0xAA], 0, 46));
    }

    [Test]
    public void DensityTypesBecomeCellTimeRuns()
    {
        // Speedlock (Amiga): block 1 data 10 % slower, block 2 data 10 % faster
        byte[] stream = [0x22, 0x04, 0x00, 0x00, 0x00, 0x00, 0x00];
        byte[] area = Concat(Block(64, 0, 8, 0, 0, 0, 96), Block(64, 0, 8, 0, 0, 0, 96), Block(64, 64, 8, 8, 0, 0, 96),
                             stream);

        IPF image = Open(Write(Concat(Caps(), Info(CAPS_ENCODER), Imge(0, 0, 6, 0, 3, 1, 0, 256), Data(1, area))));

        image.ReadBitstream(0, 0, 0, out BitstreamInfo info, out _, out _).Should().Be(ErrorNumber.NoError);
        info.CellRunCount.Should().Be(4);
        info.NominalCellTime.Should().Be(2_000_000);

        image.ReadBitstreamCellTimes(0, 0, 0, out BitstreamCellRun[] runs).Should().Be(ErrorNumber.NoError);

        runs.Should()
            .Equal(new BitstreamCellRun
                   {
                       FirstCell = 0,
                       CellTime  = 2_000_000
                   },
                   new BitstreamCellRun
                   {
                       FirstCell = 64,
                       CellTime  = 2_200_000
                   },
                   new BitstreamCellRun
                   {
                       FirstCell = 128,
                       CellTime  = 1_800_000
                   },
                   new BitstreamCellRun
                   {
                       FirstCell = 192,
                       CellTime  = 2_000_000
                   });
    }

    [Test]
    public void UnformattedAndDamagedTracksHaveNoBitstream()
    {
        byte[] file = Concat(Caps(),
                             Info(CAPS_ENCODER),
                             CapsTrack(),
                             Imge(1, 0, 1, 0, 0, 2),
                             Imge(2, 0, 2, 8, 1, 3, 0, 80),
                             Data(2, []));

        // Track 2 is track 0's description with a wrong data area CRC
        byte[] damaged = CapsTrack()[80..];
        byte[] area    = damaged[28..];
        file = Concat(file, Chunk("DATA", Words((uint)area.Length, (uint)area.Length * 8, 0xDEADBEEF, 3)), area);

        IPF image = Open(Write(file));

        image.GetAllBitstreams(out List<BitstreamInfo> list).Should().Be(ErrorNumber.NoError);
        list.Should().ContainSingle().Which.Track.Should().Be(0);
        image.ReadBitstream(0, 1, 0, out _, out _, out _).Should().Be(ErrorNumber.SectorNotFound);
        image.ReadBitstream(0, 2, 0, out _, out _, out _).Should().Be(ErrorNumber.SectorNotFound);
        image.Info.Cylinders.Should().Be(3);
        image.Info.Heads.Should().Be(1);
    }

    [Test]
    public void InfoBecomesMetadata()
    {
        IPF image = Open(Write(Concat(Caps(), Info(SPS_ENCODER, 2, 3, 4097), CapsTrack())));

        image.Info.Application.Should().Be("SPS");
        image.Info.ApplicationVersion.Should().Be("1");
        image.Info.CreationTime.Should().Be(new DateTime(2015, 2, 11, 13, 33, 38, 935));
        image.Info.MediaSequence.Should().Be(3);
        image.Info.Creator.Should().Be("4097");
        image.Info.Comments.Should().Contain("132");
        image.AaruMetadata.Systems.Should().Equal("Atari ST");
    }

    [Test]
    public void IdentifyIsStrict()
    {
        IPF ipf = new();

        // No INFO: identified, as SPS's library does, but not opened
        string path = Write(Concat(Caps(), CapsTrack()));
        ipf.Identify(Filter(path)).Should().BeTrue();
        ipf.Open(Filter(path)).Should().Be(ErrorNumber.InvalidArgument);

        // An IPX side file has no tracks
        path = Write(Concat(Caps(), Info(SPS_ENCODER), Chunk("CTEI", new byte[64])));
        ipf.Identify(Filter(path)).Should().BeFalse();
        new CTRaw().Identify(Filter(path)).Should().BeFalse();

        // A wrong CRC in the first chunk
        byte[] file = Concat(Caps(), Info(SPS_ENCODER), CapsTrack());
        file[11] ^= 1;
        ipf.Identify(Filter(Write(file))).Should().BeFalse();

        // A wrong CRC further on
        file = Concat(Caps(), Info(SPS_ENCODER), CapsTrack());
        file[40] ^= 1;
        ipf.Identify(Filter(Write(file))).Should().BeFalse();

        // Cut short
        file = Concat(Caps(), Info(SPS_ENCODER), CapsTrack());
        ipf.Identify(Filter(Write(file[..^4]))).Should().BeTrue();
        ipf.Identify(Filter(Write(file[..50]))).Should().BeFalse();

        // A CT RAW is not an IPF
        path = Write(Concat(Caps(), Data(1, [0]), Chunk("TRCK", Words(0, 0, 0, 1))));
        ipf.Identify(Filter(path)).Should().BeFalse();
        new CTRaw().Identify(Filter(path)).Should().BeTrue();

        ipf.Identify(Filter(Write("CAPS"u8.ToArray()))).Should().BeFalse();
    }

    /// <summary>Cells of a buffer, one per element</summary>
    static byte[] Cells(byte[] bits, int first, int count)
    {
        byte[] cells = new byte[count];

        for(int i = 0; i < count; i++) cells[i] = (byte)(bits[(first + i) / 8] >> 7 - (first + i) % 8 & 1);

        return cells;
    }
}