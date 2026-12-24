// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : CenturionDecoderTests.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Aaru unit testing.
//
// --[ Description ] ----------------------------------------------------------
//
//     Tests the Centurion MFM decoder on synthetic tracks.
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

/// <summary>Centurion MFM tracks, written as the layout says, read back</summary>
[TestFixture]
[Category("Unit")]
public class CenturionDecoderTests
{
    const int SECTORS = 16;
    const int SIZE    = 400;

    /// <summary>A track of 16 sectors of 400 bytes, sector 9 with a wrong data CRC</summary>
    static (byte[] bits, uint length) Track(int cylinder)
    {
        IbmDecoderTests.TrackWriter writer = new(true);

        writer.Byte(0x00, 30);

        for(int sector = 0; sector < SECTORS; sector++)
        {
            writer.Byte(0x00, 16);

            // The sector mark: 50 with a missing clock, then A1 with IBM's
            writer.Raw(0x50, 0x85);
            writer.Raw(0xA1, 0x0A);

            byte[] id    = [(byte)cylinder, (byte)sector];
            ushort idCrc = FloppyCrc.Update(0, id);
            writer.Bytes(id);
            writer.Bytes([(byte)(idCrc >> 8), (byte)idCrc]);

            writer.Byte(0x00, 40);
            writer.Byte(0x01);
            writer.Byte(0x00);

            byte[] field = [SIZE >> 8, SIZE & 0xFF, ..IbmDecoderTests.Data(sector + cylinder, SIZE)];
            ushort crc   = FloppyCrc.Update(0, field);

            if(sector == 9) crc ^= 0x0101;

            writer.Bytes(field);
            writer.Bytes([(byte)(crc >> 8), (byte)crc]);
        }

        return writer.Finish(166_000);
    }

    [Test]
    public void Bitstream_gives_back_the_sectors()
    {
        (byte[] bits, uint length) = Track(30);

        BitstreamInfo info = new()
        {
            BitLength       = length,
            NominalCellTime = 1_000_000UL,
            Encoding        = FloppyEncoding.Mfm,
            Track           = 30,
            Head            = 1
        };

        new CenturionDecoder().Decode(info, bits, [0], null, out FloppyTrackInfo track,
                                      out FloppySectorInfo[] sectors, out byte[] data)
                              .Should()
                              .Be(ErrorNumber.NoError);

        track.DataRateKbps.Should().Be(500);
        sectors.Select(static s => (int)s.IdSector).Should().Equal(Enumerable.Range(0, SECTORS));

        for(int s = 0; s < SECTORS; s++)
        {
            sectors[s].IdCylinder.Should().Be(30);
            sectors[s].IdHead.Should().Be(1);
            sectors[s].Length.Should().Be(SIZE);
            sectors[s].Flags.Should().HaveFlag(FloppySectorFlags.NoSizeCode);
            sectors[s].Status.Should().Be(s == 9 ? SectorStatus.Errored : SectorStatus.Dumped);
            data.AsSpan((int)sectors[s].Offset, SIZE).ToArray().Should().Equal(IbmDecoderTests.Data(s + 30, SIZE));
        }
    }

    /// <summary>Through the flux, the recovery engine choosing the decoder among all of them</summary>
    [Test]
    public void Flux_is_recovered_by_the_centurion_decoder()
    {
        (byte[] bits, uint length) = Track(2);

        Revolution[] revolutions =
        [
            SyntheticFlux.Revolution(bits, length, 1000, 1),
            SyntheticFlux.Revolution(bits, length, 1000, 2)
        ];

        TrackRecoveryResult result = TrackRecovery.Recover(revolutions, FloppyDecoders.All(), new RecoveryOptions());

        result.Decoder.Should().BeOfType<CenturionDecoder>();

        FloppyTrack floppy = FloppyTrackBuilder.Build(result, 0, 2, 0, revolutions);

        floppy.Sectors.Should().HaveCount(SECTORS);

        foreach(FloppySectorInfo sector in floppy.Sectors.Where(static s => s.IdSector != 9))
        {
            sector.Status.Should().Be(SectorStatus.Dumped);
            sector.IdCylinder.Should().Be(2);

            floppy.Data.AsSpan((int)sector.Offset, SIZE)
                  .ToArray()
                  .Should()
                  .Equal(IbmDecoderTests.Data(sector.IdSector + 2, SIZE));
        }
    }

    /// <summary>An IBM MFM track is not read as Centurion, nor a Centurion one as IBM</summary>
    [Test]
    public void Ibm_and_centurion_tracks_are_not_confused()
    {
        (byte[] ibm, uint ibmLength, _) = IbmDecoderTests.Track(true, 100_000);
        (byte[] centurion, uint centurionLength) = Track(1);

        new CenturionDecoder().Fields(ibm, ibmLength).Should().BeEmpty();
        new IbmMfmDecoder().Fields(centurion, centurionLength).Should().BeEmpty();
    }
}