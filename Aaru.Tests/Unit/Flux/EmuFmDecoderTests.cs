// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : EmuFmDecoderTests.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Aaru unit testing.
//
// --[ Description ] ----------------------------------------------------------
//
//     Tests the E-mu FM decoder on synthetic tracks.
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

/// <summary>E-mu Emulator and SP-1200 FM tracks, written as the samplers lay them out, read back</summary>
[TestFixture]
[Category("Unit")]
public class EmuFmDecoderTests
{
    /// <summary>Cells of a revolution at 3.2 µs and 300 rpm</summary>
    const int TRACK_CELLS = 62_500;

    /// <summary>Cell time, in nanoseconds</summary>
    const double CELL_TIME = 3200;

    const int DATA_BYTES = 3584;

    static byte[] Data(int track) => IbmDecoderTests.Data(track, DATA_BYTES);

    /// <summary>Writes bytes in FM, least significant bit first</summary>
    static void Lsb(IbmDecoderTests.TrackWriter writer, byte value, int count = 1) =>
        writer.Byte(EmuFmDecoder.Reverse(value), count);

    /// <summary>
    ///     A track as an Emulator II writes it: the ID field with twice the cylinder plus the head, then the data
    ///     field, the CRC of either broken if asked
    /// </summary>
    internal static (byte[] bits, uint length) Track(int number, bool badId = false, bool badData = false)
    {
        IbmDecoderTests.TrackWriter writer = new(false);

        Lsb(writer, 0xFF, 20);
        Lsb(writer, 0x00, 4);
        Lsb(writer, 0xFA);
        Lsb(writer, 0x96);
        Lsb(writer, (byte)number);
        ushort idCrc = (ushort)(EmuFmDecoder.Crc([(byte)number]) ^ (badId ? 0x0100 : 0));
        writer.Bytes([(byte)(idCrc >> 8), (byte)idCrc]);
        Lsb(writer, 0x00);
        Lsb(writer, 0xFF, 7);
        Lsb(writer, 0x00, 4);
        Lsb(writer, 0xFA);
        Lsb(writer, 0x96);

        byte[] data = Data(number);

        foreach(byte b in data) Lsb(writer, b);

        ushort crc = (ushort)(EmuFmDecoder.Crc(data) ^ (badData ? 0x0001 : 0));
        writer.Bytes([(byte)(crc >> 8), (byte)crc]);
        Lsb(writer, 0x00, 2);

        while(writer.Position < TRACK_CELLS) Lsb(writer, 0xFF);

        return Finish(writer.CellsSoFar, TRACK_CELLS);
    }

    static (byte[] bits, uint length) Finish(List<bool> cells, int length) =>
        (SyntheticFlux.Pack(cells, length), (uint)length);

    static BitstreamInfo Info(uint length, ulong cell) => new()
    {
        BitLength       = length,
        NominalCellTime = cell,
        Encoding        = FloppyEncoding.EmuFm
    };

    [Test]
    public void Crc_is_the_one_of_the_layout()
    {
        // HxC Floppy Emulator's E-mu writer: CRC-16 8005 seeded with 0 over the bits as recorded
        EmuFmDecoder.Crc([0x00]).Should().Be(0);
        EmuFmDecoder.Crc([0x80]).Should().Be(0x8005);
    }

    [Test]
    public void Bitstream_gives_back_the_sector()
    {
        (byte[] bits, uint length) = Track(2 * 17 + 1);

        new EmuFmDecoder().Decode(Info(length, 3_200_000), bits, [0], null, out FloppyTrackInfo track,
                                  out FloppySectorInfo[] sectors, out byte[] data)
                          .Should()
                          .Be(ErrorNumber.NoError);

        track.Encoding.Should().Be(FloppyEncoding.EmuFm);
        track.DataRateKbps.Should().Be(156);
        sectors.Should().ContainSingle();
        sectors[0].Status.Should().Be(SectorStatus.Dumped);
        sectors[0].IdCylinder.Should().Be(35);
        sectors[0].IdSector.Should().Be(1);
        sectors[0].Length.Should().Be(DATA_BYTES);
        sectors[0].Flags.HasFlag(FloppySectorFlags.NoSizeCode).Should().BeTrue();
        data.Should().Equal(Data(35));
    }

    [Test]
    public void A_wrong_data_crc_is_an_errored_sector()
    {
        (byte[] bits, uint length) = Track(3, badData: true);

        new EmuFmDecoder().Decode(Info(length, 3_200_000), bits, [0], null, out _, out FloppySectorInfo[] sectors,
                                  out _)
                          .Should()
                          .Be(ErrorNumber.NoError);

        sectors.Should().ContainSingle();
        sectors[0].Status.Should().Be(SectorStatus.Errored);
        sectors[0].Flags.HasFlag(FloppySectorFlags.DataCrcError).Should().BeTrue();
    }

    [Test]
    public void A_data_field_without_its_id_is_not_listed()
    {
        (byte[] bits, uint length) = Track(3, true);

        new EmuFmDecoder().Fields(bits, length).Should().BeEmpty();
    }

    /// <summary>HFE stores FM with every cell twice, each after an empty one</summary>
    [Test]
    public void Doubled_cells_as_hfe_stores_them_are_read()
    {
        (byte[] bits, uint length) = Track(9);

        List<bool> doubled = [];

        for(int i = 0; i < length; i++)
        {
            doubled.Add(false);
            doubled.Add((bits[i >> 3] & 0x80 >> (i & 7)) != 0);
        }

        new EmuFmDecoder().Decode(Info(length * 2, 1_600_000), SyntheticFlux.Pack(doubled, doubled.Count), [0], null,
                                  out FloppyTrackInfo track, out FloppySectorInfo[] sectors, out byte[] data)
                          .Should()
                          .Be(ErrorNumber.NoError);

        track.DataRateKbps.Should().Be(156);
        sectors.Should().ContainSingle();
        sectors[0].Status.Should().Be(SectorStatus.Dumped);
        sectors[0].DataBitOffset.Should().Be(sectors[0].DataBitOffset / 2 * 2 + 1);
        data.Should().Equal(Data(9));
    }

    /// <summary>Through the flux, the recovery engine choosing the decoder among all of them</summary>
    [Test]
    public void Flux_is_recovered_by_the_emu_decoder()
    {
        (byte[] bits, uint length) = Track(20);

        Revolution[] revolutions =
        [
            SyntheticFlux.Revolution(bits, length, CELL_TIME, 1),
            SyntheticFlux.Revolution(bits, length, CELL_TIME, 2)
        ];

        TrackRecoveryResult result = TrackRecovery.Recover(revolutions, FloppyDecoders.All(), new RecoveryOptions());

        result.Decoder.Should().BeOfType<EmuFmDecoder>();

        FloppyTrack floppy = FloppyTrackBuilder.Build(result, 0, 20, 0, revolutions);

        floppy.Info.Encoding.Should().Be(FloppyEncoding.EmuFm);
        floppy.Sectors.Should().ContainSingle();
        floppy.Sectors[0].Status.Should().Be(SectorStatus.Dumped);
        floppy.Sectors[0].IdCylinder.Should().Be(20);
        floppy.Tags[0][SectorTagType.FloppyDataMark].Should().Equal(0xFA, 0x96);
        floppy.Data.Should().Equal(Data(20));
    }

    /// <summary>An IBM FM track is not read as E-mu's, nor an E-mu one as IBM's</summary>
    [Test]
    public void Ibm_and_emu_tracks_are_not_confused()
    {
        (byte[] ibm, uint ibmLength, _) = IbmDecoderTests.Track(false, 50_000);
        (byte[] emu, uint emuLength)    = Track(1);

        new EmuFmDecoder().Fields(ibm, ibmLength).Should().BeEmpty();
        new IbmFmDecoder().Fields(emu, emuLength).Should().BeEmpty();
    }
}