// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : CommodoreGcrDecoderTests.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Flux decoding.
//
// --[ Description ] ----------------------------------------------------------
//
//     Commodore GCR decoder tests on synthetic tracks.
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

/// <summary>Commodore 1541 tracks: header and data blocks, XOR checks, four zones, a sector across the index</summary>
[TestFixture]
[Category("Unit")]
public class CommodoreGcrDecoderTests
{
    /// <summary>Track 18 of a 1541 is in the zone of 19 sectors; track 5 has 21</summary>
    const int TRACK = 5;
    const int SECTORS = 21;

    internal static byte[] Data(int track, int sector) =>
        Enumerable.Range(0, 256).Select(i => (byte)(i * 5 + sector * 11 + track)).ToArray();

    /// <summary>
    ///     A 1541 track of 21 sectors the way the drive writes it: five bytes of sync, the header block, nine bytes of gap,
    ///     five of sync, the data block, a gap. Sector 7's data is damaged after its checksum; the track is rotated so the
    ///     last sector runs across the index.
    /// </summary>
    internal static List<bool> Cells(int track, int sectors, int length)
    {
        List<bool> cells = [];

        for(int s = 0; s < sectors; s++)
        {
            GcrTracks.Ones(cells, 40);

            byte id1 = 0x41, id2 = 0x42;
            GcrTracks.Bytes(cells, [0x08, (byte)(s ^ track ^ id1 ^ id2), (byte)s, (byte)track, id2, id1, 0x0F, 0x0F]);
            GcrTracks.Gap(cells, 72);
            GcrTracks.Ones(cells, 40);

            byte[] data = Data(track, s);
            byte   xor  = data.Aggregate((byte)0, static (a, b) => (byte)(a ^ b));

            if(s == 7) data[100] ^= 0x04;

            GcrTracks.Bytes(cells, [0x07, ..data, xor, 0x00, 0x00]);
            GcrTracks.Gap(cells, 64);
        }

        GcrTracks.PadTo(cells, length);

        return GcrTracks.Rotate(cells, 3000);
    }

    [Test]
    public void Decodes_every_sector_with_its_address()
    {
        List<bool> cells = Cells(TRACK, SECTORS, 61_538);

        BitstreamInfo info = new()
        {
            BitLength       = (uint)cells.Count,
            NominalCellTime = 3_250_000UL,
            Encoding        = FloppyEncoding.CommodoreGcr
        };

        new CommodoreGcrDecoder().Decode(info, GcrTracks.Pack(cells), [0], null, out FloppyTrackInfo track,
                                         out FloppySectorInfo[] sectors, out byte[] data)
                                 .Should()
                                 .Be(ErrorNumber.NoError);

        track.Encoding.Should().Be(FloppyEncoding.CommodoreGcr);
        track.DataRateKbps.Should().Be(308);
        sectors.Should().HaveCount(SECTORS);
        sectors.Select(static s => (int)s.IdSector).Order().Should().Equal(Enumerable.Range(0, SECTORS));

        foreach(FloppySectorInfo sector in sectors)
        {
            sector.IdCylinder.Should().Be(TRACK);
            sector.Length.Should().Be(256);

            if(sector.IdSector == 7)
            {
                sector.Status.Should().Be(SectorStatus.Errored);
                sector.Flags.Should().HaveFlag(FloppySectorFlags.DataCrcError);

                continue;
            }

            sector.Status.Should().Be(SectorStatus.Dumped, $"sector {sector.IdSector}");
            data.AsSpan((int)sector.Offset, 256).ToArray().Should().Equal(Data(TRACK, sector.IdSector));
        }

        sectors.Count(static s => (s.Flags & FloppySectorFlags.DataWrapsIndex) != 0).Should().Be(1);
    }

    [Test]
    public void Fields_check_with_the_xor_of_the_data()
    {
        List<bool> cells   = Cells(TRACK, SECTORS, 61_538);
        CommodoreGcrDecoder decoder = new();

        RecoverableField[] fields = decoder.Fields(GcrTracks.Pack(cells), (uint)cells.Count);

        fields.Should().HaveCount(SECTORS);
        fields.Where(static f => !f.Valid).Select(static f => f.Key).Should().Equal($"{TRACK}/0/7/1#0");
        ((IRecoverableDecoder)decoder).DataRange(fields[0]).Should().Be((1, 256));

        foreach(RecoverableField field in fields) decoder.Verify(field, field.Bytes).Should().Be(field.Valid);
    }

    /// <summary>The four zones of the 1541: the cell time changes, the decoder is the same</summary>
    [TestCase(3250.0, 17, 21)]
    [TestCase(3500.0, 20, 19)]
    [TestCase(3750.0, 28, 18)]
    [TestCase(4000.0, 33, 17)]
    public void Recovers_each_zone_from_flux(double cellTime, int track, int sectors)
    {
        List<bool> cells = Cells(track, sectors, (int)(200_000_000 / cellTime));

        TrackRecoveryResult result =
            TrackRecovery.Recover([GcrTracks.Flux(cells, cellTime, 1), GcrTracks.Flux(cells, cellTime, 2)],
                                  FloppyDecoders.All(), new RecoveryOptions());

        result.Decoder.Should().BeOfType<CommodoreGcrDecoder>();
        result.CellTime.Should().BeApproximately(cellTime, cellTime * 0.02);

        FloppyTrack floppy =
            FloppyTrackBuilder.Build(result, 0, (ushort)(track - 1), 0, [GcrTracks.Flux(cells, cellTime, 1)]);

        floppy.Info.Encoding.Should().Be(FloppyEncoding.CommodoreGcr);

        // One cell is one bit: the rate is the cell rate, not half of it
        ((double)floppy.Info.DataRateKbps).Should().BeApproximately(1e6 / cellTime, 1e6 / cellTime * 0.06);
        floppy.Sectors.Where(static s => s.Status == SectorStatus.Dumped).Should().HaveCount(sectors - 1);

        foreach(FloppySectorInfo sector in floppy.Sectors.Where(static s => s.Status == SectorStatus.Dumped))
        {
            floppy.Data.AsSpan((int)sector.Offset, 256).ToArray().Should().Equal(Data(track, sector.IdSector));
        }
    }
}