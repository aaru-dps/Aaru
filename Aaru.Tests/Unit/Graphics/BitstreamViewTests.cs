// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : BitstreamViewTests.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Aaru unit testing.
//
// --[ Description ] ----------------------------------------------------------
//
//     Unit tests of the bitstream visualiser's data model.
//
// --[ License ] --------------------------------------------------------------
//
//     This program is free software: you can redistribute it and/or modify
//     it under the terms of the GNU General public License as
//     published by the Free Software Foundation, either version 3 of the
//     License, or (at your option) any later version.
//
//     This program is distributed in the hope that it will be useful,
//     but WITHOUT ANY WARRANTY; without even the implied warranty of
//     MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
//     GNU General public License for more details.
//
//     You should have received a copy of the GNU General public License
//     along with this program.  If not, see <http://www.gnu.org/licenses/>.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/

using System;
using System.Linq;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;
using Aaru.Core.Graphics;
using Aaru.Flux.Decoders;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Graphics;

/// <summary>Fields, clock cells, weak cells and agreement of the cells of synthetic IBM tracks</summary>
[TestFixture]
[Category("Unit")]
public class BitstreamViewTests
{
    static BitstreamView Build(bool mfm, out int[] ids, byte[] weak = null, byte[] agreement = null)
    {
        int cells = mfm ? 100_000 : 50_000;
        (byte[] bits, uint length, int[] idOffsets) = Flux.IbmDecoderTests.Track(mfm, cells);
        ids = idOffsets;

        BitstreamInfo info = new()
        {
            BitLength = length,
            Encoding  = mfm ? FloppyEncoding.Mfm : FloppyEncoding.Fm
        };

        return BitstreamView.Create(info, bits, weak, agreement, agreement is null ? 0 : 2, BitstreamOrigin.Stored,
                                    null, mfm ? new IbmMfmDecoder() : new IbmFmDecoder());
    }

    [Test]
    public void Mfm_track_has_every_sector_with_its_state()
    {
        BitstreamView view = Build(true, out _);

        view.Sectors.Select(static s => s.Number).Should().Equal(1, 2, 3, 4, 5, 6, 7, 8, 9);
        view.Sectors.Select(static s => s.Valid).Should().Equal(true, true, true, true, true, false, true, true, true);
        view.Sectors[3].Deleted.Should().BeTrue();
        view.Sectors[2].Deleted.Should().BeFalse();
        view.Sectors.All(static s => s.Cylinder == 2 && s.Head == 1 && s.SizeCode == 2).Should().BeTrue();
    }

    [Test]
    public void Mfm_address_field_is_laid_out_cell_by_cell()
    {
        BitstreamView view = Build(true, out int[] ids);

        BitstreamRegionKind Kind(long cell) => view.Regions[view.RegionAt(cell)].Kind;

        Kind(ids[0]).Should().Be(BitstreamRegionKind.Sync);
        Kind(ids[0] + 47).Should().Be(BitstreamRegionKind.Sync);
        Kind(ids[0] + 48).Should().Be(BitstreamRegionKind.AddressMark);
        Kind(ids[0] + 64).Should().Be(BitstreamRegionKind.AddressField);
        Kind(ids[0] + 127).Should().Be(BitstreamRegionKind.AddressField);
        Kind(ids[0] + 128).Should().Be(BitstreamRegionKind.AddressCrc);
        view.RegionAt(ids[0] + 160).Should().Be(-1, "the gap after the address field is no region");
        view.RegionAt(ids[0] - 10).Should().Be(-1);
    }

    [Test]
    public void Mfm_data_field_is_laid_out_cell_by_cell()
    {
        BitstreamView view = Build(true, out _);

        BitstreamSector sector = view.Sectors[0];
        long            data   = sector.EndCell - 514 * 16;

        BitstreamRegion At(long cell) => view.Regions[view.RegionAt(cell)];

        At(data - 64).Kind.Should().Be(BitstreamRegionKind.Sync);
        At(data - 16).Kind.Should().Be(BitstreamRegionKind.DataMark);
        At(data).Kind.Should().Be(BitstreamRegionKind.Data);
        At(data + 512 * 16 - 1).Kind.Should().Be(BitstreamRegionKind.Data);
        At(data + 512 * 16).Kind.Should().Be(BitstreamRegionKind.DataCrc);
        At(sector.EndCell - 1).Kind.Should().Be(BitstreamRegionKind.DataCrc);
        At(data).Valid.Should().BeTrue();
        view.Regions[view.RegionAt(view.Sectors[5].EndCell - 1)].Valid.Should().BeFalse();
        view.Regions.Select(static r => r.Sector).Distinct().Should().BeEquivalentTo(Enumerable.Range(0, 9));
    }

    [Test]
    public void Regions_are_sorted_and_do_not_overlap()
    {
        BitstreamView view = Build(true, out _);

        for(int i = 1; i < view.Regions.Count; i++)
            view.Regions[i].First.Should().BeGreaterThanOrEqualTo(view.Regions[i - 1].End);

        view.Regions[^1].End.Should().BeLessThanOrEqualTo(view.Length);
    }

    [Test]
    public void Field_written_across_the_index_continues_at_the_start()
    {
        BitstreamView view = Build(true, out _);

        view.Sectors[8].EndCell.Should().BeGreaterThan(view.Length);

        int first = view.RegionAt(0);
        first.Should().BeGreaterThanOrEqualTo(0);
        view.Regions[first].Sector.Should().Be(8);
        view.Regions[first].First.Should().Be(0);
        view.Regions[^1].End.Should().Be(view.Length);
    }

    [Test]
    public void Mfm_clock_and_data_cells_alternate_from_the_first_sync()
    {
        BitstreamView view = Build(true, out int[] ids);

        view.HasClock.Should().BeTrue();
        view.IsClock(ids[0]).Should().BeTrue();
        view.IsClock(ids[0] + 1).Should().BeFalse();
        view.IsClock(ids[0] + 48).Should().BeTrue();
        view.IsClock(ids[0] + 49).Should().BeFalse();
    }

    [Test]
    public void Fm_track_has_marks_without_sync_and_clock_cells()
    {
        BitstreamView view = Build(false, out int[] ids);

        view.HasClock.Should().BeTrue();
        view.Sectors.Should().HaveCount(9);
        view.Regions[view.RegionAt(ids[0])].Kind.Should().Be(BitstreamRegionKind.AddressMark);
        view.Regions[view.RegionAt(ids[0] + 16)].Kind.Should().Be(BitstreamRegionKind.AddressField);
        view.Regions[view.RegionAt(ids[0] + 16 + 4 * 16)].Kind.Should().Be(BitstreamRegionKind.AddressCrc);
        view.IsClock(ids[0]).Should().BeTrue();
        view.IsClock(ids[0] + 1).Should().BeFalse();
    }

    [Test]
    public void Raw_byte_is_what_the_data_cells_of_its_group_hold()
    {
        BitstreamView view = Build(true, out _);

        long data = view.Sectors[0].EndCell - 514 * 16;

        for(int i = 0; i < 8; i++)
        {
            // Whichever cell of the byte the pointer is on, the byte and where it starts are the same
            view.RawByte(data + 16 * i + 5, out long first).Should().Be(Flux.IbmDecoderTests.Data(1, 512)[i]);
            first.Should().Be(data + 16 * i);
        }
    }

    [Test]
    public void Track_without_decoder_has_no_regions_and_no_clock()
    {
        (byte[] bits, uint length, _) = Flux.IbmDecoderTests.Track(true, 100_000);

        BitstreamView view = BitstreamView.Create(new BitstreamInfo { BitLength = length }, bits, null, null, 0,
                                                  BitstreamOrigin.Stored, null, null);

        view.Regions.Should().BeEmpty();
        view.Sectors.Should().BeEmpty();
        view.HasClock.Should().BeFalse();
        view.IsClock(0).Should().BeFalse();
        view.RegionAt(10).Should().Be(-1);
    }

    [Test]
    public void Weak_cells_are_counted_and_found()
    {
        byte[] weak = new byte[100_000 / 8 + 1];
        weak[10] = 0xF0;
        weak[11] = 0x80;

        BitstreamView view = Build(true, out _, weak);

        view.WeakCells.Should().Be(5);
        view.IsWeak(80).Should().BeTrue();
        view.IsWeak(83).Should().BeTrue();
        view.IsWeak(84).Should().BeFalse();
        view.IsWeak(88).Should().BeTrue();
        Build(true, out _).WeakCells.Should().Be(0);
    }

    [Test]
    public void Cells_past_the_ends_read_as_empty_and_agreement_as_unknown()
    {
        BitstreamView view = Build(true, out _);

        view[-1].Should().BeFalse();
        view[view.Length].Should().BeFalse();
        view.AgreementAt(5).Should().Be(BitstreamAgreement.UNKNOWN);
    }

    [TestCase("1234", 1234L, -1)]
    [TestCase(" 0x10 ", 16L, -1)]
    [TestCase("s3", -2L, 3)]
    [TestCase("S9", -2L, 9)]
    public void Go_to_text_is_a_cell_or_a_sector(string text, long expected, int sector)
    {
        BitstreamView view = Build(true, out int[] ids);

        view.TryResolve(text, out long cell, out int found).Should().BeTrue();
        found.Should().Be(sector);
        cell.Should().Be(expected == -2 ? ids[sector - 1] : expected);
    }

    [TestCase("")]
    [TestCase("abc")]
    [TestCase("-5")]
    [TestCase("100000")]
    [TestCase("s0")]
    [TestCase("s10")]
    [TestCase("s")]
    [TestCase("0xZZ")]
    public void Go_to_text_that_is_neither_is_refused(string text)
    {
        Build(true, out _).TryResolve(text, out long cell, out _).Should().BeFalse();
        cell.Should().Be(-1);
    }

    static byte[] Cells(bool[] cells)
    {
        byte[] bits = new byte[(cells.Length + 7) / 8];

        for(int i = 0; i < cells.Length; i++)
            if(cells[i])
                bits[i >> 3] |= (byte)(0x80 >> (i & 7));

        return bits;
    }

    static bool[] Noise(int count, int seed)
    {
        Random rng = new(seed);

        return Enumerable.Range(0, count).Select(_ => rng.Next(3) == 0).ToArray();
    }

    [Test]
    public void Identical_revolutions_agree_everywhere()
    {
        bool[] cells = Noise(2000, 1);
        byte[] bits  = Cells(cells);

        byte[] agreement = BitstreamAgreement.Compute(bits, 2000, [(bits, 2000), (bits, 2000)]);

        agreement.Should().OnlyContain(static a => a == 100);
    }

    [Test]
    public void A_cell_that_one_of_two_revolutions_decides_differently_is_half_agreed()
    {
        bool[] cells = Noise(2000, 2);
        bool[] other = (bool[])cells.Clone();
        other[700] = !other[700];

        byte[] agreement = BitstreamAgreement.Compute(Cells(cells), 2000, [(Cells(cells), 2000), (Cells(other), 2000)]);

        agreement[700].Should().Be(50);
        agreement[699].Should().Be(100);
        agreement[701].Should().Be(100);
        agreement.Count(static a => a != 100).Should().Be(1);
    }

    [Test]
    public void A_revolution_that_drifted_by_cells_is_lined_up_before_comparing()
    {
        bool[] cells = Noise(2000, 3);

        // The revolution lost 3 cells at 1000: from there it is 3 cells ahead
        bool[] drifted = cells.Take(1000).Concat(cells.Skip(1003)).Concat(new bool[3]).ToArray();

        byte[] agreement = BitstreamAgreement.Compute(Cells(cells), 2000, [(Cells(drifted), 2000)]);

        agreement.Count(static a => a == 100).Should().BeGreaterThan(1900);
        agreement[10].Should().Be(100);
        agreement[1500].Should().Be(100);
    }

    [Test]
    public void Cells_no_revolution_reaches_are_unknown()
    {
        bool[] cells = Noise(1000, 4);

        byte[] agreement = BitstreamAgreement.Compute(Cells(cells), 1000, [(Cells(cells.Take(500).ToArray()), 500)]);

        agreement[100].Should().Be(100);
        agreement[900].Should().Be(BitstreamAgreement.UNKNOWN);
    }

    [Test]
    public void No_revolutions_leave_every_cell_unknown()
    {
        byte[] agreement = BitstreamAgreement.Compute(Cells(Noise(100, 5)), 100, []);

        agreement.Should().OnlyContain(static a => a == BitstreamAgreement.UNKNOWN);
    }
}
