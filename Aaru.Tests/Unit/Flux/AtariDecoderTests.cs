// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : AtariDecoderTests.cs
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

/// <summary>Atari 8-bit tracks: IBM tracks whose sector data is recorded inverted</summary>
[TestFixture]
[Category("Unit")]
public class AtariDecoderTests
{
    const int FM_CELLS  = 56_000;
    const int MFM_CELLS = 112_000;

    /// <summary>The sectors an ATR image holds, as the computer sees them</summary>
    static byte[] Logical(int sector, int size) =>
        IbmDecoderTests.Data(sector, size).Select(static (b, i) => i < 48 ? b : (byte)0).ToArray();

    /// <summary>
    ///     A track as the drive writes it: the sector data inverted, with the CRC on the bytes as recorded
    /// </summary>
    /// <param name="mfm">MFM, or FM</param>
    /// <param name="sectors">Sector numbers, in physical order</param>
    /// <param name="sizeCode">Size code of the sectors</param>
    /// <param name="invert">Whether the data is recorded inverted</param>
    /// <param name="filler">Data of every sector, or the pattern of Logical if <c>null</c></param>
    internal static (byte[] bits, uint length) Track(bool mfm, int[] sectors, byte sizeCode, bool invert,
                                                     byte? filler = null, int cells = 0)
    {
        IbmDecoderTests.TrackWriter writer = new(mfm);
        int                         size   = 128 << sizeCode;

        foreach(int sector in sectors)
        {
            writer.Byte(mfm ? (byte)0x4E : (byte)0xFF, mfm ? 20 : 11);
            writer.Byte(0x00, mfm ? 12 : 6);

            byte[] id = [1, 0, (byte)sector, sizeCode];
            writer.Mark(0xFE);
            writer.Bytes(id);
            ushort idCrc = writer.Crc(0xFE, id);
            writer.Bytes([(byte)(idCrc >> 8), (byte)idCrc]);

            writer.Byte(mfm ? (byte)0x4E : (byte)0xFF, mfm ? 22 : 11);
            writer.Byte(0x00, mfm ? 12 : 6);

            byte[] data     = filler is { } f ? Enumerable.Repeat(f, size).ToArray() : Logical(sector, size);
            byte[] recorded = invert ? data.Select(static b => (byte)~b).ToArray() : data;

            writer.Mark(0xFB);
            writer.Bytes(recorded);
            ushort crc = writer.Crc(0xFB, recorded);
            writer.Bytes([(byte)(crc >> 8), (byte)crc]);
        }

        return writer.Finish(cells > 0 ? cells : mfm ? MFM_CELLS : FM_CELLS);
    }

    static BitstreamInfo Info(bool mfm, uint length) => new()
    {
        Track           = 1,
        BitLength       = length,
        NominalCellTime = mfm ? 1_850_000UL : 3_700_000UL,
        Encoding        = mfm ? FloppyEncoding.Mfm : FloppyEncoding.Fm
    };

    /// <summary>Single density: 18 sectors of 128 bytes read as the computer sees them</summary>
    [Test]
    public void Single_density_data_is_inverted_back()
    {
        int[] order = [1, 3, 5, 7, 9, 11, 13, 15, 17, 2, 4, 6, 8, 10, 12, 14, 16, 18];

        (byte[] bits, uint length) = Track(false, order, 0, true);

        new AtariFmDecoder().Decode(Info(false, length), bits, [0], null, out FloppyTrackInfo track,
                                    out FloppySectorInfo[] sectors, out byte[] data)
                            .Should()
                            .Be(ErrorNumber.NoError);

        track.Encoding.Should().Be(FloppyEncoding.AtariFm);
        track.Flags.Should().HaveFlag(FloppyTrackFlags.Inverted);
        sectors.Select(static s => (int)s.IdSector).Should().Equal(order);

        for(int s = 0; s < sectors.Length; s++)
        {
            sectors[s].Status.Should().Be(SectorStatus.Dumped);
            data.AsSpan((int)sectors[s].Offset, 128).ToArray().Should().Equal(Logical(order[s], 128));
        }
    }

    /// <summary>The same track, through the flux, the recovery engine and the track builder</summary>
    [TestCase(false, 0, 18)]
    [TestCase(true, 0, 26)]
    [TestCase(true, 1, 18)]
    public void Flux_recovers_the_sectors_an_image_holds(bool mfm, byte sizeCode, int count)
    {
        int[] order = Enumerable.Range(1, count).ToArray();

        (byte[] bits, uint length) = Track(mfm, order, sizeCode, true);

        double cell = mfm ? 1_857.0 : 3_714.0;

        Revolution[] revolutions =
        [
            SyntheticFlux.Revolution(bits, length, cell, 1),
            SyntheticFlux.Revolution(bits, length, cell, 2)
        ];

        TrackRecoveryResult result = TrackRecovery.Recover(revolutions, FloppyDecoders.All(), new RecoveryOptions());

        result.Decoder.Should().BeAssignableTo(mfm ? typeof(AtariMfmDecoder) : typeof(AtariFmDecoder));

        FloppyTrack floppy = FloppyTrackBuilder.Build(result, 0, 1, 0, revolutions);

        floppy.Sectors.Should().HaveCount(count);

        foreach(FloppySectorInfo sector in floppy.Sectors)
        {
            sector.Status.Should().Be(SectorStatus.Dumped);

            floppy.Data.AsSpan((int)sector.Offset, (int)sector.Length)
                  .ToArray()
                  .Should()
                  .Equal(Logical(sector.IdSector, 128 << sizeCode));
        }
    }

    /// <summary>
    ///     A track of fewer than 18 sectors of 128 bytes, as the CP/M boot track of a Toshiba T-200, is not Atari's when
    ///     its data does not show the inversion
    /// </summary>
    [Test]
    public void Short_single_density_track_with_format_filler_is_not_atari()
    {
        (byte[] bits, uint length) = Track(false, Enumerable.Range(1, 16).ToArray(), 0, false, 0xE5);

        new AtariFmDecoder().Decode(Info(false, length), bits, [0], null, out _, out _, out _)
                            .Should()
                            .Be(ErrorNumber.NoData);

        new IbmFmDecoder().Decode(Info(false, length), bits, [0], null, out _, out FloppySectorInfo[] sectors,
                                  out byte[] data)
                          .Should()
                          .Be(ErrorNumber.NoError);

        sectors.Should().HaveCount(16);
        data.AsSpan((int)sectors[4].Offset, 128).ToArray().Should().AllBeEquivalentTo((byte)0xE5);
    }

    /// <summary>An 8" IBM 3740 track, 26 sectors of 128 bytes, is not Atari's: it is read as recorded</summary>
    [Test]
    public void Eight_inch_tracks_are_left_to_the_ibm_decoder()
    {
        (byte[] bits, uint length) = Track(false, Enumerable.Range(1, 26).ToArray(), 0, false, null, 80_000);

        new AtariFmDecoder().Decode(Info(false, length), bits, [0], null, out _, out _, out _)
                            .Should()
                            .Be(ErrorNumber.NoData);

        new IbmFmDecoder().Decode(Info(false, length), bits, [0], null, out _, out FloppySectorInfo[] sectors,
                                  out byte[] data)
                          .Should()
                          .Be(ErrorNumber.NoError);

        sectors.Should().HaveCount(26);
        data.AsSpan((int)sectors[4].Offset, 128).ToArray().Should().Equal(Logical(5, 128));
    }

    /// <summary>
    ///     26 sectors of 128 bytes in MFM is also the layout of other systems, as an 8" System 34 or DEC RX01 track: one
    ///     whose sectors hold the E5 they format with is not inverted
    /// </summary>
    [Test]
    public void Enhanced_density_with_format_filler_is_not_atari()
    {
        (byte[] bits, uint length) = Track(true, Enumerable.Range(1, 26).ToArray(), 0, false, 0xE5);

        new AtariMfmDecoder().Decode(Info(true, length), bits, [0], null, out _, out _, out _)
                             .Should()
                             .Be(ErrorNumber.NoData);

        new IbmMfmDecoder().Decode(Info(true, length), bits, [0], null, out _, out FloppySectorInfo[] sectors,
                                   out byte[] data)
                           .Should()
                           .Be(ErrorNumber.NoError);

        sectors.Should().HaveCount(26);
        data.AsSpan((int)sectors[4].Offset, 128).ToArray().Should().AllBeEquivalentTo((byte)0xE5);
    }

    /// <summary>
    ///     18 sectors of 256 bytes is also the layout of other systems: one whose sectors hold the E5 a PC formats with
    ///     is not inverted
    /// </summary>
    [Test]
    public void Double_density_with_format_filler_is_not_atari()
    {
        (byte[] bits, uint length) = Track(true, Enumerable.Range(1, 18).ToArray(), 1, false, 0xE5);

        new AtariMfmDecoder().Decode(Info(true, length), bits, [0], null, out _, out _, out _)
                             .Should()
                             .Be(ErrorNumber.NoData);

        new IbmMfmDecoder().Decode(Info(true, length), bits, [0], null, out _, out FloppySectorInfo[] sectors,
                                   out byte[] data)
                           .Should()
                           .Be(ErrorNumber.NoError);

        sectors.Should().HaveCount(18);
        data.Should().OnlyContain(static b => b == 0xE5);
    }

    /// <summary>A PC-88 boot track, 16 sectors of 256 bytes of ordinary data, is not Atari's either</summary>
    [Test]
    public void Sixteen_sectors_of_ordinary_data_are_not_atari()
    {
        (byte[] bits, uint length) = Track(true, Enumerable.Range(1, 16).ToArray(), 1, false);

        new AtariMfmDecoder().Decode(Info(true, length), bits, [0], null, out _, out _, out _)
                             .Should()
                             .Be(ErrorNumber.NoData);
    }
}