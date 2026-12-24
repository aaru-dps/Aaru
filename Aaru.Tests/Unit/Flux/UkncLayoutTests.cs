// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : UkncLayoutTests.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Aaru unit testing.
//
// --[ Description ] ----------------------------------------------------------
//
//     Tests that the IBM MFM decoder reads the layout of the UKNC (Elektronika MS 0511).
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
///     The UKNC (Elektronika MS 0511) writes IBM System 34 MFM, 10 sectors of 512 bytes, with no index mark and with
///     A1 sync bytes after the CRCs (one after the ID field's, three after the data field's), as HxC Floppy Emulator's
///     UKNC track layout has them: the IBM MFM decoder reads it as it is
/// </summary>
[TestFixture]
[Category("Unit")]
public class UkncLayoutTests
{
    static (byte[] bits, uint length) Track(int cylinder, int head)
    {
        IbmDecoderTests.TrackWriter writer = new(true);

        for(int sector = 1; sector <= 10; sector++)
        {
            writer.Byte(0x4E, 27);
            writer.Byte(0x00, 12);

            byte[] id = [(byte)cylinder, (byte)head, (byte)sector, 2];
            writer.Mark(0xFE);
            writer.Bytes(id);
            ushort idCrc = writer.Crc(0xFE, id);
            writer.Bytes([(byte)(idCrc >> 8), (byte)idCrc]);
            writer.Raw(0xA1, 0x0A);

            writer.Byte(0x4E, 24);
            writer.Byte(0x00, 12);

            byte[] data = IbmDecoderTests.Data(sector + cylinder, 512);
            writer.Mark(0xFB);
            writer.Bytes(data);
            ushort crc = writer.Crc(0xFB, data);
            writer.Bytes([(byte)(crc >> 8), (byte)crc]);

            for(int i = 0; i < 3; i++) writer.Raw(0xA1, 0x0A);

            writer.Byte(0x4E, 12);
        }

        return writer.Finish(100_000);
    }

    [Test]
    public void Flux_is_read_by_the_ibm_mfm_decoder()
    {
        (byte[] bits, uint length) = Track(40, 1);

        Revolution[] revolutions =
        [
            SyntheticFlux.Revolution(bits, length, 2000, 1),
            SyntheticFlux.Revolution(bits, length, 2000, 2)
        ];

        TrackRecoveryResult result = TrackRecovery.Recover(revolutions, FloppyDecoders.All(), new RecoveryOptions());

        result.Decoder.Should().BeOfType<IbmMfmDecoder>();

        FloppyTrack floppy = FloppyTrackBuilder.Build(result, 1, 40, 0, revolutions);

        floppy.Info.Encoding.Should().Be(FloppyEncoding.Mfm);
        floppy.Sectors.Select(static s => (int)s.IdSector).Should().Equal(Enumerable.Range(1, 10));

        foreach(FloppySectorInfo sector in floppy.Sectors)
        {
            sector.Status.Should().Be(SectorStatus.Dumped);
            sector.IdCylinder.Should().Be(40);
            sector.IdHead.Should().Be(1);

            floppy.Data.AsSpan((int)sector.Offset, 512)
                  .ToArray()
                  .Should()
                  .Equal(IbmDecoderTests.Data(sector.IdSector + 40, 512));
        }
    }
}