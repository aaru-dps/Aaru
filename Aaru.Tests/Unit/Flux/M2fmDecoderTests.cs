// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : M2fmDecoderTests.cs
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

/// <summary>M2FM tracks written by an encoder of the code and of the Intel and HP layouts, read back</summary>
[TestFixture]
[Category("Unit")]
public class M2fmDecoderTests
{
    const int CELLS = 200_000;

    /// <summary>
    ///     Writes M2FM cells: a clock bit only where the cell has no data bit and the cell before had neither a clock
    ///     nor a data bit (iSBC 202 manual, figure 4-7)
    /// </summary>
    internal sealed class M2fmWriter
    {
        readonly List<bool> _cells = [];
        bool                _previousClock;
        bool                _previousData;

        public List<bool> Cells => _cells;

        public void Byte(byte data, int count = 1)
        {
            for(int n = 0; n < count; n++)
                for(int i = 7; i >= 0; i--)
                {
                    bool d = (data >> i & 1) == 1;
                    bool c = !d && !_previousData && !_previousClock;

                    Put(c, d);
                }
        }

        public void Bytes(byte[] data)
        {
            foreach(byte b in data) Byte(b);
        }

        /// <summary>A byte with the clock bits given, as an address mark has</summary>
        public void Raw(byte data, byte clock)
        {
            for(int i = 7; i >= 0; i--) Put((clock >> i & 1) == 1, (data >> i & 1) == 1);
        }

        void Put(bool clock, bool data)
        {
            _cells.Add(clock);
            _cells.Add(data);
            _previousClock = clock;
            _previousData  = data;
        }

        public (byte[] bits, uint length) Finish(int length)
        {
            while(_cells.Count < length) Byte(0x00);

            return (SyntheticFlux.Pack(_cells, length), (uint)length);
        }
    }

    /// <summary>The encoder's own rule: no cell has a clock after a clock, nor next to a data bit</summary>
    [Test]
    public void Writer_follows_the_m2fm_rule_and_runs_are_two_to_five_cells()
    {
        M2fmWriter writer = new();
        Random     random = new(3);

        for(int i = 0; i < 4000; i++) writer.Byte((byte)random.Next(256));

        List<bool> cells = writer.Cells;
        int        last  = -1;
        int        shortest = int.MaxValue;
        int        longest  = 0;

        for(int i = 0; i < cells.Count; i++)
        {
            if(!cells[i]) continue;

            if(last >= 0)
            {
                shortest = Math.Min(shortest, i - last);
                longest  = Math.Max(longest, i - last);
            }

            last = i;
        }

        shortest.Should().Be(2);
        longest.Should().Be(5);
    }

    /// <summary>The marks of the iSBC 202 manual as the cells the decoder looks for (figures 4-21 to 4-23)</summary>
    [Test]
    public void Mark_cells_are_the_ones_in_the_manual()
    {
        M2fmDecoder.Cells(0x0E, 0x70).Should().Be(0x2A54);
        M2fmDecoder.Cells(0x0B, 0x70).Should().Be(0x2A45);
        M2fmDecoder.Cells(0x08, 0x72).Should().Be(0x2A48);
        M2fmDecoder.Cells(0x0C, 0x71).Should().Be(0x2A52);
    }

    /// <summary>An Intel disk track: 52 sectors of 128 bytes, sector 3 deleted, sector 5 with a wrong CRC</summary>
    static (byte[] bits, uint length) IntelTrack(int track)
    {
        M2fmWriter writer = new();

        writer.Byte(0x00, 46);

        for(int sector = 1; sector <= 52; sector++)
        {
            writer.Byte(0x00, 28);
            writer.Byte(0xFF, 6);

            byte[] id = [(byte)track, 0, (byte)sector, 0];
            writer.Raw(0x0E, 0x70);
            writer.Bytes(id);
            ushort idCrc = FloppyCrc.Update(FloppyCrc.Update(0, 0x0E), id);
            writer.Bytes([(byte)(idCrc >> 8), (byte)idCrc]);

            writer.Byte(0x00, 28);
            writer.Byte(0xFF, 6);

            byte   mark = sector == 3 ? (byte)0x08 : (byte)0x0B;
            byte[] data = IbmDecoderTests.Data(sector + track, 128);
            writer.Raw(mark, sector == 3 ? (byte)0x72 : (byte)0x70);
            writer.Bytes(data);
            ushort crc = FloppyCrc.Update(FloppyCrc.Update(0, mark), data);

            if(sector == 5) crc ^= 0x0101;

            writer.Bytes([(byte)(crc >> 8), (byte)crc]);
        }

        return writer.Finish(CELLS);
    }

    [Test]
    public void Intel_bitstream_gives_back_the_sectors_with_their_flags()
    {
        (byte[] bits, uint length) = IntelTrack(9);

        BitstreamInfo info = new()
        {
            BitLength       = length,
            NominalCellTime = 1_000_000UL,
            Encoding        = FloppyEncoding.M2fmIntel
        };

        new IntelM2fmDecoder().Decode(info, bits, [0], null, out FloppyTrackInfo track, out FloppySectorInfo[] sectors,
                                      out byte[] data)
                              .Should()
                              .Be(ErrorNumber.NoError);

        track.Encoding.Should().Be(FloppyEncoding.M2fmIntel);
        track.DataRateKbps.Should().Be(500);
        sectors.Select(static s => (int)s.IdSector).Should().Equal(Enumerable.Range(1, 52));

        for(int s = 0; s < 52; s++)
        {
            sectors[s].IdCylinder.Should().Be(9);
            sectors[s].IdSizeCode.Should().Be(0);
            sectors[s].Length.Should().Be(128);
            data.AsSpan((int)sectors[s].Offset, 128).ToArray().Should().Equal(IbmDecoderTests.Data(s + 1 + 9, 128));
            sectors[s].Status.Should().Be(s == 4 ? SectorStatus.Errored : SectorStatus.Dumped);
        }

        sectors[2].Flags.Should().HaveFlag(FloppySectorFlags.DeletedMark);
        sectors[4].Flags.Should().HaveFlag(FloppySectorFlags.DataCrcError);
    }

    /// <summary>Through the flux, the recovery engine choosing the decoder among all of them</summary>
    [Test]
    public void Intel_flux_is_recovered_by_the_m2fm_decoder()
    {
        (byte[] bits, uint length) = IntelTrack(20);

        Revolution[] revolutions =
        [
            SyntheticFlux.Revolution(bits, length, 1000, 1),
            SyntheticFlux.Revolution(bits, length, 1000, 2)
        ];

        TrackRecoveryResult result = TrackRecovery.Recover(revolutions, FloppyDecoders.All(), new RecoveryOptions());

        result.Decoder.Should().BeOfType<IntelM2fmDecoder>();

        FloppyTrack floppy = FloppyTrackBuilder.Build(result, 0, 20, 0, revolutions);

        floppy.Info.Encoding.Should().Be(FloppyEncoding.M2fmIntel);
        floppy.Sectors.Should().HaveCount(52);

        foreach(FloppySectorInfo sector in floppy.Sectors.Where(static s => s.IdSector != 5))
        {
            sector.Status.Should().Be(SectorStatus.Dumped);

            floppy.Data.AsSpan((int)sector.Offset, 128)
                  .ToArray()
                  .Should()
                  .Equal(IbmDecoderTests.Data(sector.IdSector + 20, 128));
        }

        floppy.Sectors.First(static s => s.IdSector == 3).Flags.Should().HaveFlag(FloppySectorFlags.DeletedMark);
    }

    /// <summary>An HP track: cylinder and sector in the ID, 256 bytes of data, the CRC off the marks</summary>
    [Test]
    public void Hp_bitstream_gives_back_the_sectors()
    {
        M2fmWriter writer = new();

        for(int sector = 0; sector < 30; sector++)
        {
            writer.Byte(0x00, 20);
            writer.Byte(0xFF, 6);

            byte[] id    = [11, (byte)sector];
            ushort idCrc = HpCrc(id);
            writer.Raw(0x0E, 0x70);
            writer.Bytes(id);
            writer.Bytes([HpM2fmDecoder.Reverse((byte)(idCrc >> 8)), HpM2fmDecoder.Reverse((byte)idCrc)]);

            writer.Byte(0x00, 20);
            writer.Byte(0xFF, 6);

            byte[] data = IbmDecoderTests.Data(sector, 256);
            ushort crc  = HpCrc(data);
            writer.Raw(0x0A, 0x70);
            writer.Bytes(data);
            writer.Bytes([HpM2fmDecoder.Reverse((byte)(crc >> 8)), HpM2fmDecoder.Reverse((byte)crc)]);
        }

        (byte[] bits, uint length) = writer.Finish(CELLS);

        BitstreamInfo info = new()
        {
            BitLength       = length,
            NominalCellTime = 1_000_000UL,
            Encoding        = FloppyEncoding.M2fmIntel
        };

        new HpM2fmDecoder().Decode(info, bits, [0], null, out _, out FloppySectorInfo[] sectors, out byte[] data2)
                           .Should()
                           .Be(ErrorNumber.NoError);

        sectors.Select(static s => (int)s.IdSector).Should().Equal(Enumerable.Range(0, 30));

        for(int s = 0; s < 30; s++)
        {
            sectors[s].Status.Should().Be(SectorStatus.Dumped);
            sectors[s].Length.Should().Be(256);
            data2.AsSpan((int)sectors[s].Offset, 256).ToArray().Should().Equal(IbmDecoderTests.Data(s, 256));
        }
    }

    /// <summary>The CRC as an HP controller computes it: CCITT seeded with FFFF over the bytes bit reversed</summary>
    static ushort HpCrc(byte[] data)
    {
        ushort crc = 0xFFFF;

        foreach(byte b in data) crc = FloppyCrc.Update(crc, HpM2fmDecoder.Reverse(b));

        return crc;
    }

    /// <summary>An IBM MFM track holds no M2FM sectors, and an M2FM one is not read as IBM's</summary>
    [Test]
    public void Other_encodings_are_not_confused()
    {
        (byte[] mfm, uint mfmLength, _) = IbmDecoderTests.Track(true, 100_000);
        (byte[] m2fm, uint m2fmLength)  = IntelTrack(1);

        new IntelM2fmDecoder().Fields(mfm, mfmLength).Should().BeEmpty();
        new IbmMfmDecoder().Fields(m2fm, m2fmLength).Should().BeEmpty();
        new IbmFmDecoder().Fields(m2fm, m2fmLength).Should().BeEmpty();
    }
}