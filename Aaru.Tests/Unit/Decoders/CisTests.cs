// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : CisTests.cs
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

using Aaru.Decoders.PCMCIA;
using Tuple = Aaru.Decoders.PCMCIA.Tuple;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Decoders;

[TestFixture]
[Category("Unit")]
public class CisTests
{
    [Test]
    public void NullTuplesAreSkipped()
    {
        // Two null tuples, a device tuple, a null tuple and the end of chain
        byte[] cis = [0x00, 0x00, 0x01, 0x02, 0xD9, 0xFF, 0x00, 0xFF];

        Tuple[] tuples = CIS.GetTuples(cis);

        tuples.Should().ContainSingle();
        tuples[0].Code.Should().Be(TupleCodes.CISTPL_DEVICE);
        tuples[0].Link.Should().Be(2);
        tuples[0].Data.Should().Equal(0x01, 0x02, 0xD9, 0xFF);
    }

    [Test]
    public void UnterminatedChainEndsAtBufferEnd()
    {
        // A device tuple with no end of chain, followed by a lone tuple code with no link field
        byte[] cis = [0x01, 0x02, 0xD9, 0xFF, 0x15];

        Tuple[] tuples = CIS.GetTuples(cis);

        tuples.Should().ContainSingle();
        tuples[0].Code.Should().Be(TupleCodes.CISTPL_DEVICE);
    }
}