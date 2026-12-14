// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : DecRx02DecoderTests.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Aaru unit testing.
//
// --[ Description ] ----------------------------------------------------------
//
//     Tests the DEC RX02 decoder on synthetic tracks.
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

/// <summary>DEC RX02 tracks written by an encoder of the RX02 manuals' facts, read back</summary>
[TestFixture]
[Category("Unit")]
public class DecRx02DecoderTests
{
    /// <summary>Cells of an 8" track at 360 rpm in cells of 1 µs</summary>
    const int CELLS = 166_666;

    /// <summary>
    ///     Writes RX02 cells at the double density cell (1 µs): FM bytes as two cells per FM cell, the double density
    ///     data in MFM with DEC's rule for 011110
    /// </summary>
    internal sealed class Rx02Writer
    {
        readonly List<bool> _cells = [];

        public List<bool> Cells => _cells;

        public int Replacements { get; private set; }

        /// <summary>An FM byte with the clock given</summary>
        public void Fm(byte data, byte clock = 0xFF, int count = 1)
        {
            for(int n = 0; n < count; n++)
                for(int i = 7; i >= 0; i--)
                {
                    _cells.Add((clock >> i & 1) == 1);
                    _cells.Add(false);
                    _cells.Add((data >> i & 1) == 1);
                    _cells.Add(false);
                }
        }

        public void Fm(byte[] data)
        {
            foreach(byte b in data) Fm(b);
        }

        /// <summary>Bytes of double density after a mark whose last data bit is given</summary>
        public void Dec(byte[] data, bool previous)
        {
            bool[] a = new bool[data.Length * 16 + 1];
            int    k = 1;

            foreach(byte b in data)
                for(int i = 7; i >= 0; i--)
                {
                    bool d = (b >> i & 1) == 1;
                    a[k++]   = !previous && !d;
                    a[k++]   = d;
                    previous = d;
                }

            bool[] before = (bool[])a.Clone();

            DecRx02Decoder.Replace(a, Pattern("00101010100"), Pattern("01000100010"));

            for(int i = 0; i < a.Length; i++)
                if(a[i] != before[i])
                    Replacements++;

            _cells.AddRange(a.Skip(1));
        }

        public (byte[] bits, uint length) Finish(int length)
        {
            while(_cells.Count < length) Fm(0xFF);

            return (SyntheticFlux.Pack(_cells, length), (uint)length);
        }
    }

    static bool[] Pattern(string cells) => cells.Select(static c => c == '1').ToArray();

    static ushort Crc(byte mark, byte[] field) => FloppyCrc.Update(FloppyCrc.Compute(mark), field);

    /// <summary>
    ///     A track of 26 sectors: double density, but sector 4 deleted (F9), sector 9 with a wrong CRC and sector 26 of
    ///     single density
    /// </summary>
    static (byte[] bits, uint length, int replacements) Track(int track)
    {
        Rx02Writer writer = new();

        writer.Fm(0xFF, 0xFF, 20);

        for(int sector = 1; sector <= 26; sector++)
        {
            writer.Fm(0x00, 0xFF, 6);

            byte[] id = [(byte)track, 0, (byte)sector, 0];
            writer.Fm(0xFE, 0xC7);
            writer.Fm(id);
            ushort idCrc = Crc(0xFE, id);
            writer.Fm([(byte)(idCrc >> 8), (byte)idCrc]);

            writer.Fm(0xFF, 0xFF, 11);
            writer.Fm(0x00, 0xFF, 6);

            if(sector == 26)
            {
                byte[] sd = IbmDecoderTests.Data(sector + track, 128);
                writer.Fm(0xFB, 0xC7);
                writer.Fm(sd);
                ushort sdCrc = Crc(0xFB, sd);
                writer.Fm([(byte)(sdCrc >> 8), (byte)sdCrc]);
                writer.Fm(0xFF, 0xFF, 6);

                continue;
            }

            byte   mark = sector == 4 ? (byte)0xF9 : (byte)0xFD;
            byte[] data = IbmDecoderTests.Data(sector + track, 256);
            ushort crc  = Crc(mark, data);

            if(sector == 9) crc ^= 0x0101;

            writer.Fm(mark, 0xC7);
            writer.Dec([..data, (byte)(crc >> 8), (byte)crc], true);
            writer.Fm(0xFF, 0xFF, 6);
        }

        (byte[] bits, uint length) = writer.Finish(CELLS);

        return (bits, length, writer.Replacements);
    }

    /// <summary>DEC's rule against MFM, as the user guide draws it, and the decoder undoing it</summary>
    [Test]
    public void Run_of_four_ones_is_recorded_the_dec_way_and_read_back()
    {
        Rx02Writer writer = new();
        writer.Dec([0x1E, 0x00, 0x5F, 0x0F, 0x78, 0xF0], false);

        // Data cell of the leading zero, then the pairs of 1111 and of the zero after them: 0 10 00 10 00 10
        string cells = string.Concat(writer.Cells.Take(16).Select(static c => c ? '1' : '0'));
        cells.Should().Be("1010101000100010");

        (byte[] bits, uint length) = writer.Finish(writer.Cells.Count + 64);

        DecRx02Decoder.ReadDec(new Cells(bits, length), 0, 6).Should().Equal(0x1E, 0x00, 0x5F, 0x0F, 0x78, 0xF0);

        int last = -1;

        for(int i = 0; i < writer.Cells.Count; i++)
        {
            if(!writer.Cells[i]) continue;

            if(last >= 0) (i - last).Should().BeInRange(2, 4);

            last = i;
        }
    }

    [Test]
    public void Bitstream_gives_back_the_sectors_with_their_flags()
    {
        (byte[] bits, uint length, int replacements) = Track(17);

        replacements.Should().BePositive();

        BitstreamInfo info = new()
        {
            BitLength       = length,
            NominalCellTime = 1_000_000UL,
            Encoding        = FloppyEncoding.M2fmDec
        };

        new DecRx02Decoder().Decode(info, bits, [0], null, out FloppyTrackInfo track, out FloppySectorInfo[] sectors,
                                    out byte[] data)
                            .Should()
                            .Be(ErrorNumber.NoError);

        track.Encoding.Should().Be(FloppyEncoding.M2fmDec);
        sectors.Select(static s => (int)s.IdSector).Should().Equal(Enumerable.Range(1, 26));

        for(int s = 0; s < 26; s++)
        {
            int size = s == 25 ? 128 : 256;

            sectors[s].IdCylinder.Should().Be(17);
            sectors[s].Length.Should().Be((uint)size);
            sectors[s].Status.Should().Be(s == 8 ? SectorStatus.Errored : SectorStatus.Dumped);
            data.AsSpan((int)sectors[s].Offset, size).ToArray().Should().Equal(IbmDecoderTests.Data(s + 1 + 17, size));
        }

        sectors[3].Flags.Should().HaveFlag(FloppySectorFlags.DeletedMark);
        sectors[8].Flags.Should().HaveFlag(FloppySectorFlags.DataCrcError);
    }

    /// <summary>Through the flux, the recovery engine choosing the decoder among all of them</summary>
    [Test]
    public void Flux_is_recovered_by_the_rx02_decoder()
    {
        (byte[] bits, uint length, _) = Track(40);

        Revolution[] revolutions =
        [
            SyntheticFlux.Revolution(bits, length, 1000, 1),
            SyntheticFlux.Revolution(bits, length, 1000, 2)
        ];

        TrackRecoveryResult result = TrackRecovery.Recover(revolutions, FloppyDecoders.All(), new RecoveryOptions());

        result.Decoder.Should().BeOfType<DecRx02Decoder>();

        FloppyTrack floppy = FloppyTrackBuilder.Build(result, 0, 40, 0, revolutions);

        floppy.Info.Encoding.Should().Be(FloppyEncoding.M2fmDec);
        floppy.Sectors.Should().HaveCount(26);

        for(int i = 0; i < floppy.Sectors.Length; i++)
        {
            FloppySectorInfo sector = floppy.Sectors[i];

            if(sector.IdSector == 9) continue;

            int size = sector.IdSector == 26 ? 128 : 256;

            sector.Status.Should().Be(SectorStatus.Dumped);
            floppy.Tags[(uint)i][SectorTagType.FloppyDataMark]
                  .Should()
                  .Equal(sector.IdSector switch
                  {
                      4  => (byte)0xF9,
                      26 => (byte)0xFB,
                      _  => (byte)0xFD
                  });

            floppy.Data.AsSpan((int)sector.Offset, size)
                  .ToArray()
                  .Should()
                  .Equal(IbmDecoderTests.Data(sector.IdSector + 40, size));
        }

        floppy.Sectors.First(static s => s.IdSector == 4).Flags.Should().HaveFlag(FloppySectorFlags.DeletedMark);
    }

    /// <summary>A track of single density only is the RX01's, left to the IBM FM decoder</summary>
    [Test]
    public void Single_density_tracks_are_not_claimed()
    {
        Rx02Writer writer = new();

        for(int sector = 1; sector <= 26; sector++)
        {
            writer.Fm(0x00, 0xFF, 6);

            byte[] id = [1, 0, (byte)sector, 0];
            writer.Fm(0xFE, 0xC7);
            writer.Fm(id);
            ushort idCrc = Crc(0xFE, id);
            writer.Fm([(byte)(idCrc >> 8), (byte)idCrc]);
            writer.Fm(0xFF, 0xFF, 11);
            writer.Fm(0x00, 0xFF, 6);

            byte[] sd = IbmDecoderTests.Data(sector, 128);
            writer.Fm(0xFB, 0xC7);
            writer.Fm(sd);
            ushort sdCrc = Crc(0xFB, sd);
            writer.Fm([(byte)(sdCrc >> 8), (byte)sdCrc]);
        }

        (byte[] bits, uint length) = writer.Finish(CELLS);

        new DecRx02Decoder().Fields(bits, length).Should().BeEmpty();
    }
}