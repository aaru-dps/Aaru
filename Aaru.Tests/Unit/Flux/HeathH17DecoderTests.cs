// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : HeathH17DecoderTests.cs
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

/// <summary>Heath H-17 tracks: ten hard sectors, a header and a data field each, FM</summary>
[TestFixture]
[Category("Unit")]
public class HeathH17DecoderTests
{
    const int TRACK = 12;
    const int VOLUME = 5;

    static byte[] Data(int sector) => Enumerable.Range(0, 256).Select(i => (byte)(i * 11 + sector * 3 + 7)).ToArray();

    static byte Check(byte[] bytes)
    {
        int check = 0;

        foreach(byte b in bytes)
        {
            check ^= b;
            check =  (check << 1 | check >> 7) & 0xFF;
        }

        return (byte)check;
    }

    /// <summary>A track at 300 rpm, 20 ms sectors; sector 3's header damaged after its check was made</summary>
    static (bool[] cells, uint[] holes) Track() =>
        HardSectorWriter.Track(false,
                               10,
                               5_000,
                               (w, s) =>
                               {
                                   byte[] header = [(byte)VOLUME, (byte)TRACK, (byte)s];
                                   byte   hsum   = Check(header);

                                   if(s == 3) header[2] ^= 0x08;

                                   w.Zeros(8);
                                   w.Byte(0xFD);
                                   w.Bytes(header);
                                   w.Byte(hsum);
                                   w.Zeros(20);
                                   w.Byte(0xFD);
                                   w.Bytes(Data(s));
                                   w.Byte(Check(Data(s)));
                               });

    [Test]
    public void Decodes_headers_and_data()
    {
        (bool[] cells, uint[] holes) = Track();

        BitstreamInfo info = new() { Track = 7, BitLength = (uint)cells.Length, NominalCellTime = 4_000_000 };

        new HeathH17Decoder().Decode(info, HardSectorWriter.Pack(cells), [0, ..holes], null, out FloppyTrackInfo track,
                                     out FloppySectorInfo[] sectors, out byte[] data)
                             .Should()
                             .Be(ErrorNumber.NoError);

        track.Flags.Should().HaveFlag(FloppyTrackFlags.HardSectored);
        sectors.Should().HaveCount(10);
        sectors.Select(static s => (int)s.IdSector).Should().Equal(Enumerable.Range(0, 10));

        for(int s = 0; s < 10; s++)
        {
            // A header that does not check gives the sector the number of its hole, and the data is not trusted
            sectors[s].IdCylinder.Should().Be(s == 3 ? (ushort)7 : (ushort)TRACK);
            sectors[s].Status.Should().Be(s == 3 ? SectorStatus.Errored : SectorStatus.Dumped);
            data.AsSpan((int)sectors[s].Offset, 256).ToArray().Should().Equal(Data(s));
        }
    }

    [Test]
    public void Flux_with_jitter_is_recovered_by_the_engine()
    {
        (bool[] cells, uint[] holes) = Track();

        TrackRecoveryResult result =
            TrackRecovery.Recover([HardSectorWriter.Flux(cells, holes, 4000, 1),
                                   HardSectorWriter.Flux(cells, holes, 4000, 2),
                                   HardSectorWriter.Flux(cells, holes, 4000, 3)],
                                  [new IbmMfmDecoder(), new IbmFmDecoder(), new HeathH17Decoder()],
                                  new RecoveryOptions());

        result.Decoder.Should().BeOfType<HeathH17Decoder>();
        result.Fields.Should().HaveCount(9);
    }
}