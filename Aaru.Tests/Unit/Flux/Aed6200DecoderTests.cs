// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Aed6200DecoderTests.cs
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
using System.Linq;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;
using Aaru.Flux;
using Aaru.Flux.Decoders;
using Aaru.Flux.Recovery;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Flux;

/// <summary>AED 6200P tracks written by an encoder of the format, read back</summary>
[TestFixture]
[Category("Unit")]
public class Aed6200DecoderTests
{
    const int CELLS = 200_000;

    /// <summary>The track of a disk, sectors as (sector number, size, data mark) in physical order</summary>
    static (byte[] bits, uint length) Track(int cylinder, (int sector, int size, int mark)[] sectors)
    {
        IbmDecoderTests.TrackWriter writer = new(true);

        foreach((int sector, int size, int mark) in sectors)
        {
            writer.Byte(0x4E, 16);
            writer.Byte(0x00, 12);

            byte[] id = [(byte)cylinder, (byte)(size & 0xFF), (byte)sector, (byte)(size >> 8)];
            writer.Raw(0xC6, Aed6200Decoder.ID_MARK_CLOCK);
            writer.Bytes(id);
            ushort idCrc = FloppyCrc.Update(FloppyCrc.Compute(0xC6), id);
            writer.Bytes([(byte)(idCrc >> 8), (byte)idCrc]);

            writer.Byte(0x4E, 20);
            writer.Byte(0x00, 12);

            byte[] data = IbmDecoderTests.Data(sector + cylinder * 3, size);
            writer.Raw((byte)mark, Aed6200Decoder.DataMarks[mark - 0xC0].clock);
            writer.Bytes(data);
            ushort crc = FloppyCrc.Update(FloppyCrc.Compute((byte)mark), data);
            writer.Bytes([(byte)(crc >> 8), (byte)crc]);
        }

        return writer.Finish(CELLS);
    }

    /// <summary>
    ///     32 sectors of 256 bytes with the interleave of the AED disks (0, 16, 1, 17...), then a track of sizes the
    ///     disk does not use, and every data mark
    /// </summary>
    [TestCase(0)]
    [TestCase(1)]
    public void Flux_gives_back_the_sectors(int layout)
    {
        (int Sector, int Size, int Mark)[] sectors = layout == 0
                                        ? Enumerable.Range(0, 32)
                                                    .Select(static i => (i / 2 + (i % 2) * 16, 256, 0xC0))
                                                    .ToArray()
                                        :
                                        [
                                            (1, 128, 0xC0), (2, 512, 0xC1), (3, 1024, 0xC2), (4, 256, 0xC3),
                                            (5, 128, 0xC0)
                                        ];

        (byte[] bits, uint length) = Track(7, sectors);

        Revolution[] revolutions =
        [
            SyntheticFlux.Revolution(bits, length, 1000, 1),
            SyntheticFlux.Revolution(bits, length, 1000, 2)
        ];

        TrackRecoveryResult result = TrackRecovery.Recover(revolutions, FloppyDecoders.All(), new RecoveryOptions());

        result.Decoder.Should().BeOfType<Aed6200Decoder>();

        FloppyTrack floppy = FloppyTrackBuilder.Build(result, 0, 7, 0, revolutions);

        floppy.Sectors.Select(static s => (int)s.IdSector).Should().Equal(sectors.Select(static s => s.Sector));

        for(int i = 0; i < sectors.Length; i++)
        {
            FloppySectorInfo sector = floppy.Sectors[i];

            sector.Status.Should().Be(SectorStatus.Dumped);
            sector.IdCylinder.Should().Be(7);
            sector.IdHead.Should().Be(0);
            sector.Flags.Should().Be(FloppySectorFlags.NoSizeCode);
            sector.Length.Should().Be((uint)sectors[i].Size);

            floppy.Data.AsSpan((int)sector.Offset, sectors[i].Size)
                  .ToArray()
                  .Should()
                  .Equal(IbmDecoderTests.Data(sectors[i].Sector + 7 * 3, sectors[i].Size));
        }
    }

    /// <summary>The same track from its cells, as a bitstream image holds it</summary>
    [Test]
    public void Bitstream_gives_back_the_sectors_and_a_wrong_crc_is_reported()
    {
        (byte[] bits, uint length) = Track(3, [(0, 256, 0xC0), (1, 256, 0xC0), (2, 256, 0xC0)]);

        // A cell of the second sector's data flipped: its CRC fails, the others read right
        RecoverableField second = new Aed6200Decoder().Fields(bits, length)[1];
        long             cell   = second.DataCell + 100 * 16 + 1;

        bits[cell >> 3] ^= (byte)(0x80 >> (int)(cell & 7));

        BitstreamInfo info = new() { BitLength = length, NominalCellTime = 1_000_000UL, Encoding = FloppyEncoding.Mfm };

        new Aed6200Decoder().Decode(info, bits, [0], null, out FloppyTrackInfo track, out FloppySectorInfo[] found,
                                    out byte[] data)
                            .Should()
                            .Be(ErrorNumber.NoError);

        track.DataRateKbps.Should().Be(500);
        found.Select(static s => s.Status)
             .Should()
             .Equal(SectorStatus.Dumped, SectorStatus.Errored, SectorStatus.Dumped);
        found[1].Flags.Should().HaveFlag(FloppySectorFlags.DataCrcError);
        data.AsSpan((int)found[0].Offset, 256).ToArray().Should().Equal(IbmDecoderTests.Data(0 + 9, 256));
    }

    /// <summary>An IBM track is not read: the decoder has nothing to find in it</summary>
    [Test]
    public void IBM_track_holds_no_AED_sectors()
    {
        (byte[] bits, uint length, _) = IbmDecoderTests.Track(true, 100_000);

        new Aed6200Decoder().Fields(bits, length).Should().BeEmpty();
    }
}