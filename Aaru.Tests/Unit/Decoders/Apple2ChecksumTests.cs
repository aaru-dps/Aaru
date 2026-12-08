// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Apple2ChecksumTests.cs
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

using Aaru.Decoders.Floppy;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Decoders;

[TestFixture]
[Category("Unit")]
public class Apple2ChecksumTests
{
    /// <summary>Nibble that decodes to 0 in the 6and2 table</summary>
    const byte ZERO_6AND2 = 0x96;
    /// <summary>Nibble that decodes to 1 in the 6and2 table</summary>
    const byte ONE_6AND2 = 0x97;
    /// <summary>Nibble that decodes to 0 in the 5and3 table</summary>
    const byte ZERO_5AND3 = 0xAB;
    /// <summary>Nibble that decodes to 1 in the 5and3 table</summary>
    const byte ONE_5AND3 = 0xAD;

    static byte[] Encode4and4(byte value) => [(byte)(value >> 1 | 0xAA), (byte)(value | 0xAA)];

    static Apple2.RawSector BuildSector(byte prologue, byte nibble, int length, byte volume, byte track, byte sector)
    {
        byte[] data = new byte[length];

        for(int i = 0; i < length; i++) data[i] = nibble;

        return new Apple2.RawSector
        {
            addressField = new Apple2.RawAddressField
            {
                prologue = [0xD5, 0xAA, prologue],
                volume   = Encode4and4(volume),
                track    = Encode4and4(track),
                sector   = Encode4and4(sector),
                checksum = Encode4and4((byte)(volume ^ track ^ sector)),
                epilogue = [0xDE, 0xAA, 0xEB]
            },
            dataField = new Apple2.RawDataField
            {
                prologue = [0xD5, 0xAA, 0xAD],
                data     = data,
                checksum = nibble,
                epilogue = [0xDE, 0xAA, 0xEB]
            }
        };
    }

    static Apple2.RawSector Build6and2() => BuildSector(0x96, ZERO_6AND2, 342, 254, 17, 5);

    static Apple2.RawSector Build5and3() => BuildSector(0xB5, ZERO_5AND3, 410, 254, 17, 5);

    [Test]
    public void Valid6and2SectorVerifies() => Apple2.VerifySector(Build6and2()).Should().BeTrue();

    [Test]
    public void Valid5and3SectorVerifies() => Apple2.VerifySector(Build5and3()).Should().BeTrue();

    [Test]
    public void Corrupted6and2DataFails()
    {
        Apple2.RawSector sector = Build6and2();
        sector.dataField.data[100] = ONE_6AND2;

        Apple2.VerifySector(sector).Should().BeFalse();
    }

    [Test]
    public void Corrupted5and3DataFails()
    {
        Apple2.RawSector sector = Build5and3();
        sector.dataField.data[200] = ONE_5AND3;

        Apple2.VerifySector(sector).Should().BeFalse();
    }

    [Test]
    public void MatchingDataChecksumVerifies()
    {
        Apple2.RawSector sector = Build6and2();
        sector.dataField.data[100] = ONE_6AND2;
        sector.dataField.checksum  = ONE_6AND2;

        Apple2.VerifySector(sector).Should().BeTrue();
    }

    [Test]
    public void InvalidNibbleFails()
    {
        Apple2.RawSector sector = Build6and2();
        sector.dataField.data[0] = 0x00;

        Apple2.VerifySector(sector).Should().BeFalse();
    }

    [Test]
    public void WrongDataLengthFails()
    {
        Apple2.RawSector sector = Build6and2();
        sector.dataField.data = new byte[341];

        Apple2.VerifySector(sector).Should().BeFalse();
    }

    [Test]
    public void BadAddressChecksumFails()
    {
        Apple2.RawSector sector = Build6and2();
        sector.addressField.checksum = Encode4and4(0);

        Apple2.VerifyAddressField(sector.addressField).Should().BeFalse();
        Apple2.VerifySector(sector).Should().BeFalse();
    }

    [Test]
    public void ValidAddressFieldVerifies() =>
        Apple2.VerifyAddressField(Build6and2().addressField).Should().BeTrue();

    [Test]
    public void UnknownPrologueIsUnknown()
    {
        Apple2.RawSector sector = Build6and2();
        sector.addressField.prologue[2] = 0xAD;

        Apple2.VerifySector(sector).Should().BeNull();
    }
}