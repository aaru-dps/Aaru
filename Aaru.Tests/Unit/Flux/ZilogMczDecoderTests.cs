// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : ZilogMczDecoderTests.cs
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
///     Zilog MCZ tracks: 32 hard sectors, a sector address with a start bit, the track, 128 bytes of data, 4 of linkage
///     and a CRC-16. Synthetic only: no MCZ disk was available, the CRC's coverage is taken from the TEKDOS one
/// </summary>
[TestFixture]
[Category("Unit")]
public class ZilogMczDecoderTests
{
    const int TRACK = 40;

    static byte[] Data(int sector) =>
        Enumerable.Range(0, 132).Select(i => (byte)(i * 9 + sector * 5 + 2)).ToArray();

    static (bool[] cells, uint[] holes) Track() =>
        HardSectorWriter.Track(false,
                               32,
                               2_600,
                               (w, sector) =>
                               {
                                   byte[] body = [(byte)(0x80 | sector), (byte)TRACK, ..Data(sector)];
                                   ushort crc  = FloppyCrc.Update(0, body[1..]);

                                   w.Zeros(15);
                                   w.Bytes(body);
                                   w.Byte((byte)(crc >> 8));
                                   w.Byte((byte)crc);
                               });

    [Test]
    public void Decodes_the_data_and_linkage_of_every_sector()
    {
        (bool[] cells, uint[] holes) = Track();

        BitstreamInfo info = new() { Track = TRACK, BitLength = (uint)cells.Length, NominalCellTime = 2_000_000 };

        new ZilogMczDecoder().Decode(info, HardSectorWriter.Pack(cells), [0, ..holes], null, out FloppyTrackInfo track,
                                     out FloppySectorInfo[] sectors, out byte[] data)
                             .Should()
                             .Be(ErrorNumber.NoError);

        track.Flags.Should().HaveFlag(FloppyTrackFlags.HardSectored);
        sectors.Select(static s => (int)s.IdSector).Should().Equal(Enumerable.Range(0, 32));
        sectors.Should()
               .OnlyContain(static s => s.IdCylinder == TRACK && s.Length == 132 && s.Status == SectorStatus.Dumped);

        for(int s = 0; s < 32; s++) data.AsSpan((int)sectors[s].Offset, 132).ToArray().Should().Equal(Data(s));
    }
}