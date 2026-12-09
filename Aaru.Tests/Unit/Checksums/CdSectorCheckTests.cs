// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : CdSectorCheckTests.cs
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
using Aaru.Checksums;
using Aaru.CommonTypes.Enums;
using Aaru.Decoders.CD;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Checksums;

/// <summary>Corpus-free tests of the CD sector checks with subchannel, and of what a failed repair leaves behind.</summary>
[TestFixture]
[Category("Unit")]
public class CdSectorCheckTests
{
    static byte[] ValidMode1Sector()
    {
        var  sector  = new byte[2352];
        uint state   = 0xCAFE;
        var  builder = new SectorBuilder();

        for(var i = 16; i < 16 + 2048; i++)
        {
            state     = state * 1664525 + 1013904223;
            sector[i] = (byte)(state >> 24);
        }

        builder.ReconstructPrefix(sector, TrackType.CdMode1, 0);
        builder.ReconstructEcc(sector, TrackType.CdMode1);

        return sector;
    }

    /// <summary>Builds a raw interleaved subchannel with a valid Q and, optionally, four CD-TEXT packs in R to W</summary>
    static byte[] BuildSubchannel(bool withCdText)
    {
        var    subchannel = new byte[96];
        byte[] q          = [0x41, 0x01, 0x01, 0x00, 0x02, 0x00, 0x00, 0x00, 0x04, 0x00, 0x00, 0x00];
        ushort qCrc       = CRC16CcittContext.Calculate(q[..10]);

        q[10] = (byte)(qCrc >> 8);
        q[11] = (byte)qCrc;

        for(var i = 0; i < 96; i++)
            if((q[i / 8] & 0x80 >> i % 8) != 0)
                subchannel[i] |= 0x40;

        if(!withCdText) return subchannel;

        for(var pack = 0; pack < 4; pack++)
        {
            var cdText = new byte[18];

            cdText[0] = 0x80;
            cdText[1] = 0x01;
            cdText[2] = (byte)pack;

            for(var i = 4; i < 16; i++) cdText[i] = (byte)(0x41 + pack * 12 + i);

            ushort crc = CRC16CcittContext.Calculate(cdText[..16]);

            cdText[16] = (byte)(crc >> 8);
            cdText[17] = (byte)crc;

            // Three bytes become four 6-bit symbols
            for(var i = 0; i < 6; i++)
            {
                int bits = cdText[i * 3] << 16 | cdText[i * 3 + 1] << 8 | cdText[i * 3 + 2];

                for(var symbol = 0; symbol < 4; symbol++)
                    subchannel[pack * 24 + i * 4 + symbol] |= (byte)(bits >> 18 - symbol * 6 & 0x3F);
            }
        }

        return subchannel;
    }

    static byte[] WithSubchannel(byte[] sector, byte[] subchannel)
    {
        var buffer = new byte[2448];

        Array.Copy(sector,     0, buffer, 0,    2352);
        Array.Copy(subchannel, 0, buffer, 2352, 96);

        return buffer;
    }

    [Test]
    public void CorrectSectorWithCorrectSubchannelIsCorrect() =>
        CdChecksums.CheckCdSector(WithSubchannel(ValidMode1Sector(), BuildSubchannel(false))).Should().BeTrue();

    [Test]
    public void AudioSectorWithCorrectSubchannelIsCorrect() =>
        CdChecksums.CheckCdSector(WithSubchannel(new byte[2352], BuildSubchannel(false))).Should().BeTrue();

    [Test]
    public void WrongSectorWithCorrectSubchannelIsWrong()
    {
        byte[] sector = ValidMode1Sector();
        sector[100] ^= 0xFF;

        CdChecksums.CheckCdSector(WithSubchannel(sector, BuildSubchannel(false))).Should().BeFalse();
    }

    [Test]
    public void CorrectSectorWithWrongQIsWrong()
    {
        byte[] subchannel = BuildSubchannel(false);
        subchannel[20] ^= 0x40;

        CdChecksums.CheckCdSector(WithSubchannel(ValidMode1Sector(), subchannel)).Should().BeFalse();
    }

    [Test]
    public void CorrectCdTextPacksAreCorrect() =>
        CdChecksums.CheckCdSector(WithSubchannel(ValidMode1Sector(), BuildSubchannel(true))).Should().BeTrue();

    [Test]
    public void WrongCdTextPackIsWrong([Values(0, 1, 2, 3)] int pack)
    {
        byte[] subchannel = BuildSubchannel(true);
        subchannel[pack * 24 + 10] ^= 0x01;

        CdChecksums.CheckCdSector(WithSubchannel(ValidMode1Sector(), subchannel)).Should().BeFalse();
    }

    [Test]
    public void FailedFixLeavesTheSectorAsItWas()
    {
        byte[] sector = ValidMode1Sector();
        uint   state  = 0xBEEF;

        for(var i = 0; i < 300; i++)
        {
            state                                 =  state * 1664525 + 1013904223;
            sector[16 + (state >> 8) % 2300] ^= (byte)(1 + (state >> 24) % 255);
        }

        var damaged = (byte[])sector.Clone();

        CdChecksums.FixSector(sector).Should().Be(SectorFixResult.CouldNotFix);
        sector.Should().Equal(damaged);
    }

    [Test]
    public void SectorsCanBeCheckedFromSeveralThreads()
    {
        byte[] sector = ValidMode1Sector();

        System.Threading.Tasks.Parallel.For(0, 64, _ => CdChecksums.CheckCdSector(sector).Should().BeTrue());
    }
}