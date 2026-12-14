// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : AppleGcrDecoderTests.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Unit tests of flux decoding.
//
// --[ Description ] ----------------------------------------------------------
//
//     Tests of the Apple GCR decoders: Apple II 6-and-2 and 5-and-3, and Sony 3.5 inch, on synthetic tracks and flux.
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
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;
using Aaru.Flux;
using Aaru.Flux.Decoders;
using Aaru.Flux.Recovery;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Flux;

/// <summary>Apple GCR tracks: disk bytes, self-sync, address and data fields and their checks</summary>
[TestFixture]
[Category("Unit")]
public class AppleGcrDecoderTests
{
    static BitstreamInfo Info(uint length, double cellTime, FloppyEncoding encoding) => new()
    {
        BitLength       = length,
        NominalCellTime = (ulong)(cellTime * 1000),
        Encoding        = encoding
    };

    [Test]
    public void Apple_6_and_2_track_decodes_every_sector()
    {
        (byte[] bits, uint length) = AppleGcrEncoder.AppleII(7, true, 0x96, 0xAD, 4);

        new AppleGcr62Decoder().Decode(Info(length, 4000, FloppyEncoding.AppleGcr62), bits, [0], null,
                                       out FloppyTrackInfo track, out FloppySectorInfo[] sectors, out byte[] data)
                               .Should()
                               .Be(ErrorNumber.NoError);

        track.Encoding.Should().Be(FloppyEncoding.AppleGcr62);
        sectors.Should().HaveCount(16);
        sectors.Select(static s => (int)s.IdSector).Order().Should().Equal(Enumerable.Range(0, 16));

        foreach(FloppySectorInfo sector in sectors)
        {
            sector.IdCylinder.Should().Be(7);
            sector.Length.Should().Be(256);

            if(sector.IdSector == 4)
            {
                sector.Status.Should().Be(SectorStatus.Errored);
                sector.Flags.Should().HaveFlag(FloppySectorFlags.DataCrcError);

                continue;
            }

            sector.Status.Should().Be(SectorStatus.Dumped, $"sector {sector.IdSector}");
            data.AsSpan((int)sector.Offset, 256).ToArray().Should().Equal(AppleGcrEncoder.Data(7, sector.IdSector));
        }

        // The rotation puts the data of one sector across the index
        sectors.Count(static s => (s.Flags & FloppySectorFlags.DataWrapsIndex) != 0).Should().Be(1);
    }

    /// <summary>
    ///     A lone address field whose checksum passes, with no data field, is what another encoding's data can hold by
    ///     chance: the track is not taken as Apple's. Two or more are a damaged Apple track, and are.
    /// </summary>
    [TestCase(1, false)]
    [TestCase(2, true)]
    public void Track_of_address_fields_only_is_taken_with_more_than_one(int count, bool taken)
    {
        (byte[] bits, uint length) = AppleGcrEncoder.AddressesOnly(7, count);

        new AppleGcr62Decoder().Decode(Info(length, 4000, FloppyEncoding.AppleGcr62), bits, [0], null, out _,
                                       out FloppySectorInfo[] sectors, out _)
                               .Should()
                               .Be(taken ? ErrorNumber.NoError : ErrorNumber.NoData);

        if(taken) sectors.Should().HaveCount(count).And.OnlyContain(static s => s.Status != SectorStatus.Dumped);
    }

    [Test]
    public void Apple_5_and_3_track_decodes_every_sector()
    {
        (byte[] bits, uint length) = AppleGcrEncoder.AppleII(3, false, 0xB5, 0xAD, 9);

        new AppleGcr53Decoder().Decode(Info(length, 4000, FloppyEncoding.AppleGcr53), bits, [0], null,
                                       out FloppyTrackInfo track, out FloppySectorInfo[] sectors, out byte[] data)
                               .Should()
                               .Be(ErrorNumber.NoError);

        track.Encoding.Should().Be(FloppyEncoding.AppleGcr53);
        sectors.Should().HaveCount(13);

        foreach(FloppySectorInfo sector in sectors)
        {
            if(sector.IdSector == 9)
            {
                sector.Status.Should().Be(SectorStatus.Errored);

                continue;
            }

            sector.Status.Should().Be(SectorStatus.Dumped, $"sector {sector.IdSector}");
            data.AsSpan((int)sector.Offset, 256).ToArray().Should().Equal(AppleGcrEncoder.Data(3, sector.IdSector));
        }
    }

    [Test]
    public void The_two_Apple_II_decoders_do_not_read_each_others_tracks()
    {
        (byte[] bits, uint length) = AppleGcrEncoder.AppleII(3, false, 0xB5, 0xAD);

        new AppleGcr62Decoder().Fields(bits, length).Should().NotContain(static f => f.Valid);

        (bits, length) = AppleGcrEncoder.AppleII(3, true, 0x96, 0xAD);

        new AppleGcr53Decoder().Fields(bits, length).Should().NotContain(static f => f.Valid);
    }

    /// <summary>Copy protected disks change the prologues, keeping the fields: the track's own are learned</summary>
    [Test]
    public void Apple_II_track_with_other_prologues_is_read_by_the_ones_it_uses()
    {
        (byte[] bits, uint length) = AppleGcrEncoder.AppleII(11, true, 0xB7, 0xBF);

        AppleGcr62Decoder  decoder = new();
        RecoverableField[] fields  = decoder.Fields(bits, length);

        fields.Should().HaveCount(16).And.OnlyContain(static f => f.Valid);
        fields.Select(static f => (int)f.Mark).Distinct().Should().Equal(0xBF);

        decoder.Tags(fields[0])[SectorTagType.FloppyDataMark].Should().Equal(0xD5, 0xAA, 0xBF);
        decoder.Tags(fields[0])[SectorTagType.AppleIIVolume].Should().Equal(254);
    }

    /// <summary>
    ///     A protection that swaps the bytes of the data prologue, D5 AD AA, after plain FF bytes, as on the corpus's
    ///     DSKA0231
    /// </summary>
    [Test]
    public void Apple_II_track_with_another_data_prologue_is_read()
    {
        (byte[] bits, uint length) =
            AppleGcrEncoder.AppleII(5, true, 0x96, 0xAA, -1, 7000, 0xAD, true);

        AppleGcr62Decoder  decoder = new();
        RecoverableField[] fields  = decoder.Fields(bits, length);

        fields.Should().HaveCount(16).And.OnlyContain(static f => f.Valid);
        decoder.Tags(fields[0])[SectorTagType.FloppyDataMark].Should().Equal(0xD5, 0xAD, 0xAA);

        new AppleGcr53Decoder().Fields(bits, length).Should().NotContain(static f => f.Valid);
    }

    [Test]
    public void Apple_II_fields_verify_and_carry_their_data()
    {
        (byte[] bits, uint length) = AppleGcrEncoder.AppleII(20, true, 0x96, 0xAD, 2);
        AppleGcr62Decoder  decoder = new();
        RecoverableField[] fields  = decoder.Fields(bits, length);

        fields.Should().HaveCount(16);
        fields.Where(static f => !f.Valid).Select(static f => f.Key).Should().Equal("20/0/2/1#0");

        foreach(RecoverableField field in fields)
        {
            int sector = int.Parse(field.Key.Split('/')[2]);
            (int offset, int size) = ((IRecoverableDecoder)decoder).DataRange(field);

            decoder.Verify(field, field.Bytes).Should().Be(sector != 2);

            if(sector != 2) field.Bytes.AsSpan(offset, size).ToArray().Should().Equal(AppleGcrEncoder.Data(20, sector));
        }
    }

    [Test]
    public void Sony_track_decodes_every_sector_and_its_tag()
    {
        (byte[] bits, uint length) = AppleGcrEncoder.Sony(65, 1, 6);

        new SonyGcrDecoder().Decode(Info(length, 2600, FloppyEncoding.SonyGcr), bits, [0], null,
                                    out FloppyTrackInfo track, out FloppySectorInfo[] sectors, out byte[] data)
                            .Should()
                            .Be(ErrorNumber.NoError);

        track.Encoding.Should().Be(FloppyEncoding.SonyGcr);
        sectors.Should().HaveCount(12);

        foreach(FloppySectorInfo sector in sectors)
        {
            sector.IdCylinder.Should().Be(65);
            sector.IdHead.Should().Be(1);
            sector.IdSizeCode.Should().Be(2);
            sector.Length.Should().Be(512);

            if(sector.IdSector == 6)
            {
                sector.Status.Should().Be(SectorStatus.Errored);

                continue;
            }

            sector.Status.Should().Be(SectorStatus.Dumped, $"sector {sector.IdSector}");
            data.AsSpan((int)sector.Offset, 512).ToArray()
                .Should()
                .Equal(AppleGcrEncoder.Data(65, sector.IdSector, 512));
        }

        SonyGcrDecoder     decoder = new();
        RecoverableField[] fields  = decoder.Fields(bits, length);

        fields.Where(static f => f.Valid).Should().HaveCount(11);

        foreach(RecoverableField field in fields.Where(static f => f.Valid))
        {
            int sector = int.Parse(field.Key.Split('/')[2]);

            decoder.Tags(field)[SectorTagType.AppleSonyTag].Should().Equal(AppleGcrEncoder.Tag(65, sector));
            ((IRecoverableDecoder)decoder).DataRange(field).Should().Be((12, 512));
        }
    }

    /// <summary>From flux: the engine finds the cell time, the decoder and every sector, with jitter</summary>
    [TestCase(true, 4000.0)]
    [TestCase(false, 4000.0)]
    public void Apple_II_flux_is_recovered(bool sixAndTwo, double cellTime)
    {
        (byte[] bits, uint length) = sixAndTwo
                                         ? AppleGcrEncoder.AppleII(5, true, 0x96, 0xAD)
                                         : AppleGcrEncoder.AppleII(5, false, 0xB5, 0xAD);

        TrackRecoveryResult result =
            TrackRecovery.Recover([AppleGcrEncoder.Flux(bits, length, cellTime, 1),
                                      AppleGcrEncoder.Flux(bits, length, cellTime, 2)], FloppyDecoders.All(),
                                  new RecoveryOptions());

        result.Decoder.Should().BeOfType(sixAndTwo ? typeof(AppleGcr62Decoder) : typeof(AppleGcr53Decoder));
        result.CellTime.Should().BeApproximately(cellTime, cellTime * 0.03);
        result.Fields.Should().HaveCount(sixAndTwo ? 16 : 13);

        FloppyTrack track = FloppyTrackBuilder.Build(result, 0, 5, 0, []);

        track.Info.Encoding.Should().Be(sixAndTwo ? FloppyEncoding.AppleGcr62 : FloppyEncoding.AppleGcr53);

        foreach(FloppySectorInfo sector in track.Sectors)
        {
            sector.Status.Should().Be(SectorStatus.Dumped);
            track.Data.AsSpan((int)sector.Offset, 256)
                 .ToArray()
                 .Should()
                 .Equal(AppleGcrEncoder.Data(5, sector.IdSector));
        }
    }

    [Test]
    public void Sony_flux_is_recovered_with_its_tags()
    {
        (byte[] bits, uint length) = AppleGcrEncoder.Sony(18, 0);

        TrackRecoveryResult result =
            TrackRecovery.Recover([AppleGcrEncoder.Flux(bits, length, 2600, 1),
                                      AppleGcrEncoder.Flux(bits, length, 2600, 2)], FloppyDecoders.All(),
                                  new RecoveryOptions());

        result.Decoder.Should().BeOfType<SonyGcrDecoder>();
        result.Fields.Should().HaveCount(12);

        FloppyTrack track = FloppyTrackBuilder.Build(result, 0, 18, 0, []);

        track.Sectors.Should().HaveCount(12);

        for(int i = 0; i < track.Sectors.Length; i++)
        {
            FloppySectorInfo sector = track.Sectors[i];

            sector.Status.Should().Be(SectorStatus.Dumped);
            track.Data.AsSpan((int)sector.Offset, 512).ToArray()
                 .Should()
                 .Equal(AppleGcrEncoder.Data(18, sector.IdSector, 512));
            track.Tags[(uint)i][SectorTagType.AppleSonyTag].Should().Equal(AppleGcrEncoder.Tag(18, sector.IdSector));
        }
    }

    /// <summary>The 16 sectors of one flux read are found at any rotation of the track</summary>
    [Test]
    public void Tracks_are_found_wherever_the_index_falls([Values(0, 1234, 25000, 49000)] int rotate)
    {
        (byte[] bits, uint length) = AppleGcrEncoder.AppleII(9, true, 0x96, 0xAD, -1, rotate);

        new AppleGcr62Decoder().Fields(bits, length).Should().HaveCount(16).And.OnlyContain(static f => f.Valid);
    }

    /// <summary>The tracks of a disk decoded come out as the mapping of its format</summary>
    [Test]
    public void Mapping_of_Apple_II_tracks_is_one_zone_of_16_sectors_of_256_bytes()
    {
        List<(FloppyTrackInfo track, FloppySectorInfo[] sectors, byte[][] data)> tracks = [];

        for(ushort t = 0; t < 35; t++)
        {
            (byte[] bits, uint length) = AppleGcrEncoder.AppleII(t, true, 0x96, 0xAD, -1, 100 * t);

            new AppleGcr62Decoder().Decode(Info(length, 4000, FloppyEncoding.AppleGcr62), bits, [0], null,
                                           out FloppyTrackInfo track, out FloppySectorInfo[] sectors, out byte[] data);

            track.Track = t;
            tracks.Add((track, sectors, sectors.Select(s => data.AsSpan((int)s.Offset, 256).ToArray()).ToArray()));
        }

        FloppyMapping[] mappings = FloppyMappingInference.Infer(tracks, out _, out _);

        mappings.Should().ContainSingle();
        mappings[0].SectorsPerTrack.Should().Be(16);
        mappings[0].SectorSize.Should().Be(256);
        mappings[0].FirstCylinder.Should().Be(0);
        mappings[0].LastCylinder.Should().Be(34);
        mappings[0].FirstSectorId.Should().Be(0);
    }

    [Test]
    public void Mapping_of_Sony_tracks_is_12_sectors_of_512_bytes_on_two_sides()
    {
        List<(FloppyTrackInfo track, FloppySectorInfo[] sectors, byte[][] data)> tracks = [];

        for(ushort t = 0; t < 16; t++)
        {
            for(byte h = 0; h < 2; h++)
            {
                (byte[] bits, uint length) = AppleGcrEncoder.Sony(t, h, -1, 300 * t);

                new SonyGcrDecoder().Decode(Info(length, 2600, FloppyEncoding.SonyGcr), bits, [0], null,
                                            out FloppyTrackInfo track, out FloppySectorInfo[] sectors,
                                            out byte[] data);

                track.Track = t;
                track.Head  = h;
                tracks.Add((track, sectors, sectors.Select(s => data.AsSpan((int)s.Offset, 512).ToArray()).ToArray()));
            }
        }

        FloppyMapping[] mappings = FloppyMappingInference.Infer(tracks, out _, out _);

        mappings.Should().ContainSingle();
        mappings[0].SectorsPerTrack.Should().Be(12);
        mappings[0].SectorSize.Should().Be(512);
        mappings[0].LastHead.Should().Be(1);
    }
}