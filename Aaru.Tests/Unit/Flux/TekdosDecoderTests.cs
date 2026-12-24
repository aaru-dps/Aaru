// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : TekdosDecoderTests.cs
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
using System.Linq;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;
using Aaru.Flux;
using Aaru.Flux.Decoders;
using Aaru.Flux.Recovery;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Flux;

/// <summary>TEKDOS tracks: 32 hard sectors of 128 bytes, interleaved by 3, with a CRC-16</summary>
[TestFixture]
[Category("Unit")]
public class TekdosDecoderTests
{
    const int TRACK = 1;

    static byte[] Data(int sector) => Enumerable.Range(0, 128).Select(i => (byte)(i * 3 + sector * 17 + 5)).ToArray();

    /// <summary>The sector recorded at a place of the track: the sectors are 3 apart</summary>
    static int SectorAt(int place) => (place * 3 + 27) % 32;

    /// <summary>A track at 360 rpm, 5.2 ms sectors; the data of the sector at place 9 damaged after its CRC</summary>
    static (bool[] cells, uint[] holes) Track() =>
        HardSectorWriter.Track(false,
                               32,
                               2_600,
                               (w, place) =>
                               {
                                   int    sector = SectorAt(place);
                                   byte[] body   = [(byte)TRACK, (byte)sector, ..Data(sector)];
                                   ushort crc    = FloppyCrc.Update(0, body);

                                   if(place == 9) body[40] ^= 0x01;

                                   w.Zeros(15);
                                   w.Byte(0xFB);
                                   w.Bytes(body);
                                   w.Byte((byte)(crc >> 8));
                                   w.Byte((byte)crc);
                               });

    [Test]
    public void Decodes_sectors_in_their_interleave()
    {
        (bool[] cells, uint[] holes) = Track();

        BitstreamInfo info = new() { Track = TRACK, BitLength = (uint)cells.Length, NominalCellTime = 2_000_000 };

        new TekdosDecoder().Decode(info, HardSectorWriter.Pack(cells), [0, ..holes], null, out FloppyTrackInfo track,
                                   out FloppySectorInfo[] sectors, out byte[] data)
                           .Should()
                           .Be(ErrorNumber.NoError);

        track.Flags.Should().HaveFlag(FloppyTrackFlags.HardSectored);
        sectors.Select(static s => (int)s.IdSector).Should().Equal(Enumerable.Range(0, 32).Select(SectorAt));
        sectors.Should().OnlyContain(static s => s.IdCylinder == TRACK && s.Length == 128);

        for(int place = 0; place < 32; place++)
        {
            byte[] expected = Data(SectorAt(place));

            if(place == 9) expected[38] ^= 0x01;

            sectors[place].Status.Should().Be(place == 9 ? SectorStatus.Errored : SectorStatus.Dumped);
            data.AsSpan((int)sectors[place].Offset, 128).ToArray().Should().Equal(expected);
        }
    }

    [Test]
    public void Flux_with_jitter_is_recovered_by_the_engine()
    {
        (bool[] cells, uint[] holes) = Track();

        TrackRecoveryResult result =
            TrackRecovery.Recover([HardSectorWriter.Flux(cells, holes, 2000, 1),
                                   HardSectorWriter.Flux(cells, holes, 2000, 2),
                                   HardSectorWriter.Flux(cells, holes, 2000, 3)],
                                  [new IbmMfmDecoder(), new IbmFmDecoder(), new TekdosDecoder()],
                                  new RecoveryOptions());

        result.Decoder.Should().BeOfType<TekdosDecoder>();
        result.Fields.Should().HaveCount(31);
    }
}