// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : ReReadVerifyTests.cs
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
using System.Collections.Generic;
using System.Linq;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Extents;
using Aaru.Core.Devices.Dumping;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Dumping;

[TestFixture]
public class ReReadVerifyTests
{
    const uint   SECTOR_SIZE = 4;
    const string NONE        = "none";

    static ExtentsULong Extents(params ulong[] sectors)
    {
        ExtentsULong extents = new();

        foreach(ulong sector in sectors) extents.Add(sector);

        return extents;
    }

    static byte[] Medium(ulong sectors)
    {
        byte[] data = new byte[sectors * SECTOR_SIZE];

        for(int i = 0; i < data.Length; i++) data[i] = (byte)(i * 7 + 3);

        return data;
    }

    static Dump.ReReadSectorsHandler Reader(byte[] medium, ISet<ulong> unreadable = null,
                                            ISet<ulong> changed = null) => (ulong block, uint count, out byte[] buffer) =>
    {
        buffer = null;

        for(ulong s = block; s < block + count; s++)
        {
            if(unreadable?.Contains(s) == true) return true;
        }

        buffer = medium.AsSpan((int)(block * SECTOR_SIZE), (int)(count * SECTOR_SIZE)).ToArray();

        for(ulong s = block; s < block + count; s++)
        {
            if(changed?.Contains(s) == true) buffer[(s - block) * SECTOR_SIZE] ^= 0xFF;
        }

        return false;
    };

    static Dump.ReReadImageHandler Image(byte[] medium, IDictionary<ulong, SectorStatus> statuses = null) =>
        (ulong block, uint count, out byte[] buffer, out SectorStatus[] sectorStatuses) =>
        {
            buffer = medium.AsSpan((int)(block * SECTOR_SIZE), (int)(count * SECTOR_SIZE)).ToArray();

            sectorStatuses = Enumerable.Range(0, (int)count)
                                       .Select(i => statuses?.TryGetValue(block + (ulong)i, out SectorStatus st) ==
                                                    true
                                                        ? st
                                                        : SectorStatus.Dumped)
                                       .ToArray();

            return false;
        };

    static Dump.ReReadVerifyResult Verify(ulong                            sectors, uint chunk,
                                          Dump.ReReadSectorsHandler        device, Dump.ReReadImageHandler image,
                                          Func<ulong, bool>                skip = null)
    {
        Dump.ReReadVerifyResult result = new();

        for(ulong i = 0; i < sectors; i += chunk)
        {
            Dump.ReReadVerifyChunk(i, (uint)Math.Min(chunk, sectors - i), SECTOR_SIZE, device, image, skip, result);
        }

        return result;
    }

    [Test]
    public void FormatsNoSectorsAsNone() => Dump.FormatSectorRanges(new ExtentsULong(), NONE).Should().Be(NONE);

    [Test]
    public void FormatsNullAsNone() => Dump.FormatSectorRanges(null, NONE).Should().Be(NONE);

    [Test]
    public void FormatsSingleSector() => Dump.FormatSectorRanges(Extents(34), NONE).Should().Be("34");

    [Test]
    public void MergesAdjacentSectorsIntoRange() =>
        Dump.FormatSectorRanges(Extents(1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15), NONE)
            .Should()
            .Be("1-15");

    [Test]
    public void FormatsMixedRangesInOrder()
    {
        ExtentsULong extents = Extents(34);
        extents.Add(20, 30);
        extents.Add(1, 15);

        Dump.FormatSectorRanges(extents, NONE).Should().Be("1-15, 20-30, 34");
    }

    [Test]
    public void CountsNoSectors() => Dump.CountSectors(null).Should().Be(0);

    [Test]
    public void CountsSectorsInAllRanges()
    {
        ExtentsULong extents = Extents(34);
        extents.Add(20, 30);
        extents.Add(1, 15);

        Dump.CountSectors(extents).Should().Be(27);
    }

    [Test]
    public void IdenticalMediumHasNoFindings()
    {
        byte[] medium = Medium(100);

        Dump.ReReadVerifyResult result = Verify(100, 16, Reader(medium), Image(medium));

        result.Mismatched.Count.Should().Be(0);
        result.Unreadable.Count.Should().Be(0);
        result.Unverifiable.Count.Should().Be(0);
    }

    [Test]
    public void ReportsOnlyChangedSectorsAsMismatched()
    {
        byte[] medium = Medium(100);

        Dump.ReReadVerifyResult result =
            Verify(100, 16, Reader(medium, changed: new HashSet<ulong> { 5, 6, 7, 50 }), Image(medium));

        Dump.FormatSectorRanges(result.Mismatched, NONE).Should().Be("5-7, 50");
        result.Unreadable.Count.Should().Be(0);
    }

    [Test]
    public void FindsUnreadableSectorsInsideFailedGroup()
    {
        byte[] medium = Medium(64);

        Dump.ReReadVerifyResult result =
            Verify(64, 16, Reader(medium, new HashSet<ulong> { 17, 18 }), Image(medium));

        Dump.FormatSectorRanges(result.Unreadable, NONE).Should().Be("17-18");
        result.Mismatched.Count.Should().Be(0);
    }

    [Test]
    public void SectorsNotDumpedAreNotVerifiable()
    {
        byte[] medium = Medium(32);

        Dictionary<ulong, SectorStatus> statuses = new()
        {
            [3]  = SectorStatus.Errored,
            [4]  = SectorStatus.NotDumped,
            [20] = SectorStatus.Unrecorded
        };

        // Even if the device now gives different data for them, they cannot be counted as mismatches
        Dump.ReReadVerifyResult result =
            Verify(32, 8, Reader(medium, changed: new HashSet<ulong> { 3, 4, 20 }), Image(medium, statuses));

        Dump.FormatSectorRanges(result.Unverifiable, NONE).Should().Be("3-4, 20");
        result.Mismatched.Count.Should().Be(0);
    }

    [Test]
    public void SkippedSectorsAreNotVerifiable()
    {
        byte[] medium = Medium(32);

        Dump.ReReadVerifyResult result = Verify(32,
                                                8,
                                                Reader(medium, changed: new HashSet<ulong> { 10 }),
                                                Image(medium),
                                                static s => s is >= 9 and <= 11);

        Dump.FormatSectorRanges(result.Unverifiable, NONE).Should().Be("9-11");
        result.Mismatched.Count.Should().Be(0);
    }

    [Test]
    public void ImageFailingWholeGroupIsCheckedSectorBySector()
    {
        byte[] medium = Medium(16);

        Dump.ReReadImageHandler image = (ulong block, uint count, out byte[] buffer, out SectorStatus[] statuses) =>
        {
            statuses = null;
            buffer   = null;

            // Sector 6 is missing from the image, reading a group containing it fails
            if(block <= 6 && block + count > 6) return true;

            buffer = medium.AsSpan((int)(block * SECTOR_SIZE), (int)(count * SECTOR_SIZE)).ToArray();

            return false;
        };

        Dump.ReReadVerifyResult result = Verify(16, 8, Reader(medium, changed: new HashSet<ulong> { 2 }), image);

        Dump.FormatSectorRanges(result.Unverifiable, NONE).Should().Be("6");
        Dump.FormatSectorRanges(result.Mismatched,   NONE).Should().Be("2");
    }
}