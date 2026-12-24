// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FloppyLackingSectorsTests.cs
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

/// <summary>When the floppy dumper takes a track to lack sectors the track before on its head had</summary>
[TestFixture]
[Category("Unit")]
public class FloppyLackingSectorsTests
{
    [Test]
    public void Fewer_sectors_holding_less_lack_the_difference() =>
        Dump.Lacking((18, 18 * 512), 17, 17 * 512, true).Should().Be(1);

    [Test]
    public void Xdf_big_sectors_after_many_small_ones_lack_nothing()
    {
        // XDF 5.25": a track 0 of 16 sectors of 512 bytes, then tracks of 8192, 2048, 1024 and 512 bytes
        long track1 = Dump.Bytes(["1/0/131/6", "1/0/130/4", "1/0/132/3", "1/0/129/2"]);

        track1.Should().Be(8192 + 2048 + 1024 + 512);
        Dump.Lacking((16, 16 * 512), 4, track1, true).Should().Be(0);
    }

    [Test]
    public void Nothing_recorded_or_seen_lacks_nothing()
    {
        Dump.Lacking((18, 18 * 512), 0, 0, true).Should().Be(0);
        Dump.Lacking((18, 18 * 512), 5, 5 * 512, false).Should().Be(0);
    }
}