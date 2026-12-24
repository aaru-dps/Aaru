// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FamicomDiskDecoderTests.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Aaru unit testing.
//
// --[ Description ] ----------------------------------------------------------
//
//     Tests the Famicom Disk System decoder on synthetic sides.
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
using System.Linq;
using System.Text;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;
using Aaru.Flux;
using Aaru.Flux.Decoders;
using Aaru.Flux.Recovery;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Flux;

/// <summary>Writes Famicom Disk System sides as cells, as the RAM adapter records them</summary>
internal static class SyntheticFamicomDisk
{
    /// <summary>Cell time of a side, in nanoseconds: half a bit at 96.4 kbit/s</summary>
    public const double CELL_TIME = 1e9 / (2 * 96_400.0);

    /// <summary>The blocks of a side, each with its type byte and without its CRC</summary>
    /// <param name="files">Files on the side</param>
    public static List<byte[]> Blocks(int files)
    {
        byte[] info = new byte[FamicomDiskDecoder.DISK_INFO_SIZE];
        info[0] = FamicomDiskDecoder.DISK_INFO_BLOCK;
        Encoding.ASCII.GetBytes("*NINTENDO-HVC*").CopyTo(info, 1);
        Encoding.ASCII.GetBytes("TST ").CopyTo(info, 16);

        List<byte[]> blocks = [info, [FamicomDiskDecoder.FILE_AMOUNT_BLOCK, (byte)files]];

        for(int f = 0; f < files; f++)
        {
            int    size   = 100 + f * 37;
            byte[] header = new byte[FamicomDiskDecoder.FILE_HEADER_SIZE];
            header[0] = FamicomDiskDecoder.FILE_HEADER_BLOCK;
            header[1] = (byte)f;
            header[2] = (byte)f;
            Encoding.ASCII.GetBytes($"FILE{f:D4}").CopyTo(header, 3);
            header[13] = (byte)size;
            header[14] = (byte)(size >> 8);

            byte[] data = new byte[1 + size];
            data[0] = FamicomDiskDecoder.FILE_DATA_BLOCK;
            new Random(f).NextBytes(data.AsSpan(1));

            blocks.Add(header);
            blocks.Add(data);
        }

        return blocks;
    }

    static byte Reverse(byte b)
    {
        byte r = 0;

        for(int i = 0; i < 8; i++) r |= (byte)((b >> i & 1) << 7 - i);

        return r;
    }

    /// <summary>The cells of a side: a lead-in gap, then every block after its gap and end mark</summary>
    /// <param name="blocks">The blocks</param>
    /// <param name="badCrc">Index of a block whose CRC is written wrong, -1 for none</param>
    public static (byte[] bits, uint length) Side(IReadOnlyList<byte[]> blocks, int badCrc = -1)
    {
        IbmDecoderTests.TrackWriter writer = new(true);

        writer.Byte(0x00, 3000);

        for(int b = 0; b < blocks.Count; b++)
        {
            writer.Byte(0x00, 122);

            // The gap end mark, 0x80 least significant bit first
            writer.Byte(Reverse(0x80));

            ushort crc = FamicomDiskDecoder.Crc(blocks[b]);

            if(b == badCrc) crc ^= 0x5A5A;

            foreach(byte value in blocks[b]) writer.Byte(Reverse(value));

            writer.Byte(Reverse((byte)crc));
            writer.Byte(Reverse((byte)(crc >> 8)));
        }

        writer.Byte(0x00, 2000);

        return writer.Finish(writer.Position);
    }

    /// <summary>
    ///     The intervals between transitions of a side's cells in ticks of a sample clock, one byte each, the longest
    ///     255, as an FDSStick's raw dump holds them
    /// </summary>
    /// <param name="bits">The cells</param>
    /// <param name="length">Number of cells</param>
    /// <param name="clock">Sample clock in Hz</param>
    /// <param name="seed">Seed of the jitter</param>
    public static byte[] Raw(byte[] bits, uint length, double clock, int seed)
    {
        Revolution  revolution = SyntheticFlux.Revolution(bits, length, CELL_TIME, seed);
        List<byte>  raw        = [];
        double      previous   = 0;
        double      tick       = 1e9 / clock;

        foreach(double transition in revolution.Transitions)
        {
            raw.Add((byte)Math.Clamp(Math.Round((transition - previous) / tick), 1, 255));
            previous = transition;
        }

        return raw.ToArray();
    }
}

/// <summary>Famicom Disk System sides, written as the format says, read back</summary>
[TestFixture]
[Category("Unit")]
public class FamicomDiskDecoderTests
{
    [Test]
    public void Crc_of_a_block_and_its_crc_checks()
    {
        byte[] block = [FamicomDiskDecoder.FILE_AMOUNT_BLOCK, 6];
        ushort crc   = FamicomDiskDecoder.Crc(block);

        FamicomDiskDecoder.Check([..block, (byte)crc, (byte)(crc >> 8)]).Should().BeTrue();
        FamicomDiskDecoder.Check([..block, (byte)(crc ^ 1), (byte)(crc >> 8)]).Should().BeFalse();
    }

    [Test]
    public void Bitstream_gives_back_the_blocks()
    {
        List<byte[]>       blocks = SyntheticFamicomDisk.Blocks(5);
        (byte[] bits, uint length) = SyntheticFamicomDisk.Side(blocks, 7);

        BitstreamInfo info = new()
        {
            BitLength       = length,
            NominalCellTime = (ulong)(SyntheticFamicomDisk.CELL_TIME * 1000),
            Encoding        = FloppyEncoding.Mfm
        };

        new FamicomDiskDecoder().Decode(info, bits, [0], null, out FloppyTrackInfo track,
                                        out FloppySectorInfo[] sectors, out byte[] data)
                                .Should()
                                .Be(ErrorNumber.NoError);

        track.Encoding.Should().Be(FloppyEncoding.Mfm);
        track.DataRateKbps.Should().Be(96);
        sectors.Should().HaveCount(blocks.Count);

        for(int s = 0; s < blocks.Count; s++)
        {
            sectors[s].IdSector.Should().Be((ushort)s);
            sectors[s].Length.Should().Be((uint)blocks[s].Length);
            sectors[s].Flags.Should().HaveFlag(FloppySectorFlags.NoSizeCode);
            sectors[s].Status.Should().Be(s == 7 ? SectorStatus.Errored : SectorStatus.Dumped);
            data.AsSpan((int)sectors[s].Offset, blocks[s].Length).ToArray().Should().Equal(blocks[s]);
        }
    }

    /// <summary>
    ///     A single block whose CRC fails is what another track's data or noise gives by chance: the track is not taken
    /// </summary>
    [Test]
    public void Track_of_a_single_bad_block_is_not_taken()
    {
        (byte[] bits, uint length) = SyntheticFamicomDisk.Side([SyntheticFamicomDisk.Blocks(0)[0]], 0);

        BitstreamInfo info = new()
        {
            BitLength       = length,
            NominalCellTime = (ulong)(SyntheticFamicomDisk.CELL_TIME * 1000),
            Encoding        = FloppyEncoding.Mfm
        };

        new FamicomDiskDecoder().Decode(info, bits, [0], null, out _, out _, out _)
                                .Should()
                                .Be(ErrorNumber.NoData);
    }

    /// <summary>A file data block whose header did not check has no known size, so it is not read</summary>
    [Test]
    public void File_data_after_a_bad_header_is_skipped()
    {
        List<byte[]> blocks = SyntheticFamicomDisk.Blocks(2);
        (byte[] bits, uint length) = SyntheticFamicomDisk.Side(blocks, 2);

        RecoverableField[] fields = new FamicomDiskDecoder().Fields(bits, length);

        fields.Select(static f => f.Mark).Should().Equal(1, 2, 3, 3, 4);
        fields[2].Valid.Should().BeFalse();
        fields.Where(static (_, i) => i != 2).Should().OnlyContain(static f => f.Valid);
    }

    /// <summary>Through the flux, the recovery engine choosing the decoder among all of them</summary>
    [Test]
    public void Flux_is_recovered_by_the_famicom_disk_decoder()
    {
        List<byte[]> blocks = SyntheticFamicomDisk.Blocks(4);
        (byte[] bits, uint length) = SyntheticFamicomDisk.Side(blocks);

        Revolution[] revolutions = [SyntheticFlux.Revolution(bits, length, SyntheticFamicomDisk.CELL_TIME, 1)];

        TrackRecoveryResult result = TrackRecovery.Recover(revolutions, FloppyDecoders.All(), new RecoveryOptions());

        result.Decoder.Should().BeOfType<FamicomDiskDecoder>();

        FloppyTrack floppy = FloppyTrackBuilder.Build(result, 0, 0, 0, revolutions);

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

    /// <summary>An IBM MFM track holds no Famicom Disk System blocks</summary>
    [Test]
    public void Ibm_tracks_are_not_read()
    {
        (byte[] ibm, uint ibmLength, _) = IbmDecoderTests.Track(true, 100_000);

        new FamicomDiskDecoder().Fields(ibm, ibmLength).Should().BeEmpty();
    }
}