// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FmVariantsTests.cs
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
using System.Linq;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;
using Aaru.Flux;
using Aaru.Flux.Decoders;
using Aaru.Flux.Recovery;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Flux;

/// <summary>
///     The FM layouts of other systems, which the IBM FM decoder reads as they are: sector numbering, sizes and the
///     data marks WD controllers write (F8 to FB)
/// </summary>
[TestFixture]
[Category("Unit")]
public class FmVariantsTests
{
    /// <summary>A track of sectors: (sector number, data mark), all of the same size</summary>
    static (byte[] bits, uint length) Track(int cylinder, int head, byte sizeCode, int cells,
                                            (int Sector, byte Mark)[] sectors)
    {
        IbmDecoderTests.TrackWriter writer = new(false);
        int                         size   = 128 << sizeCode;

        foreach((int sector, byte mark) in sectors)
        {
            writer.Byte(0xFF, 11);
            writer.Byte(0x00, 6);

            byte[] id = [(byte)cylinder, (byte)head, (byte)sector, sizeCode];
            writer.Mark(0xFE);
            writer.Bytes(id);
            ushort idCrc = writer.Crc(0xFE, id);
            writer.Bytes([(byte)(idCrc >> 8), (byte)idCrc]);

            writer.Byte(0xFF, 11);
            writer.Byte(0x00, 6);

            byte[] data = IbmDecoderTests.Data(sector, size);
            writer.Mark(mark);
            writer.Bytes(data);
            ushort crc = writer.Crc(mark, data);
            writer.Bytes([(byte)(crc >> 8), (byte)crc]);
        }

        return writer.Finish(cells);
    }

    /// <summary>
    ///     Layouts of the FM systems of the plan: TRS-80 (10 sectors of 256 bytes, the directory with the F8 to FA
    ///     marks the 1771 writes), Acorn DFS (sectors 0 to 9, 256 bytes, the track as ID cylinder), TI-99/4A (9
    ///     sectors of 256 bytes), DEC RX01 and IBM 3740 (26 sectors of 128)
    /// </summary>
    [TestCase("TRS-80", 10, 1, 0, new byte[] { 0xFB, 0xFB, 0xFA, 0xF9, 0xF8, 0xFB, 0xFB, 0xFB, 0xFB, 0xFB })]
    [TestCase("Acorn DFS", 10, 1, 0, new byte[] { 0xFB, 0xFB, 0xFB, 0xFB, 0xFB, 0xFB, 0xFB, 0xFB, 0xFB, 0xFB })]
    [TestCase("TI-99/4A", 9, 1, 1, new byte[] { 0xFB, 0xFB, 0xFB, 0xFB, 0xFB, 0xFB, 0xFB, 0xFB, 0xFB })]
    [TestCase("DEC RX01", 26, 0, 1, new byte[] { 0xFB, 0xF8, 0xFB, 0xFB, 0xFB, 0xFB, 0xFB, 0xFB, 0xFB })]
    public void Layout_is_read_with_its_marks(string system, int count, byte sizeCode, int first, byte[] marks)
    {
        (int Sector, byte Mark)[] sectors = Enumerable.Range(first, count)
                                          .Select(i => (i, marks[(i - first) % marks.Length]))
                                          .ToArray();

        (byte[] bits, uint length) = Track(3, 0, sizeCode, 100_000, sectors);

        Revolution[] revolutions =
        [
            SyntheticFlux.Revolution(bits, length, 4000, 1),
            SyntheticFlux.Revolution(bits, length, 4000, 2)
        ];

        TrackRecoveryResult result = TrackRecovery.Recover(revolutions, FloppyDecoders.All(), new RecoveryOptions());

        result.Decoder.Should().BeOfType<IbmFmDecoder>(system);

        FloppyTrack floppy = FloppyTrackBuilder.Build(result, 0, 3, 0, revolutions);

        floppy.Info.Encoding.Should().Be(FloppyEncoding.Fm);
        floppy.Sectors.Select(static s => (int)s.IdSector).Should().Equal(sectors.Select(static s => s.Sector));

        for(int i = 0; i < sectors.Length; i++)
        {
            FloppySectorInfo sector = floppy.Sectors[i];

            sector.Status.Should().Be(SectorStatus.Dumped, $"{system} sector {sectors[i].Sector}");

            floppy.Data.AsSpan((int)sector.Offset, (int)sector.Length)
                  .ToArray()
                  .Should()
                  .Equal(IbmDecoderTests.Data(sectors[i].Sector, 128 << sizeCode));

            floppy.Tags[(uint)i][SectorTagType.FloppyDataMark].Should().Equal(sectors[i].Mark);

            sector.Flags.HasFlag(FloppySectorFlags.DeletedMark).Should().Be(sectors[i].Mark == 0xF8);
        }
    }
}