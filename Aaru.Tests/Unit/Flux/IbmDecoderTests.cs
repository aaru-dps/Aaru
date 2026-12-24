// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : IbmDecoderTests.cs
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
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Flux;

/// <summary>IBM MFM and FM decoders on synthetic tracks with known sectors</summary>
[TestFixture]
[Category("Unit")]
public class IbmDecoderTests
{
    /// <summary>Writes IBM tracks as cells, as a floppy controller formats them</summary>
    internal sealed class TrackWriter(bool mfm)
    {
        readonly List<bool> _cells = [];
        bool                _last;

        public int Position => _cells.Count;

        public void Byte(byte data, int count = 1)
        {
            for(int n = 0; n < count; n++)
                for(int i = 7; i >= 0; i--)
                {
                    bool d = (data >> i & 1) == 1;
                    _cells.Add(mfm ? !_last && !d : true);
                    _cells.Add(d);
                    _last = d;
                }
        }

        /// <summary>A byte with the given clock cells, for sync and address marks</summary>
        public void Raw(byte data, byte clock)
        {
            for(int i = 7; i >= 0; i--)
            {
                _cells.Add((clock >> i & 1) == 1);
                _cells.Add((data  >> i & 1) == 1);
                _last = (data >> i & 1) == 1;
            }
        }

        public void Bytes(byte[] data)
        {
            foreach(byte b in data) Byte(b);
        }

        public void Mark(byte mark)
        {
            if(mfm)
                for(int i = 0; i < 3; i++) Raw(0xA1, 0x0A);
            else
                Raw(mark, 0xC7);

            if(mfm) Byte(mark);
        }

        public ushort Crc(byte mark, byte[] field) =>
            FloppyCrc.Update(mfm ? FloppyCrc.Compute(0xA1, 0xA1, 0xA1, mark) : FloppyCrc.Compute(mark), field);

        public (byte[] bits, uint length) Finish(int length)
        {
            while(_cells.Count < length) Byte(0x4E);

            byte[] bits = new byte[(length + 7) / 8];

            for(int i = 0; i < length; i++)
                if(_cells[i])
                    bits[i >> 3] |= (byte)(0x80 >> (i & 7));

            return (bits, (uint)length);
        }

        public List<bool> CellsSoFar => _cells;
    }

    internal static byte[] Data(int sector, int size) =>
        Enumerable.Range(0, size).Select(i => (byte)(i * 7 + sector * 13)).ToArray();

    /// <summary>
    ///     A track of 9 sectors of 512 bytes: sector 4 deleted, sector 6 with a bad data CRC, and the last one written
    ///     across the index (its data runs past the end of the revolution)
    /// </summary>
    internal static (byte[] bits, uint length, int[] idOffsets) Track(bool mfm, int cells)
    {
        TrackWriter writer = new(mfm);
        int[]       ids    = new int[9];

        // 512-byte sectors in MFM, 256-byte ones in FM, whose tracks hold half as much
        byte sizeCode = mfm ? (byte)2 : (byte)1;
        int  size     = 128 << sizeCode;

        // The last sector starts so near the end of the track that the write of its data field ends past the index,
        // in the gap before the first sector
        int  sectorBytes = 12 + 4 + 6 + 22 + 12 + 4 + size + 2;
        int  wrapCells   = (sectorBytes - 20) * 16;
        bool[] wrapped = null;

        for(int s = 1; s <= 9; s++)
        {
            writer.Byte(0x4E, mfm ? 40 : 26);

            // The gap before the last sector is longer; the sync bytes are always right before the mark
            if(s == 9) writer.Byte(0x4E, (cells - wrapCells - writer.Position) / 16 - (mfm ? 12 : 6));

            writer.Byte(0x00, mfm ? 12 : 6);

            ids[s - 1] = writer.Position;

            byte[] id = [2, 1, (byte)s, sizeCode];
            writer.Mark(0xFE);
            writer.Bytes(id);
            ushort idCrc = writer.Crc(0xFE, id);
            writer.Bytes([(byte)(idCrc >> 8), (byte)idCrc]);

            writer.Byte(0x4E, 22);
            writer.Byte(0x00, 12);

            byte   mark = s == 4 ? (byte)0xF8 : (byte)0xFB;
            byte[] data = Data(s, size);
            writer.Mark(mark);
            writer.Bytes(data);
            ushort crc = writer.Crc(mark, data);

            if(s == 6) crc ^= 0x1234;

            writer.Bytes([(byte)(crc >> 8), (byte)crc]);
        }

        writer.Byte(0x4E, 4);

        // The cells past the end of the revolution are the ones at its start
        List<bool> all = writer.CellsSoFar;

        if(all.Count > cells)
        {
            wrapped = all.Skip(cells).ToArray();
            all.RemoveRange(cells, all.Count - cells);
        }

        (byte[] bits, uint length) = writer.Finish(cells);

        if(wrapped != null)
            for(int i = 0; i < wrapped.Length; i++)
            {
                bits[i >> 3] &= (byte)~(0x80 >> (i & 7));

                if(wrapped[i]) bits[i >> 3] |= (byte)(0x80 >> (i & 7));
            }

        return (bits, length, ids);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void Decodes_every_sector_with_its_flags(bool mfm)
    {
        int cells = mfm ? 100_000 : 50_000;
        (byte[] bits, uint length, int[] ids) = Track(mfm, cells);

        BitstreamInfo info = new()
        {
            Head            = 1,
            Track           = 2,
            BitLength       = length,
            NominalCellTime = mfm ? 2_000_000UL : 4_000_000UL,
            Encoding        = mfm ? FloppyEncoding.Mfm : FloppyEncoding.Fm
        };

        IbmDecoder decoder = mfm ? new IbmMfmDecoder() : new IbmFmDecoder();

        decoder.Decode(info, bits, [0], null, out FloppyTrackInfo track, out FloppySectorInfo[] sectors, out byte[] data)
               .Should()
               .Be(ErrorNumber.NoError);

        track.Encoding.Should().Be(mfm ? FloppyEncoding.Mfm : FloppyEncoding.Fm);
        track.DataRateKbps.Should().Be(mfm ? (ushort)250 : (ushort)125);
        sectors.Select(static s => (int)s.IdSector).Should().Equal(1, 2, 3, 4, 5, 6, 7, 8, 9);

        int size = mfm ? 512 : 256;

        for(int s = 0; s < 9; s++)
        {
            FloppySectorInfo sector = sectors[s];

            sector.IdCylinder.Should().Be(2);
            sector.IdHead.Should().Be(1);
            sector.IdSizeCode.Should().Be(mfm ? (byte)2 : (byte)1);
            sector.BitOffset.Should().Be((uint)ids[s]);
            sector.Length.Should().Be((uint)size);
            data.AsSpan((int)sector.Offset, size).ToArray().Should().Equal(Data(s + 1, size));

            FloppySectorFlags expected = (s + 1) switch
                                         {
                                             4 => FloppySectorFlags.DeletedMark,
                                             6 => FloppySectorFlags.DataCrcError,
                                             9 => FloppySectorFlags.DataWrapsIndex,
                                             _ => FloppySectorFlags.None
                                         };

            sector.Flags.Should().Be(expected, $"sector {s + 1}");
            sector.Status.Should().Be(s + 1 == 6 ? SectorStatus.Errored : SectorStatus.Dumped);
        }
    }

    [TestCase(0u)]
    [TestCase(1u)]
    public void Track_storing_every_cell_twice_decodes(uint phase)
    {
        (byte[] bits, uint length, int[] ids) = Track(false, 50_000);

        // Each cell stored as two, as HFE stores FM: the first copy carries the transition, from the phase given
        uint   doubled = length * 2 + phase;
        byte[] twice   = new byte[(doubled + 7) / 8];

        for(uint i = 0; i < length; i++)
        {
            if((bits[i / 8] & 0x80 >> (int)(i % 8)) == 0) continue;

            uint to = 2 * i + phase;
            twice[to / 8] |= (byte)(0x80 >> (int)(to % 8));
        }

        BitstreamInfo info = new()
        {
            BitLength       = doubled,
            NominalCellTime = 2_000_000UL,
            Encoding        = FloppyEncoding.Fm
        };

        new IbmFmDecoder().Decode(info, twice, [0], null, out FloppyTrackInfo track, out FloppySectorInfo[] sectors,
                                  out byte[] data)
                          .Should()
                          .Be(ErrorNumber.NoError);

        track.DataRateKbps.Should().Be(125);
        sectors.Select(static s => (int)s.IdSector).Should().Equal(1, 2, 3, 4, 5, 6, 7, 8, 9);

        for(int s = 0; s < 9; s++)
        {
            sectors[s].BitOffset.Should().Be((uint)ids[s] * 2 + phase);
            data.AsSpan((int)sectors[s].Offset, 256).ToArray().Should().Equal(Data(s + 1, 256));
        }
    }

    /// <summary>
    ///     A size code past 7, as an 8" CP/M disk has (0x80 for 128 bytes): Western Digital controllers read its two low
    ///     bits, and so does the decoder where the data's check passes with them
    /// </summary>
    [Test]
    public void Size_code_past_7_takes_its_two_low_bits_when_the_check_passes()
    {
        TrackWriter writer = new(false);

        for(int s = 1; s <= 4; s++)
        {
            writer.Byte(0xFF, 26);
            writer.Byte(0x00, 6);

            byte[] id = [3, 0, (byte)s, 0x80];
            writer.Mark(0xFE);
            writer.Bytes(id);
            ushort idCrc = writer.Crc(0xFE, id);
            writer.Bytes([(byte)(idCrc >> 8), (byte)idCrc]);

            writer.Byte(0xFF, 11);
            writer.Byte(0x00, 6);

            byte[] content = Data(s, 128);
            writer.Mark(0xFB);
            writer.Bytes(content);
            ushort crc = writer.Crc(0xFB, content);
            writer.Bytes([(byte)(crc >> 8), (byte)crc]);
        }

        (byte[] bits, uint length) = writer.Finish(50_000);

        BitstreamInfo info = new()
        {
            BitLength       = length,
            NominalCellTime = 4_000_000UL,
            Encoding        = FloppyEncoding.Fm
        };

        new IbmFmDecoder().Decode(info, bits, [0], null, out _, out FloppySectorInfo[] sectors, out byte[] data)
                          .Should()
                          .Be(ErrorNumber.NoError);

        sectors.Should().HaveCount(4);

        for(int s = 0; s < 4; s++)
        {
            sectors[s].IdSizeCode.Should().Be(0x80);
            sectors[s].Length.Should().Be(128);
            sectors[s].Status.Should().Be(SectorStatus.Dumped);
            data.AsSpan((int)sectors[s].Offset, 128).ToArray().Should().Equal(Data(s + 1, 128));
        }

        new IbmFmDecoder().Fields(bits, length).Should().OnlyContain(static f => f.Valid && f.Bytes.Length == 130);
    }

    [Test]
    public void Track_of_no_cells_has_no_fields() => new IbmMfmDecoder().Fields([], 0).Should().BeEmpty();

    [Test]
    public void Track_without_marks_has_no_data()
    {
        byte[] bits = new byte[12_500];
        new Random(1).NextBytes(bits);

        new IbmMfmDecoder().Decode(new BitstreamInfo { BitLength = 100_000 }, bits, [0], null, out _, out _, out _)
                           .Should()
                           .Be(ErrorNumber.NoData);
    }
}