// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : TycomDecoderTests.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Aaru unit testing.
//
// --[ Description ] ----------------------------------------------------------
//
//     Tests the Tycom FM decoder on synthetic tracks.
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

/// <summary>Tycom FM tracks, written as the layout says, read back</summary>
[TestFixture]
[Category("Unit")]
public class TycomDecoderTests
{
    /// <summary>A track of 26 sectors of 128 bytes, sector 7 deleted (F8), sector 11 with a wrong data CRC</summary>
    internal static (byte[] bits, uint length) Track(int cylinder)
    {
        IbmDecoderTests.TrackWriter writer = new(false);

        writer.Byte(0xFF, 40);

        for(int sector = 1; sector <= 26; sector++)
        {
            writer.Byte(0xFF, 11);
            writer.Byte(0x00, 6);

            byte[] id = [(byte)cylinder, (byte)sector];
            writer.Mark(0xFE);
            writer.Bytes(id);
            ushort idCrc = writer.Crc(0xFE, id);
            writer.Bytes([(byte)(idCrc >> 8), (byte)idCrc]);

            writer.Byte(0xFF, 11);
            writer.Byte(0x00, 6);

            byte   mark = sector == 7 ? (byte)0xF8 : (byte)0xFB;
            byte[] data = IbmDecoderTests.Data(sector + cylinder, 128);
            writer.Mark(mark);
            writer.Bytes(data);
            ushort crc = writer.Crc(mark, data);

            if(sector == 11) crc ^= 0x0110;

            writer.Bytes([(byte)(crc >> 8), (byte)crc]);
        }

        return writer.Finish(100_000);
    }

    [Test]
    public void Bitstream_gives_back_the_sectors()
    {
        (byte[] bits, uint length) = Track(12);

        BitstreamInfo info = new()
        {
            BitLength       = length,
            NominalCellTime = 2_000_000UL,
            Encoding        = FloppyEncoding.Fm
        };

        new TycomDecoder().Decode(info, bits, [0], null, out FloppyTrackInfo track, out FloppySectorInfo[] sectors,
                                  out byte[] data)
                          .Should()
                          .Be(ErrorNumber.NoError);

        track.Encoding.Should().Be(FloppyEncoding.Fm);
        sectors.Select(static s => (int)s.IdSector).Should().Equal(Enumerable.Range(1, 26));

        for(int s = 0; s < 26; s++)
        {
            sectors[s].IdCylinder.Should().Be(12);
            sectors[s].Length.Should().Be(128);
            sectors[s].Flags.Should().HaveFlag(FloppySectorFlags.NoSizeCode);
            sectors[s].Status.Should().Be(s == 10 ? SectorStatus.Errored : SectorStatus.Dumped);
            data.AsSpan((int)sectors[s].Offset, 128).ToArray().Should().Equal(IbmDecoderTests.Data(s + 1 + 12, 128));
        }

        sectors[6].Flags.Should().HaveFlag(FloppySectorFlags.DeletedMark);
    }

    /// <summary>Through the flux, the recovery engine choosing the decoder among all of them</summary>
    [Test]
    public void Flux_is_recovered_by_the_tycom_decoder()
    {
        (byte[] bits, uint length) = Track(3);

        Revolution[] revolutions =
        [
            SyntheticFlux.Revolution(bits, length, 4000, 1),
            SyntheticFlux.Revolution(bits, length, 4000, 2)
        ];

        TrackRecoveryResult result = TrackRecovery.Recover(revolutions, FloppyDecoders.All(), new RecoveryOptions());

        result.Decoder.Should().BeOfType<TycomDecoder>();

        FloppyTrack floppy = FloppyTrackBuilder.Build(result, 0, 3, 0, revolutions);

        floppy.Info.Encoding.Should().Be(FloppyEncoding.Fm);
        floppy.Sectors.Should().HaveCount(26);

        foreach(FloppySectorInfo sector in floppy.Sectors.Where(static s => s.IdSector != 11))
        {
            sector.Status.Should().Be(SectorStatus.Dumped);

            floppy.Data.AsSpan((int)sector.Offset, 128)
                  .ToArray()
                  .Should()
                  .Equal(IbmDecoderTests.Data(sector.IdSector + 3, 128));
        }
    }

    /// <summary>An IBM FM track is not read as Tycom, nor a Tycom one as IBM</summary>
    [Test]
    public void Ibm_and_tycom_tracks_are_not_confused()
    {
        (byte[] ibm, uint ibmLength, _) = IbmDecoderTests.Track(false, 100_000);
        (byte[] tycom, uint tycomLength) = Track(1);

        new TycomDecoder().Fields(ibm, ibmLength).Should().BeEmpty();
        new IbmFmDecoder().Fields(tycom, tycomLength).Should().BeEmpty();
    }
}