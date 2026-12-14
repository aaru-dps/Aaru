// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : BrotherGcrDecoderTests.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Flux decoding.
//
// --[ Description ] ----------------------------------------------------------
//
//     Brother GCR decoder tests on synthetic tracks.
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

/// <summary>Brother word processor tracks: five bits in eight cells, track and sector as pairs</summary>
[TestFixture]
[Category("Unit")]
public class BrotherGcrDecoderTests
{
    /// <summary>The 32 codes: the words of eight cells that start with a one and have no two zeros in a row</summary>
    static readonly byte[] _codes = Enumerable.Range(0x80, 0x80)
                                              .Where(static w => (~w & ~w >> 1 & 0x7F) == 0)
                                              .Select(static w => (byte)w)
                                              .Take(32)
                                              .ToArray();

    internal static byte[] Data(int track, int sector) =>
        Enumerable.Range(0, 256).Select(i => (byte)(i * 7 + sector * 19 + track)).ToArray();

    static void Word(List<bool> cells, int number) => GcrTracks.Bits(cells, _codes[number], 8);

    /// <summary>The pair of words of a track or sector number, as read from a real WP-3400 disk</summary>
    static (int First, int Second) Pair(int v) =>
        ((9 * v + 25 + (v >= 47 ? 18 : 0)) & 31, (16 - 9 * v + (v >= 16 ? 23 : 0)) & 31);

    /// <summary>The 24-bit check of a data record: the register starts as the first byte, polynomial 0x000201</summary>
    static uint Crc(byte[] data)
    {
        uint crc = data[0];

        for(int i = 1; i < data.Length; i++)
        {
            for(int bit = 0; bit < 8; bit++) crc = (crc & 0x800000) != 0 ? crc << 1 ^ 0x201 : crc << 1;

            crc = (crc ^ data[i]) & 0xFFFFFF;
        }

        return crc;
    }

    /// <summary>
    ///     A track of 12 sectors; sector 3 has a word that is no code, sector 8 one that is a code but not the right
    ///     one; rotated across the index
    /// </summary>
    internal static List<bool> Cells(int track, int length)
    {
        List<bool> cells = [];

        for(int s = 0; s < 12; s++)
        {
            GcrTracks.Ones(cells, 53);
            cells.Add(false);
            Word(cells, 1);
            (int a, int b) = Pair(track);
            Word(cells, a);
            Word(cells, b);

            (int c, int d) = Pair(s);
            Word(cells, c);
            Word(cells, d);
            Word(cells, 18);
            GcrTracks.Gap(cells, 100);

            GcrTracks.Ones(cells, 53);
            cells.Add(false);
            Word(cells, 23);

            // 256 bytes and 24 bits of check, then the three bits of the trailer, as 415 words of five bits
            List<bool> payload = [];

            foreach(byte b2 in Data(track, s)) GcrTracks.Bits(payload, b2, 8);

            GcrTracks.Bits(payload, Crc(Data(track, s)), 24);
            GcrTracks.Bits(payload, 0b010, 3);

            for(int w = 0; w < 415; w++)
            {
                int number = 0;

                for(int i = 0; i < 5; i++) number = number << 1 | (payload[w * 5 + i] ? 1 : 0);

                if(s == 3 && w == 50)
                    GcrTracks.Bits(cells, 0b10000001, 8);
                else if(s == 8 && w == 70)
                    Word(cells, number ^ 1);
                else
                    Word(cells, number);
            }

            Word(cells, 24);
            Word(cells, 26);
            GcrTracks.Gap(cells, 60);
        }

        GcrTracks.PadTo(cells, length);

        return GcrTracks.Rotate(cells, 3500);
    }

    [TestCase(0, 25, 16)]
    [TestCase(1, 2, 7)]
    [TestCase(16, 9, 23)]
    [TestCase(47, 18, 0)]
    [TestCase(77, 0, 18)]
    public void Track_pairs_are_those_of_the_real_disk(int track, int first, int second) =>
        BrotherGcrDecoder.Pair(track).Should().Be((first, second));

    [Test]
    public void Decodes_every_sector_with_its_address()
    {
        List<bool> cells = Cells(60, 51_400);

        BitstreamInfo info = new()
        {
            BitLength       = (uint)cells.Count,
            NominalCellTime = 3_890_000UL,
            Encoding        = FloppyEncoding.BrotherGcr
        };

        new BrotherGcrDecoder().Decode(info, GcrTracks.Pack(cells), [0], null, out FloppyTrackInfo track,
                                       out FloppySectorInfo[] sectors, out byte[] data)
                               .Should()
                               .Be(ErrorNumber.NoError);

        track.Encoding.Should().Be(FloppyEncoding.BrotherGcr);
        sectors.Should().HaveCount(12);
        sectors.Select(static s => (int)s.IdSector).Order().Should().Equal(Enumerable.Range(0, 12));

        foreach(FloppySectorInfo sector in sectors)
        {
            sector.IdCylinder.Should().Be(60);
            sector.Length.Should().Be(256);

            if(sector.IdSector is 3 or 8)
            {
                sector.Status.Should().Be(SectorStatus.Errored);

                continue;
            }

            sector.Status.Should().Be(SectorStatus.Dumped, $"sector {sector.IdSector}");
            data.AsSpan((int)sector.Offset, 256).ToArray().Should().Equal(Data(60, sector.IdSector));
        }
    }

    [Test]
    public void Fields_check_with_the_crc()
    {
        List<bool>        cells   = Cells(12, 51_400);
        BrotherGcrDecoder decoder = new();

        RecoverableField[] fields = decoder.Fields(GcrTracks.Pack(cells), (uint)cells.Count);

        fields.Should().HaveCount(12);
        fields.Where(static f => !f.Valid).Select(static f => f.Key).Order().Should().Equal("12/0/3/1#0", "12/0/8/1#0");

        foreach(RecoverableField field in fields.Where(static f => f.Valid))
        {
            decoder.Verify(field, field.Bytes).Should().BeTrue();
            ((IRecoverableDecoder)decoder).DataRange(field).Should().Be((0, 256));
        }

        // A code in the wrong place fails the check whatever its word
        RecoverableField bad = fields.Single(static f => f.Key.StartsWith("12/0/8/", StringComparison.Ordinal));
        decoder.Verify(bad, bad.Bytes).Should().BeFalse();
    }

    [Test]
    public void Recovers_a_track_from_flux()
    {
        List<bool> cells = Cells(30, (int)(200_000_000 / 3890.0));

        TrackRecoveryResult result =
            TrackRecovery.Recover([GcrTracks.Flux(cells, 3890, 5), GcrTracks.Flux(cells, 3890, 6)],
                                  FloppyDecoders.All(), new RecoveryOptions());

        result.Decoder.Should().BeOfType<BrotherGcrDecoder>();

        FloppyTrack floppy = FloppyTrackBuilder.Build(result, 0, 32, 0, [GcrTracks.Flux(cells, 3890, 5)]);

        floppy.Info.Encoding.Should().Be(FloppyEncoding.BrotherGcr);
        floppy.Sectors.Where(static s => s.Status == SectorStatus.Dumped).Should().HaveCount(10);

        foreach(FloppySectorInfo sector in floppy.Sectors.Where(static s => s.Status == SectorStatus.Dumped))
            floppy.Data.AsSpan((int)sector.Offset, 256).ToArray().Should().Equal(Data(30, sector.IdSector));
    }
}