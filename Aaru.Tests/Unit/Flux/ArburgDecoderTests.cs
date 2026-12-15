// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : ArburgDecoderTests.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Aaru unit testing.
//
// --[ Description ] ----------------------------------------------------------
//
//     Tests the Arburg data and system track decoders on synthetic tracks.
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

/// <summary>Arburg data and system tracks, written as the controllers lay them out, read back</summary>
[TestFixture]
[Category("Unit")]
public class ArburgDecoderTests
{
    /// <summary>Writes Arburg tracks as cells: FM for data tracks, Arburg's own code for system ones</summary>
    sealed class Writer(bool system)
    {
        readonly List<bool> _cells = [];

        public void Bit(bool one)
        {
            if(system)
            {
                // A zero is a transition after two cells, a one after three
                _cells.Add(false);

                if(one) _cells.Add(false);

                _cells.Add(true);

                return;
            }

            _cells.Add(true);
            _cells.Add(one);
        }

        public void Byte(byte value, int count = 1)
        {
            for(int n = 0; n < count; n++)
                for(int i = 0; i < 8; i++)
                    Bit((value >> i & 1) == 1);
        }

        public (byte[] bits, uint length) Track(byte[] block, int length)
        {
            Byte(0x00, 450);
            Byte(0xFF);

            foreach(byte b in block) Byte(b);

            while(_cells.Count < length) Byte(block[^1]);

            return (SyntheticFlux.Pack(_cells, length), (uint)length);
        }
    }

    /// <summary>A block with its checksum, broken if asked</summary>
    static byte[] Block(int size, int seed, bool bad = false)
    {
        byte[] block = new byte[size];
        IbmDecoderTests.Data(seed, size - 2).CopyTo(block, 0);
        ushort sum = ArburgDecoder.Sum(block.AsSpan(0, size - 2));

        if(bad) sum ^= 0x0100;

        block[^2] = (byte)sum;
        block[^1] = (byte)(sum >> 8);

        return block;
    }

    static (byte[] bits, uint length) DataTrack(byte[] block) => new Writer(false).Track(block, 50_000);

    static (byte[] bits, uint length) SystemTrack(byte[] block) => new Writer(true).Track(block, 100_000);

    static BitstreamInfo Info(uint length, FloppyEncoding encoding, ulong cell) => new()
    {
        BitLength       = length,
        NominalCellTime = cell,
        Encoding        = encoding
    };

    [Test]
    public void Data_track_bitstream_gives_back_the_block()
    {
        byte[] block = Block(ArburgDataDecoder.BLOCK_BYTES, 3);
        (byte[] bits, uint length) = DataTrack(block);

        new ArburgDataDecoder().Decode(Info(length, FloppyEncoding.ArburgData, 4_000_000), bits, [0], null,
                                       out FloppyTrackInfo track, out FloppySectorInfo[] sectors, out byte[] data)
                               .Should()
                               .Be(ErrorNumber.NoError);

        track.Encoding.Should().Be(FloppyEncoding.ArburgData);
        track.DataRateKbps.Should().Be(125);
        sectors.Should().ContainSingle();
        sectors[0].Status.Should().Be(SectorStatus.Dumped);
        sectors[0].Length.Should().Be(ArburgDataDecoder.BLOCK_BYTES);
        sectors[0].Flags.HasFlag(FloppySectorFlags.NoIdField).Should().BeTrue();
        data.Should().Equal(block);
    }

    [Test]
    public void System_track_bitstream_gives_back_the_block()
    {
        byte[] block = Block(ArburgSystemDecoder.BLOCK_BYTES, 5);
        (byte[] bits, uint length) = SystemTrack(block);

        new ArburgSystemDecoder().Decode(Info(length, FloppyEncoding.ArburgSys, 2_000_000), bits, [0], null,
                                         out FloppyTrackInfo track, out FloppySectorInfo[] sectors, out byte[] data)
                                 .Should()
                                 .Be(ErrorNumber.NoError);

        track.Encoding.Should().Be(FloppyEncoding.ArburgSys);
        sectors.Should().ContainSingle();
        sectors[0].Status.Should().Be(SectorStatus.Dumped);
        sectors[0].Length.Should().Be(ArburgSystemDecoder.BLOCK_BYTES);
        data.Should().Equal(block);
    }

    [Test]
    public void A_wrong_checksum_is_an_errored_sector()
    {
        (byte[] bits, uint length) = SystemTrack(Block(ArburgSystemDecoder.BLOCK_BYTES, 1, true));

        RecoverableField[] fields = new ArburgSystemDecoder().Fields(bits, length);

        fields.Should().ContainSingle();
        fields[0].Valid.Should().BeFalse();
    }

    /// <summary>A block may hold zeros and a byte of ones itself: the block found is the one that checks</summary>
    [Test]
    public void A_sync_inside_the_block_is_not_taken()
    {
        byte[] block = new byte[ArburgDataDecoder.BLOCK_BYTES];
        block[100] = 0x12;
        block[400] = 0xFF;
        block[401] = 0x34;
        ushort sum = ArburgDecoder.Sum(block.AsSpan(0, block.Length - 2));
        block[^2] = (byte)sum;
        block[^1] = (byte)(sum >> 8);

        (byte[] bits, uint length) = DataTrack(block);

        RecoverableField[] fields = new ArburgDataDecoder().Fields(bits, length);

        fields.Should().ContainSingle();
        fields[0].Valid.Should().BeTrue();
        fields[0].Bytes.Should().Equal(block);
    }

    /// <summary>HFE stores FM with every cell twice, each after an empty one</summary>
    [Test]
    public void Doubled_data_track_cells_are_read()
    {
        byte[] block = Block(ArburgDataDecoder.BLOCK_BYTES, 8);
        (byte[] bits, uint length) = DataTrack(block);

        List<bool> doubled = [];

        for(int i = 0; i < length; i++)
        {
            doubled.Add(false);
            doubled.Add((bits[i >> 3] & 0x80 >> (i & 7)) != 0);
        }

        new ArburgDataDecoder().Decode(Info(length * 2, FloppyEncoding.ArburgData, 2_000_000),
                                       SyntheticFlux.Pack(doubled, doubled.Count), [0], null, out _,
                                       out FloppySectorInfo[] sectors, out byte[] data)
                               .Should()
                               .Be(ErrorNumber.NoError);

        sectors.Should().ContainSingle();
        sectors[0].Status.Should().Be(SectorStatus.Dumped);
        data.Should().Equal(block);
    }

    /// <summary>Through the flux, the recovery engine choosing the decoder among all of them</summary>
    [Test]
    public void Data_track_flux_is_recovered_by_the_data_decoder()
    {
        byte[] block = Block(ArburgDataDecoder.BLOCK_BYTES, 11);
        (byte[] bits, uint length) = DataTrack(block);

        Revolution[] revolutions =
        [
            SyntheticFlux.Revolution(bits, length, 4000, 1),
            SyntheticFlux.Revolution(bits, length, 4000, 2)
        ];

        TrackRecoveryResult result = TrackRecovery.Recover(revolutions, FloppyDecoders.All(), new RecoveryOptions());

        result.Decoder.Should().BeOfType<ArburgDataDecoder>();

        FloppyTrack floppy = FloppyTrackBuilder.Build(result, 1, 4, 0, revolutions);

        floppy.Info.Encoding.Should().Be(FloppyEncoding.ArburgData);
        floppy.Sectors.Should().ContainSingle();
        floppy.Sectors[0].Status.Should().Be(SectorStatus.Dumped);
        floppy.Sectors[0].IdCylinder.Should().Be(4);
        floppy.Sectors[0].IdHead.Should().Be(1);
        floppy.Data.Should().Equal(block);
    }

    /// <summary>Through the flux, the recovery engine choosing the decoder among all of them</summary>
    [Test]
    public void System_track_flux_is_recovered_by_the_system_decoder()
    {
        byte[] block = Block(ArburgSystemDecoder.BLOCK_BYTES, 13);
        (byte[] bits, uint length) = SystemTrack(block);

        Revolution[] revolutions =
        [
            SyntheticFlux.Revolution(bits, length, 2000, 1),
            SyntheticFlux.Revolution(bits, length, 2000, 2)
        ];

        TrackRecoveryResult result = TrackRecovery.Recover(revolutions, FloppyDecoders.All(), new RecoveryOptions());

        result.Decoder.Should().BeOfType<ArburgSystemDecoder>();

        FloppyTrack floppy = FloppyTrackBuilder.Build(result, 0, 30, 0, revolutions);

        floppy.Info.Encoding.Should().Be(FloppyEncoding.ArburgSys);
        floppy.Sectors.Should().ContainSingle();
        floppy.Sectors[0].Status.Should().Be(SectorStatus.Dumped);
        floppy.Data.Should().Equal(block);
    }

    /// <summary>IBM tracks are not read as Arburg's, nor Arburg's as IBM's</summary>
    [Test]
    public void Ibm_and_arburg_tracks_are_not_confused()
    {
        (byte[] mfm, uint mfmLength, _) = IbmDecoderTests.Track(true, 100_000);
        (byte[] fm, uint fmLength, _)   = IbmDecoderTests.Track(false, 50_000);
        (byte[] data, uint dataLength)  = DataTrack(Block(ArburgDataDecoder.BLOCK_BYTES, 2));
        (byte[] sys, uint sysLength)    = SystemTrack(Block(ArburgSystemDecoder.BLOCK_BYTES, 2));

        new ArburgSystemDecoder().Fields(mfm, mfmLength).Should().NotContain(static f => f.Valid);
        new ArburgDataDecoder().Fields(fm, fmLength).Should().NotContain(static f => f.Valid);
        new IbmMfmDecoder().Fields(sys, sysLength).Should().BeEmpty();
        new IbmFmDecoder().Fields(data, dataLength).Should().BeEmpty();
    }
}