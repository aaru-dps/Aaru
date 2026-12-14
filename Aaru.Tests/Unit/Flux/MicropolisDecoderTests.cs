// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : MicropolisDecoderTests.cs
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

/// <summary>Micropolis tracks: 16 hard sectors of 266 bytes with a header and a sum with carry</summary>
[TestFixture]
[Category("Unit")]
public class MicropolisDecoderTests
{
    const int TRACK = 21;

    /// <summary>266 bytes: 10 free ones, then 256 of data</summary>
    static byte[] Data(int sector) =>
        [..Enumerable.Repeat((byte)0, 10), ..Enumerable.Range(0, 256).Select(i => (byte)(i * 5 + sector * 11 + 3))];

    /// <summary>Sum of the bytes with carry: each byte plus the carry of the add before</summary>
    static byte Sum(byte[] bytes)
    {
        int sum = 0;

        foreach(byte b in bytes) sum = (sum & 0xFF) + b + (sum >> 8);

        return (byte)sum;
    }

    /// <summary>A track at 300 rpm, with 12.5 ms sectors; sector 4's data damaged after the checksum was made</summary>
    static (bool[] cells, uint[] holes) Track(bool vectorEcc = false) =>
        HardSectorWriter.Track(true,
                               16,
                               6_250,
                               (w, s) =>
                               {
                                   byte[] body = [(byte)TRACK, (byte)s, ..Data(s)];
                                   byte   sum  = Sum(body);

                                   if(s == 4) body[100] ^= 0x20;

                                   w.Zeros(39);
                                   w.Byte(0xFF);
                                   w.Bytes(body);
                                   w.Byte(sum);

                                   // The Vector Graphic controller's ECC and its validity byte
                                   if(vectorEcc)
                                   {
                                       w.Bytes([0x12, 0x34, 0x56, 0x78]);
                                       w.Byte(0xAA);
                                   }
                               });

    static BitstreamInfo Info(int length) => new()
    {
        Track           = TRACK,
        BitLength       = (uint)length,
        NominalCellTime = 2_000_000
    };

    [TestCase(false)]
    [TestCase(true)]
    public void Decodes_sectors_with_their_header(bool vectorEcc)
    {
        (bool[] cells, uint[] holes) = Track(vectorEcc);

        new MicropolisDecoder().Decode(Info(cells.Length), HardSectorWriter.Pack(cells), [0, ..holes], null,
                                       out FloppyTrackInfo track, out FloppySectorInfo[] sectors, out byte[] data)
                               .Should()
                               .Be(ErrorNumber.NoError);

        track.Flags.Should().HaveFlag(FloppyTrackFlags.HardSectored);
        track.DataRateKbps.Should().Be(250);
        sectors.Select(static s => (int)s.IdSector).Should().Equal(Enumerable.Range(0, 16));
        sectors.Should().OnlyContain(static s => s.IdCylinder == TRACK && s.Length == 266);

        for(int s = 0; s < 16; s++)
        {
            byte[] expected = Data(s);

            if(s == 4) expected[98] ^= 0x20;

            sectors[s].Status.Should().Be(s == 4 ? SectorStatus.Errored : SectorStatus.Dumped);
            data.AsSpan((int)sectors[s].Offset, 266).ToArray().Should().Equal(expected);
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
                                  [new IbmMfmDecoder(), new IbmFmDecoder(), new MicropolisDecoder()],
                                  new RecoveryOptions());

        result.Decoder.Should().BeOfType<MicropolisDecoder>();
        result.Fields.Should().HaveCount(15);
    }
}