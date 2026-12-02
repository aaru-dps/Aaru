// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FreeSpaceTests.cs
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

using Aaru.Core.Devices.Dumping;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Dumping;

[TestFixture]
public class FreeSpaceTests
{
    const ulong FIXED_OVERHEAD = 64 * 1024 * 1024;

    [Test]
    public void EmptyMediaNeedsOnlyTheFixedOverhead() => Dump.MaximumNeededSpace(0, 2048).Should().Be(FIXED_OVERHEAD);

    [Test]
    public void EverySectorCountsAsUncompressedWithItsIndex()
    {
        // A full 74 minute CD read long with subchannel, plus lead-in and lead-out sectors
        const ulong sectors = 333000 + 2750 + 2750;

        Dump.MaximumNeededSpace(sectors, 2352 + 96).Should().Be(sectors * (2352 + 96 + 16) + FIXED_OVERHEAD);
    }

    [Test]
    public void NeededSpaceIsAtLeastTheMediaSize()
    {
        const ulong sectors = 2_000_000_000;

        Dump.MaximumNeededSpace(sectors, 512).Should().BeGreaterThan(sectors * 512);
    }

    [Test]
    public void OverflowSaturates() => Dump.MaximumNeededSpace(ulong.MaxValue / 2, 4096).Should().Be(ulong.MaxValue);
}