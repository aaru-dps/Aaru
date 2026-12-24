// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : VictorGcrDecoderTests.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Flux decoding.
//
// --[ Description ] ----------------------------------------------------------
//
//     Victor 9000 GCR decoder tests on synthetic tracks.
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

/// <summary>Victor 9000 tracks: 512-byte sectors, 16-bit sums, the speed zones, a sector across the index</summary>
[TestFixture]
[Category("Unit")]
public class VictorGcrDecoderTests
{
    internal static byte[] Data(int track, int sector) =>
        Enumerable.Range(0, 512).Select(i => (byte)(i * 3 + sector * 17 + track)).ToArray();

    /// <summary>
    ///     A track the way the drive writes it: sync, the header block, a gap, sync, the data block, a gap. Sector 4's
    ///     data is damaged after its sum was made; the track is rotated so the last sector runs across the index.
    /// </summary>
    internal static List<bool> Cells(int track, int sectors, int length, int head = 0)
    {
        List<bool> cells = [];

        for(int s = 0; s < sectors; s++)
        {
            GcrTracks.Ones(cells, 120);

            byte trackByte = (byte)(track | head << 7);
            GcrTracks.Bytes(cells, [0x07, trackByte, (byte)s, (byte)(trackByte + s)]);
            GcrTracks.Gap(cells, 40);
            GcrTracks.Ones(cells, 50);

            byte[] data = Data(track, s);
            ushort sum  = (ushort)data.Sum(static b => b);

            if(s == 4) data[300] ^= 0x20;

            GcrTracks.Bytes(cells, [0x08, ..data, (byte)sum, (byte)(sum >> 8)]);
            GcrTracks.Gap(cells, 60);
        }

        GcrTracks.PadTo(cells, length);

        return GcrTracks.Rotate(cells, 4000);
    }

    [Test]
    public void Decodes_every_sector_with_its_address()
    {
        List<bool> cells = Cells(7, 18, 110_000);

        BitstreamInfo info = new()
        {
            BitLength       = (uint)cells.Count,
            NominalCellTime = 1_517_000UL,
            Encoding        = FloppyEncoding.VictorGcr
        };

        new VictorGcrDecoder().Decode(info, GcrTracks.Pack(cells), [0], null, out FloppyTrackInfo track,
                                      out FloppySectorInfo[] sectors, out byte[] data)
                              .Should()
                              .Be(ErrorNumber.NoError);

        track.Encoding.Should().Be(FloppyEncoding.VictorGcr);
        sectors.Should().HaveCount(18);

        foreach(FloppySectorInfo sector in sectors)
        {
            sector.IdCylinder.Should().Be(7);
            sector.Length.Should().Be(512);

            if(sector.IdSector == 4)
            {
                sector.Status.Should().Be(SectorStatus.Errored);

                continue;
            }

            sector.Status.Should().Be(SectorStatus.Dumped, $"sector {sector.IdSector}");
            data.AsSpan((int)sector.Offset, 512).ToArray().Should().Equal(Data(7, sector.IdSector));
        }
    }

    [Test]
    public void The_head_is_bit_7_of_the_track_byte()
    {
        List<bool> cells = Cells(33, 13, 110_000, 1);

        RecoverableField[] fields = new VictorGcrDecoder().Fields(GcrTracks.Pack(cells), (uint)cells.Count);

        fields.Should().HaveCount(13);
        fields.Select(static f => f.Key.Split('#')[0].Split('/')[1]).Distinct().Should().Equal("1");
    }

    /// <summary>The drive changes speed with the zone, so the cell time of a track differs</summary>
    [TestCase(1517.0, 3, 19)]
    [TestCase(1792.0, 31, 16)]
    [TestCase(2390.0, 75, 12)]
    public void Recovers_each_zone_from_flux(double cellTime, int track, int sectors)
    {
        List<bool> cells = Cells(track, sectors, (int)(167_000_000 / cellTime));

        TrackRecoveryResult result =
            TrackRecovery.Recover([GcrTracks.Flux(cells, cellTime, 3), GcrTracks.Flux(cells, cellTime, 4)],
                                  FloppyDecoders.All(), new RecoveryOptions());

        result.Decoder.Should().BeOfType<VictorGcrDecoder>();

        FloppyTrack floppy =
            FloppyTrackBuilder.Build(result, 0, (ushort)track, 0, [GcrTracks.Flux(cells, cellTime, 3)]);

        floppy.Info.Encoding.Should().Be(FloppyEncoding.VictorGcr);
        floppy.Sectors.Where(static s => s.Status == SectorStatus.Dumped).Should().HaveCount(sectors - 1);

        foreach(FloppySectorInfo sector in floppy.Sectors.Where(static s => s.Status == SectorStatus.Dumped))
            floppy.Data.AsSpan((int)sector.Offset, 512).ToArray().Should().Equal(Data(track, sector.IdSector));
    }
}