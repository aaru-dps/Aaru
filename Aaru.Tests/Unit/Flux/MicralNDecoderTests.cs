// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : MicralNDecoderTests.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Aaru unit testing.
//
// --[ Description ] ----------------------------------------------------------
//
//     Tests the Micral N hard-sector decoder on synthetic tracks.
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

/// <summary>Micral N tracks: 32 hard sectors of 128 bytes, FM</summary>
[TestFixture]
[Category("Unit")]
public class MicralNDecoderTests
{
    const int TRACK = 21;

    static byte[] Data(int sector) => Enumerable.Range(0, 128).Select(i => (byte)(i * 9 + sector * 5 + 1)).ToArray();

    /// <summary>A track at 300 rpm in 2 µs cells, 6.25 ms sectors; sector 20's checksum wrong</summary>
    static (bool[] cells, uint[] holes) Track() =>
        HardSectorWriter.Track(false,
                               32,
                               3_125,
                               (w, s) =>
                               {
                                   byte sum = MicralNDecoder.Checksum(Data(s));

                                   w.Zeros(16);
                                   w.Byte(0xFF);
                                   w.Bytes([(byte)s, TRACK]);
                                   w.Bytes(Data(s));
                                   w.Byte(s == 20 ? (byte)(sum + 1) : sum);
                               });

    [Test]
    public void Checksum_carries_the_signed_overflow()
    {
        // 0x70 + 0x20 overflows into the sign: the carry is added; 0x80 + 0x80 does not overflow the sign that way
        MicralNDecoder.Checksum([0x70, 0x20]).Should().Be(0x91);
        MicralNDecoder.Checksum([0x80, 0x80]).Should().Be(0x01);
        MicralNDecoder.Checksum([0x01, 0x02]).Should().Be(0x03);
    }

    [Test]
    public void Decodes_the_sectors()
    {
        (bool[] cells, uint[] holes) = Track();

        BitstreamInfo info = new() { Track = TRACK, BitLength = (uint)cells.Length, NominalCellTime = 2_000_000 };

        new MicralNDecoder().Decode(info, HardSectorWriter.Pack(cells), [0, ..holes], null,
                                    out FloppyTrackInfo track, out FloppySectorInfo[] sectors, out byte[] data)
                            .Should()
                            .Be(ErrorNumber.NoError);

        track.Flags.Should().HaveFlag(FloppyTrackFlags.HardSectored);
        sectors.Select(static s => (int)s.IdSector).Should().Equal(Enumerable.Range(0, 32));

        for(int s = 0; s < 32; s++)
        {
            sectors[s].IdCylinder.Should().Be(TRACK);
            sectors[s].Status.Should().Be(s == 20 ? SectorStatus.Errored : SectorStatus.Dumped);
            data.AsSpan((int)sectors[s].Offset, 128).ToArray().Should().Equal(Data(s));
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

        result.Decoder.Should().BeOfType<MicralNDecoder>();

        FloppyTrack floppy = FloppyTrackBuilder.Build(result, 0, TRACK, 0, revolutions);

        floppy.Sectors.Should().HaveCount(32);
        floppy.Sectors.Count(static s => s.Status == SectorStatus.Dumped).Should().Be(31);
    }
}