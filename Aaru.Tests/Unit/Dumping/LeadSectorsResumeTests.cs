// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : LeadSectorsResumeTests.cs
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
using System.IO;
using System.Text.Json;
using Aaru.CommonTypes.Extents;
using Aaru.CommonTypes.Metadata;
using Aaru.Core.Devices.Dumping;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Dumping;

[TestFixture]
public class LeadSectorsResumeTests
{
    [Test]
    public void DescendingWithNothingDumpedReadsFromStart()
    {
        uint count = Dump.NextUndumpedRunDescending(new ExtentsULong(), 4096, 1, 16, out ulong first);

        first.Should().Be(4096);
        count.Should().Be(16);
    }

    [Test]
    public void DescendingSkipsDumpedSectors()
    {
        var dumped = new ExtentsULong();
        dumped.Add(4000, 4096);

        uint count = Dump.NextUndumpedRunDescending(dumped, 4096, 1, 16, out ulong first);

        first.Should().Be(3999);
        count.Should().Be(16);
    }

    [Test]
    public void DescendingStopsBeforeNextDumpedSector()
    {
        var dumped = new ExtentsULong();
        dumped.Add(4090, 4092);

        uint count = Dump.NextUndumpedRunDescending(dumped, 4096, 1, 16, out ulong first);

        first.Should().Be(4096);
        count.Should().Be(4);
    }

    [Test]
    public void DescendingDoesNotGoBelowLast()
    {
        uint count = Dump.NextUndumpedRunDescending(new ExtentsULong(), 3, 1, 16, out ulong first);

        first.Should().Be(3);
        count.Should().Be(3);
    }

    [Test]
    public void DescendingWithEverythingDumpedReturnsZero()
    {
        var dumped = new ExtentsULong();
        dumped.Add(1, 150);

        Dump.NextUndumpedRunDescending(dumped, 150, 1, 150, out _).Should().Be(0);
    }

    [Test]
    public void AscendingWithNothingDumpedReadsFromStart()
    {
        uint count = Dump.NextUndumpedRunAscending(new ExtentsULong(), 1000, 1099, 16, out ulong first);

        first.Should().Be(1000);
        count.Should().Be(16);
    }

    [Test]
    public void AscendingSkipsDumpedSectorsAndStopsBeforeNextDumped()
    {
        var dumped = new ExtentsULong();
        dumped.Add(1000, 1009);
        dumped.Add(1014, 1020);

        uint count = Dump.NextUndumpedRunAscending(dumped, 1000, 1099, 16, out ulong first);

        first.Should().Be(1010);
        count.Should().Be(4);
    }

    [Test]
    public void AscendingDoesNotGoPastLast()
    {
        uint count = Dump.NextUndumpedRunAscending(new ExtentsULong(), 1090, 1099, 16, out ulong first);

        first.Should().Be(1090);
        count.Should().Be(10);
    }

    [Test]
    public void AscendingWithEverythingDumpedReturnsZero()
    {
        var dumped = new ExtentsULong();
        dumped.Add(1000, 1099);

        Dump.NextUndumpedRunAscending(dumped, 1000, 1099, 16, out _).Should().Be(0);
    }

    [Test]
    public void ResumeKeepsLeadSectorExtentsAsExtents()
    {
        var negative = new ExtentsULong();
        negative.Add(1, 4096);
        var overflow = new ExtentsULong();
        overflow.Add(2_000_000, 2_000_099);

        var resume = new Resume
        {
            Tries                 = [],
            BadBlocks             = [],
            CreationDate          = DateTime.UtcNow,
            DumpedNegativeExtents = ExtentsConverter.ToMetadata(negative),
            DumpedOverflowExtents = ExtentsConverter.ToMetadata(overflow)
        };

        using var ms = new MemoryStream();

        JsonSerializer.Serialize(ms,
                                 new ResumeJson
                                 {
                                     Resume = resume
                                 },
                                 typeof(ResumeJson),
                                 ResumeJsonContext.Default);

        ms.Position = 0;

        Resume read = (JsonSerializer.Deserialize(ms, typeof(ResumeJson), ResumeJsonContext.Default) as ResumeJson)
          ?.Resume;

        read.Should().NotBeNull();
        read.DumpedNegativeExtents.Should().ContainSingle();
        read.DumpedNegativeExtents[0].Start.Should().Be(1);
        read.DumpedNegativeExtents[0].End.Should().Be(4096);
        read.DumpedOverflowExtents.Should().ContainSingle();
        read.DumpedOverflowExtents[0].Start.Should().Be(2_000_000);
        read.DumpedOverflowExtents[0].End.Should().Be(2_000_099);
    }
}