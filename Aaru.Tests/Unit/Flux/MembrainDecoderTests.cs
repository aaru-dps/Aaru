// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : MembrainDecoderTests.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Aaru unit testing.
//
// --[ Description ] ----------------------------------------------------------
//
//     Tests the Membrain MFM decoder on synthetic tracks.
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

/// <summary>Membrain MFM tracks, written as the layout says, read back</summary>
[TestFixture]
[Category("Unit")]
public class MembrainDecoderTests
{
    /// <summary>A track of 9 sectors of 512 bytes, sector 5 with a wrong data CRC</summary>
    static (byte[] bits, uint length) Track(int cylinder, int head)
    {
        IbmDecoderTests.TrackWriter writer = new(true);

        writer.Byte(0x4E, 40);

        for(int sector = 0; sector < 9; sector++)
        {
            writer.Byte(0x4E, 20);
            writer.Byte(0x00, 12);

            byte[] id = [(byte)(cylinder >> 3 | 0xE0), (byte)((cylinder & 7) << 5 | head << 4 | sector)];
            writer.Raw(0xA1, 0x0A);
            writer.Byte(0xFE);
            writer.Bytes(id);
            ushort idCrc = MembrainDecoder.Crc(MembrainDecoder.Crc(0, [0xA1, 0xFE]), id);
            writer.Bytes([(byte)(idCrc >> 8), (byte)idCrc]);

            writer.Byte(0x4E, 22);
            writer.Byte(0x00, 12);

            byte[] data = IbmDecoderTests.Data(sector + cylinder, 512);
            writer.Raw(0xA1, 0x0A);
            writer.Byte(0xF8);
            writer.Bytes(data);
            ushort crc = MembrainDecoder.Crc(MembrainDecoder.Crc(0, [0xA1, 0xF8]), data);

            if(sector == 5) crc ^= 0x0101;

            writer.Bytes([(byte)(crc >> 8), (byte)crc]);
        }

        return writer.Finish(100_000);
    }

    [Test]
    public void Bitstream_gives_back_the_sectors()
    {
        (byte[] bits, uint length) = Track(41, 1);

        BitstreamInfo info = new()
        {
            BitLength       = length,
            NominalCellTime = 2_000_000UL,
            Encoding        = FloppyEncoding.Mfm
        };

        new MembrainDecoder().Decode(info, bits, [0], null, out FloppyTrackInfo track,
                                     out FloppySectorInfo[] sectors, out byte[] data)
                             .Should()
                             .Be(ErrorNumber.NoError);

        track.Encoding.Should().Be(FloppyEncoding.Mfm);
        track.DataRateKbps.Should().Be(250);
        sectors.Select(static s => (int)s.IdSector).Should().Equal(Enumerable.Range(0, 9));

        for(int s = 0; s < 9; s++)
        {
            sectors[s].IdCylinder.Should().Be(41);
            sectors[s].IdHead.Should().Be(1);
            sectors[s].IdSizeCode.Should().Be(2);
            sectors[s].Length.Should().Be(512);
            sectors[s].Flags.HasFlag(FloppySectorFlags.DeletedMark).Should().BeFalse();
            sectors[s].Status.Should().Be(s == 5 ? SectorStatus.Errored : SectorStatus.Dumped);
            data.AsSpan((int)sectors[s].Offset, 512).ToArray().Should().Equal(IbmDecoderTests.Data(s + 41, 512));
        }
    }

    /// <summary>Through the flux, the recovery engine choosing the decoder among all of them</summary>
    [Test]
    public void Flux_is_recovered_by_the_membrain_decoder()
    {
        (byte[] bits, uint length) = Track(7, 0);

        Revolution[] revolutions =
        [
            SyntheticFlux.Revolution(bits, length, 2000, 1),
            SyntheticFlux.Revolution(bits, length, 2000, 2)
        ];

        TrackRecoveryResult result = TrackRecovery.Recover(revolutions, FloppyDecoders.All(), new RecoveryOptions());

        result.Decoder.Should().BeOfType<MembrainDecoder>();

        FloppyTrack floppy = FloppyTrackBuilder.Build(result, 0, 7, 0, revolutions);

        floppy.Info.Encoding.Should().Be(FloppyEncoding.Mfm);
        floppy.Sectors.Should().HaveCount(9);

        for(int i = 0; i < 9; i++)
        {
            FloppySectorInfo sector = floppy.Sectors[i];

            if(sector.IdSector == 5) continue;

            sector.Status.Should().Be(SectorStatus.Dumped);
            floppy.Tags[(uint)i][SectorTagType.FloppyDataMark].Should().Equal(0xA1, 0xF8);

            floppy.Data.AsSpan((int)sector.Offset, 512)
                  .ToArray()
                  .Should()
                  .Equal(IbmDecoderTests.Data(sector.IdSector + 7, 512));
        }
    }

    /// <summary>An IBM MFM track is not read as Membrain, nor a Membrain one as IBM</summary>
    [Test]
    public void Ibm_and_membrain_tracks_are_not_confused()
    {
        (byte[] ibm, uint ibmLength, _) = IbmDecoderTests.Track(true, 100_000);
        (byte[] membrain, uint membrainLength) = Track(1, 0);

        new MembrainDecoder().Fields(ibm, ibmLength).Should().BeEmpty();
        new IbmMfmDecoder().Fields(membrain, membrainLength).Should().BeEmpty();
    }
}