// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : NorthStarDecoderTests.cs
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

/// <summary>North Star tracks: ten hard sectors with no address, told by the holes, FM and MFM</summary>
[TestFixture]
[Category("Unit")]
public class NorthStarDecoderTests
{
    static byte[] Data(int sector, int size) =>
        Enumerable.Range(0, size).Select(i => (byte)(i * 7 + sector * 13 + 1)).ToArray();

    /// <summary>The check character: each byte exclusive ORed into it, the result rotated left</summary>
    static byte Check(byte[] data)
    {
        int check = 0;

        foreach(byte b in data)
        {
            check ^= b;
            check =  (check << 1 | check >> 7) & 0xFF;
        }

        return (byte)check;
    }

    /// <summary>A track, 20 ms sectors at 300 rpm; sector 7's data damaged after its check was made</summary>
    static (bool[] cells, uint[] holes) Track(bool mfm)
    {
        int size = mfm ? 512 : 256;

        return HardSectorWriter.Track(mfm,
                                      10,
                                      mfm ? 10_000 : 5_000,
                                      (w, s) =>
                                      {
                                          byte[] data  = Data(s, size);
                                          byte   check = Check(data);

                                          if(s == 7) data[5] ^= 0x04;

                                          w.Zeros(mfm ? 31 : 15);
                                          w.Byte(0xFB);

                                          if(mfm) w.Byte(0xFB);

                                          w.Bytes(data);
                                          w.Byte(check);
                                      });
    }

    static BitstreamInfo Info(bool mfm, int length) => new()
    {
        Track           = 3,
        Head            = 0,
        BitLength       = (uint)length,
        NominalCellTime = mfm ? 2_000_000UL : 4_000_000UL
    };

    [TestCase(false)]
    [TestCase(true)]
    public void Decodes_every_sector_numbered_by_its_hole(bool mfm)
    {
        (bool[] cells, uint[] holes) = Track(mfm);
        HardSectorDecoder decoder = mfm ? new NorthStarMfmDecoder() : new NorthStarFmDecoder();

        ErrorNumber errno = decoder.Decode(Info(mfm, cells.Length), HardSectorWriter.Pack(cells), [0, ..holes], null,
                                           out FloppyTrackInfo track, out FloppySectorInfo[] sectors,
                                           out byte[] data);

        errno.Should().Be(ErrorNumber.NoError);
        track.Flags.Should().HaveFlag(FloppyTrackFlags.HardSectored);
        track.Encoding.Should().Be(mfm ? FloppyEncoding.Mfm : FloppyEncoding.Fm);
        track.DataRateKbps.Should().Be(mfm ? (ushort)250 : (ushort)125);
        sectors.Select(static s => (int)s.IdSector).Should().Equal(Enumerable.Range(0, 10));
        sectors.Should().OnlyContain(static s => s.IdCylinder == 3);

        int size = mfm ? 512 : 256;

        for(int s = 0; s < 10; s++)
        {
            sectors[s].Length.Should().Be((uint)size);
            sectors[s].Status.Should().Be(s == 7 ? SectorStatus.Errored : SectorStatus.Dumped);

            byte[] expected = Data(s, size);

            if(s == 7) expected[5] ^= 0x04;

            data.AsSpan((int)sectors[s].Offset, size).ToArray().Should().Equal(expected);
        }

        sectors[7].Flags.Should().HaveFlag(FloppySectorFlags.DataCrcError);
    }

    [Test]
    public void Without_the_holes_only_the_sectors_that_check_are_read()
    {
        (bool[] cells, _) = Track(false);

        new NorthStarFmDecoder().Decode(Info(false, cells.Length), HardSectorWriter.Pack(cells), [0], null,
                                        out FloppyTrackInfo track, out FloppySectorInfo[] sectors, out _)
                                .Should()
                                .Be(ErrorNumber.NoError);

        track.Flags.Should().NotHaveFlag(FloppyTrackFlags.HardSectored);
        sectors.Should().HaveCount(9);
        sectors.Should().OnlyContain(static s => s.Status == SectorStatus.Dumped);
    }

    [Test]
    public void A_track_none_of_whose_sectors_check_is_not_north_star()
    {
        (bool[] cells, uint[] holes) =
            HardSectorWriter.Track(false,
                                   10,
                                   5_000,
                                   (w, s) =>
                                   {
                                       w.Zeros(15);
                                       w.Byte(0xFB);
                                       w.Bytes(Data(s, 256));
                                       w.Byte((byte)(Check(Data(s, 256)) ^ 0x01));
                                   });

        new NorthStarFmDecoder().Fields(HardSectorWriter.Pack(cells), (uint)cells.Length, 0, holes)
                                .Should()
                                .BeEmpty();
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Flux_with_jitter_is_recovered_by_the_engine(bool mfm)
    {
        (bool[] cells, uint[] holes) = Track(mfm);
        double cellTime = mfm ? 2000 : 4000;

        IRecoverableDecoder[] decoders = [new IbmMfmDecoder(), new IbmFmDecoder(), new NorthStarFmDecoder(),
                                          new NorthStarMfmDecoder()];

        TrackRecoveryResult result =
            TrackRecovery.Recover([HardSectorWriter.Flux(cells, holes, cellTime, 1),
                                   HardSectorWriter.Flux(cells, holes, cellTime, 2),
                                   HardSectorWriter.Flux(cells, holes, cellTime, 3)], decoders, new RecoveryOptions());

        result.Decoder.Should().BeOfType(mfm ? typeof(NorthStarMfmDecoder) : typeof(NorthStarFmDecoder));
        result.Fields.Should().HaveCount(9);

        FloppyTrack floppy = FloppyTrackBuilder.Build(result, 1, 12, 0,
                                                      [HardSectorWriter.Flux(cells, holes, cellTime, 1)]);

        floppy.Info.Flags.Should().HaveFlag(FloppyTrackFlags.HardSectored);
        floppy.Sectors.Select(static s => (int)s.IdSector).Should().Equal(Enumerable.Range(0, 10));
        floppy.Sectors.Should().OnlyContain(static s => s.IdCylinder == 12 && s.IdHead == 1);
    }
}