// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : QuickDiskMo5DecoderTests.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Aaru unit testing.
//
// --[ Description ] ----------------------------------------------------------
//
//     Tests the Thomson MO5 Quick Disk decoder on synthetic tracks.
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

/// <summary>Thomson MO5 Quick Disk tracks, written as the layout says, read back</summary>
[TestFixture]
[Category("Unit")]
public class QuickDiskMo5DecoderTests
{
    const int SECTORS = 40;

    /// <summary>Sectors 1 to 40, sector 17 with a wrong checksum</summary>
    static (byte[] bits, uint length) Track()
    {
        IbmDecoderTests.TrackWriter writer = new(true);

        writer.Byte(0x00, 50);

        for(int sector = 1; sector <= SECTORS; sector++)
        {
            writer.Byte(0x00, 10);
            writer.Byte(0x16, 10);
            writer.Bytes([0xA5, (byte)(sector >> 8), (byte)sector]);
            writer.Byte(0x00, 8);
            writer.Byte(0x16, 10);

            byte[] data = IbmDecoderTests.Data(sector, 128);
            int    sum  = 0x5A + data.Sum(static b => b);

            if(sector == 17) sum++;

            writer.Byte(0x5A);
            writer.Bytes(data);
            writer.Byte((byte)sum);
        }

        return writer.Finish(writer.Position + 800);
    }

    [Test]
    public void Bitstream_gives_back_the_sectors()
    {
        (byte[] bits, uint length) = Track();

        BitstreamInfo info = new()
        {
            BitLength       = length,
            NominalCellTime = 4_920_000UL,
            Encoding        = FloppyEncoding.Mfm
        };

        new QuickDiskMo5Decoder().Decode(info, bits, [0], null, out FloppyTrackInfo track,
                                         out FloppySectorInfo[] sectors, out byte[] data)
                                 .Should()
                                 .Be(ErrorNumber.NoError);

        track.Encoding.Should().Be(FloppyEncoding.Mfm);
        sectors.Select(static s => (int)s.IdSector).Should().Equal(Enumerable.Range(1, SECTORS));

        for(int s = 0; s < SECTORS; s++)
        {
            sectors[s].Length.Should().Be(128);
            sectors[s].Status.Should().Be(s == 16 ? SectorStatus.Errored : SectorStatus.Dumped);
            data.AsSpan((int)sectors[s].Offset, 128).ToArray().Should().Equal(IbmDecoderTests.Data(s + 1, 128));
        }
    }

    /// <summary>Through the flux, the recovery engine choosing the decoder among all of them</summary>
    [Test]
    public void Flux_is_recovered_by_the_quick_disk_decoder()
    {
        (byte[] bits, uint length) = Track();

        Revolution[] revolutions =
        [
            SyntheticFlux.Revolution(bits, length, 4920, 1),
            SyntheticFlux.Revolution(bits, length, 4920, 2)
        ];

        TrackRecoveryResult result = TrackRecovery.Recover(revolutions, FloppyDecoders.All(), new RecoveryOptions());

        result.Decoder.Should().BeOfType<QuickDiskMo5Decoder>();

        FloppyTrack floppy = FloppyTrackBuilder.Build(result, 0, 0, 0, revolutions);

        floppy.Sectors.Should().HaveCount(SECTORS);

        foreach(FloppySectorInfo sector in floppy.Sectors.Where(static s => s.IdSector != 17))
        {
            sector.Status.Should().Be(SectorStatus.Dumped);

            floppy.Data.AsSpan((int)sector.Offset, 128)
                  .ToArray()
                  .Should()
                  .Equal(IbmDecoderTests.Data(sector.IdSector, 128));
        }
    }

    /// <summary>An IBM MFM track holds no Quick Disk sectors</summary>
    [Test]
    public void Ibm_tracks_are_not_read()
    {
        (byte[] ibm, uint ibmLength, _) = IbmDecoderTests.Track(true, 100_000);

        new QuickDiskMo5Decoder().Fields(ibm, ibmLength).Should().BeEmpty();
    }
}