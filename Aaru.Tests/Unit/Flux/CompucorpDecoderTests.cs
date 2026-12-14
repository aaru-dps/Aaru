// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : CompucorpDecoderTests.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Aaru unit testing.
//
// --[ Description ] ----------------------------------------------------------
//
//     Tests the Compucorp hard-sector decoder on synthetic tracks.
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

using System;
using System.Linq;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;
using Aaru.Flux;
using Aaru.Flux.Decoders;
using Aaru.Flux.Recovery;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Flux;

/// <summary>
///     Compucorp tracks: 16 hard sectors, a header and a data block each, MFM, bytes least significant bit first
/// </summary>
[TestFixture]
[Category("Unit")]
public class CompucorpDecoderTests
{
    const int TRACK = 33;

    static readonly byte[] _diskId = [0x07, 0x2F, 0x67];

    static byte[] Data(int sector) => Enumerable.Range(0, 256).Select(i => (byte)(i * 5 + sector * 17 + 3)).ToArray();

    /// <summary>Bytes with their CRC, low byte first, least significant bit first each</summary>
    static void Block(HardSectorWriter writer, byte[] bytes, bool spoil = false)
    {
        ushort crc = CompucorpDecoder.Crc(bytes);

        if(spoil) crc ^= 0x0100;

        writer.Byte(0xA5);

        foreach(byte b in (byte[])[..bytes, (byte)crc, (byte)(crc >> 8)]) writer.Byte(HpM2fmDecoder.Reverse(b));
    }

    /// <summary>A track at 300 rpm, 12.5 ms sectors, a splice after every header; sector 5's data spoiled</summary>
    static (bool[] cells, uint[] holes) Track() =>
        HardSectorWriter.Track(true,
                               16,
                               6_250,
                               (w, s) =>
                               {
                                   w.Zeros(30);
                                   Block(w, [TRACK, (byte)s, .._diskId]);
                                   w.Zeros(7);
                                   w.Byte(0x10);
                                   w.Zeros(20);
                                   Block(w, Data(s), s == 5);
                               });

    [Test]
    public void Crc_is_the_sio_crc_16()
    {
        // A header of the corpus's Compucorp boot disk, track 1 sector 6, with the CRC it was read with
        CompucorpDecoder.Crc([0x01, 0x06, 0x07, 0x2F, 0x67, 0xD1, 0x53]).Should().Be(0);
    }

    [Test]
    public void Decodes_headers_and_data()
    {
        (bool[] cells, uint[] holes) = Track();

        BitstreamInfo info = new() { Track = TRACK, BitLength = (uint)cells.Length, NominalCellTime = 2_000_000 };

        new CompucorpDecoder().Decode(info, HardSectorWriter.Pack(cells), [0, ..holes], null,
                                      out FloppyTrackInfo track, out FloppySectorInfo[] sectors, out byte[] data)
                              .Should()
                              .Be(ErrorNumber.NoError);

        track.Flags.Should().HaveFlag(FloppyTrackFlags.HardSectored);
        track.DataRateKbps.Should().Be(250);
        sectors.Select(static s => (int)s.IdSector).Should().Equal(Enumerable.Range(0, 16));

        for(int s = 0; s < 16; s++)
        {
            sectors[s].IdCylinder.Should().Be(TRACK);
            sectors[s].Length.Should().Be(256);
            sectors[s].Status.Should().Be(s == 5 ? SectorStatus.Errored : SectorStatus.Dumped);
            data.AsSpan((int)sectors[s].Offset, 256).ToArray().Should().Equal(Data(s));
        }
    }

    [Test]
    public void Flux_with_jitter_is_recovered_by_the_engine()
    {
        (bool[] cells, uint[] holes) = Track();

        Revolution[] revolutions =
        [
            HardSectorWriter.Flux(cells, holes, 2000, 1),
            HardSectorWriter.Flux(cells, holes, 2000, 2),
            HardSectorWriter.Flux(cells, holes, 2000, 3)
        ];

        TrackRecoveryResult result = TrackRecovery.Recover(revolutions, FloppyDecoders.All(), new RecoveryOptions());

        result.Decoder.Should().BeOfType<CompucorpDecoder>();

        FloppyTrack floppy = FloppyTrackBuilder.Build(result, 0, TRACK, 0, revolutions);

        floppy.Info.Flags.Should().HaveFlag(FloppyTrackFlags.HardSectored);
        floppy.Sectors.Should().HaveCount(16);
        floppy.Sectors.Count(static s => s.Status == SectorStatus.Dumped).Should().Be(15);
    }
}