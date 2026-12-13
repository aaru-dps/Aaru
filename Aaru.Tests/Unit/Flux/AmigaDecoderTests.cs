// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : AmigaDecoderTests.cs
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
using Aaru.Flux.Decoders;
using Aaru.Flux.Recovery;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Flux;

/// <summary>AmigaDOS tracks: sectors of odd and even halves, labels, XOR checksums, a sector across the index</summary>
[TestFixture]
public class AmigaDecoderTests
{
    const int TRACK = 37; // cylinder 18, head 1

    /// <summary>MFM cells of data bits, most significant first</summary>
    static void Mfm(List<bool> cells, uint value, int bits)
    {
        for(int i = bits - 1; i >= 0; i--)
        {
            bool data  = (value >> i & 1) != 0;
            bool clock = !data && !(cells.Count > 0 && cells[^1]);
            cells.Add(clock);
            cells.Add(data);
        }
    }

    /// <summary>Raw cells, most significant first</summary>
    static void Raw(List<bool> cells, uint raw)
    {
        for(int i = 31; i >= 0; i--) cells.Add((raw >> i & 1) != 0);
    }

    /// <summary>The 16 odd or even bits of a long word, as a 16-bit value</summary>
    static uint Half(uint value, bool odd)
    {
        uint half = 0;

        for(int i = 15; i >= 0; i--) half = half << 1 | value >> (i * 2 + (odd ? 1 : 0)) & 1;

        return half;
    }

    /// <summary>A block of long words as their odd halves, then their even halves</summary>
    static void Block(List<bool> cells, uint[] values)
    {
        foreach(uint v in values) Mfm(cells, Half(v, true), 16);
        foreach(uint v in values) Mfm(cells, Half(v, false), 16);
    }

    static uint Checksum(IEnumerable<uint> values) =>
        values.Aggregate(0u, static (sum, v) => sum ^ (v >> 1 & 0x55555555) ^ (v & 0x55555555));

    static uint[] Longs(byte[] bytes) =>
        Enumerable.Range(0, bytes.Length / 4)
                  .Select(i => (uint)(bytes[i * 4] << 24 | bytes[i * 4 + 1] << 16 | bytes[i * 4 + 2] << 8 |
                                      bytes[i * 4 + 3]))
                  .ToArray();

    internal static byte[] Data(int sector) =>
        Enumerable.Range(0, 512).Select(i => (byte)(i * 7 + sector * 13)).ToArray();

    internal static byte[] Label(int sector) =>
        Enumerable.Range(0, 16).Select(i => (byte)(0xA0 + sector + i)).ToArray();

    /// <summary>
    ///     An 11-sector track, rotated so the last sector runs across the index; sector 5's data damaged after its
    ///     checksum was made
    /// </summary>
    /// <param name="trim">Cells taken out of the track's gap, to make its length any number</param>
    /// <param name="count">Sectors: 11 on double density disks, 22 on high density ones</param>
    internal static (byte[] bits, uint length) Track(int trim = 0, int count = 11)
    {
        List<bool> cells = [];

        for(int s = 0; s < count; s++)
        {
            Mfm(cells, 0, 16);
            Raw(cells, 0x44894489);

            uint   info  = 0xFF00_0000u | TRACK << 16 | (uint)s << 8 | (uint)(count - s);
            uint[] label = Longs(Label(s));
            uint[] data  = Longs(Data(s));
            uint   hsum  = Checksum(new[] { info }.Concat(label));
            uint   dsum  = Checksum(data);

            if(s == 5) data[3] ^= 0x10;

            Block(cells, [info]);
            Block(cells, label);
            Block(cells, [hsum]);
            Block(cells, [dsum]);
            Block(cells, data);
        }

        while(cells.Count < count * 8704 + 5556) Mfm(cells, 0, 8);

        cells.RemoveRange(cells.Count - trim, trim);

        // The last sector across the index: the track starts 2000 cells before its end
        int        rotate  = cells.Count - 9000 - 2000;
        List<bool> rotated = [..cells.Skip(rotate), ..cells.Take(rotate)];
        byte[]     bits    = new byte[(rotated.Count + 7) / 8];

        for(int i = 0; i < rotated.Count; i++)
            if(rotated[i]) bits[i / 8] |= (byte)(0x80 >> i % 8);

        return (bits, (uint)rotated.Count);
    }

    [Test]
    public void Decodes_every_sector_with_its_label()
    {
        (byte[] bits, uint length) = Track();

        BitstreamInfo info = new()
        {
            BitLength       = length,
            NominalCellTime = 2_000_000UL,
            Encoding        = FloppyEncoding.AmigaMfm
        };

        new AmigaDecoder().Decode(info, bits, [0], null, out FloppyTrackInfo track, out FloppySectorInfo[] sectors,
                                  out byte[] data)
                          .Should()
                          .Be(ErrorNumber.NoError);

        track.Encoding.Should().Be(FloppyEncoding.AmigaMfm);
        sectors.Should().HaveCount(11);
        sectors.Select(static s => (int)s.IdSector).Order().Should().Equal(Enumerable.Range(0, 11));

        foreach(FloppySectorInfo sector in sectors)
        {
            sector.IdCylinder.Should().Be(TRACK >> 1);
            sector.IdHead.Should().Be(TRACK & 1);
            sector.Length.Should().Be(512);

            if(sector.IdSector == 5)
            {
                sector.Status.Should().Be(SectorStatus.Errored);
                sector.Flags.Should().HaveFlag(FloppySectorFlags.DataCrcError);

                continue;
            }

            sector.Status.Should().Be(SectorStatus.Dumped, $"sector {sector.IdSector}");
            data.AsSpan((int)sector.Offset, 512).ToArray().Should().Equal(Data(sector.IdSector));
        }

        sectors.Single(static s => (s.Flags & FloppySectorFlags.DataWrapsIndex) != 0).IdSector.Should().Be(10);
    }

    [Test]
    public void Fields_carry_their_label_as_a_tag()
    {
        (byte[] bits, uint length) = Track();
        AmigaDecoder        decoder = new();
        RecoverableField[]  fields  = decoder.Fields(bits, length);

        fields.Should().HaveCount(11);
        fields.Where(static f => !f.Valid).Select(static f => f.Key).Should().Equal($"{TRACK >> 1}/{TRACK & 1}/5/2#0");

        foreach(RecoverableField field in fields)
        {
            int sector = int.Parse(field.Key.Split('/')[2]);

            decoder.Tags(field)[SectorTagType.AmigaSectorLabel].Should().Equal(Label(sector));
            ((IRecoverableDecoder)decoder).DataRange(field).Should().Be((28, 512));
            decoder.Verify(field, field.Bytes).Should().Be(sector != 5);
        }
    }
}