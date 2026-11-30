// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Qcow2WriteTests.cs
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
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.Core;
using Aaru.Filters;
using Aaru.Images;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Images;

/// <summary>Checks that written QCOW2/QCOW3 images have consistent refcounts and flags, as qemu-img check expects</summary>
[TestFixture]
[Category("Unit")]
public class Qcow2WriteTests
{
    [OneTimeSetUp]
    public void InitTest() => PluginBase.Init();

    [SetUp]
    public void SetUp() => _directory = Directory.CreateTempSubdirectory("aaru-qcow2-").FullName;

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, true);

    /// <summary>2 GiB, spanning four L2 tables with 64 KiB clusters</summary>
    const ulong SECTORS = 4194304;
    const ulong COPIED  = 0x8000000000000000;
    const ulong OFFSET  = 0x00FFFFFFFFFFFE00;
    string      _directory;

    /// <summary>Writes an image with a contiguous run and scattered sectors, returning what was written</summary>
    static Dictionary<ulong, byte[]> WriteImage(string path)
    {
        Qcow2 image = new();

        image.Create(path, MediaType.GENERIC_HDD, new Dictionary<string, string>(), SECTORS, 0, 0, 512)
             .Should()
             .BeTrue(image.ErrorMessage);

        Dictionary<ulong, byte[]> written = [];
        Random                    random  = new(644);

        for(ulong sector = 0; sector < 1000; sector++) written[sector] = null;

        for(int i = 0; i < 300; i++) written[(ulong)random.NextInt64((long)SECTORS)] = null;

        foreach(ulong sector in (List<ulong>)[..written.Keys])
        {
            byte[] data = new byte[512];
            random.NextBytes(data);
            written[sector] = data;

            image.WriteSector(data, sector, false, SectorStatus.Dumped).Should().BeTrue(image.ErrorMessage);
        }

        image.Close().Should().BeTrue(image.ErrorMessage);

        return written;
    }

    [TestCase(".qcow2", 2u)]
    [TestCase(".qcow3", 3u)]
    public void RefcountsAndFlagsAreConsistent(string extension, uint version)
    {
        string path = Path.Combine(_directory, "test" + extension);
        WriteImage(path);

        byte[] file = File.ReadAllBytes(path);

        BinaryPrimitives.ReadUInt32BigEndian(file.AsSpan(4)).Should().Be(version);

        int   clusterSize         = 1 << (int)BinaryPrimitives.ReadUInt32BigEndian(file.AsSpan(20));
        uint  l1Size              = BinaryPrimitives.ReadUInt32BigEndian(file.AsSpan(36));
        ulong l1Offset            = BinaryPrimitives.ReadUInt64BigEndian(file.AsSpan(40));
        ulong refcountTableOffset = BinaryPrimitives.ReadUInt64BigEndian(file.AsSpan(48));
        uint  refcountTableSize   = BinaryPrimitives.ReadUInt32BigEndian(file.AsSpan(56));

        if(version == 3) BinaryPrimitives.ReadUInt32BigEndian(file.AsSpan(96)).Should().Be(4);

        (file.LongLength % clusterSize).Should().Be(0);

        long fileClusters  = file.LongLength / clusterSize;
        int  blockEntries  = clusterSize / 2;
        long tableEntries  = refcountTableSize * clusterSize / 8;
        long checkedCounts = 0;

        // Every cluster in the file is used exactly once, and nothing past its end is referenced
        for(long t = 0; t < tableEntries; t++)
        {
            ulong block = BinaryPrimitives.ReadUInt64BigEndian(file.AsSpan((int)(refcountTableOffset + (ulong)(t * 8))));

            if(block == 0)
            {
                (t * blockEntries).Should().BeGreaterThanOrEqualTo(fileClusters, "clusters {0} onwards need a block", t);

                continue;
            }

            ((long)block % clusterSize).Should().Be(0);
            ((long)block).Should().BeLessThan(file.LongLength);

            for(int e = 0; e < blockEntries; e++)
            {
                long   cluster  = (t * blockEntries) + e;
                ushort refcount = BinaryPrimitives.ReadUInt16BigEndian(file.AsSpan((int)block + (e * 2)));

                refcount.Should().Be(cluster < fileClusters ? (ushort)1 : (ushort)0, "refcount of cluster {0}", cluster);

                if(cluster < fileClusters) checkedCounts++;
            }
        }

        checkedCounts.Should().Be(fileClusters);

        // Allocated L1 and L2 entries point to clusters with a refcount of one, so they must have the copied flag
        int l2Tables = 0;

        for(uint i = 0; i < l1Size; i++)
        {
            ulong l1Entry = BinaryPrimitives.ReadUInt64BigEndian(file.AsSpan((int)(l1Offset + (i * 8))));

            if(l1Entry == 0) continue;

            l2Tables++;
            (l1Entry & COPIED).Should().Be(COPIED, "L1 entry {0}", i);

            int l2Offset = (int)(l1Entry & OFFSET);

            for(int j = 0; j < clusterSize / 8; j++)
            {
                ulong l2Entry = BinaryPrimitives.ReadUInt64BigEndian(file.AsSpan(l2Offset + (j * 8)));

                if(l2Entry == 0) continue;

                (l2Entry & COPIED).Should().Be(COPIED, "L2 entry {0} of table {1}", j, i);
            }
        }

        l2Tables.Should().BeGreaterThan(1);
    }

    [TestCase(".qcow2")]
    [TestCase(".qcow3")]
    public void WrittenSectorsReadBack(string extension)
    {
        string                    path    = Path.Combine(_directory, "test" + extension);
        Dictionary<ulong, byte[]> written = WriteImage(path);

        ZZZNoFilter filter = new();
        filter.Open(path).Should().Be(ErrorNumber.NoError);

        Qcow2 image = new();
        image.Open(filter).Should().Be(ErrorNumber.NoError);

        foreach(KeyValuePair<ulong, byte[]> sector in written)
        {
            image.ReadSector(sector.Key, false, out byte[] buffer, out _).Should().Be(ErrorNumber.NoError);
            buffer.Should().Equal(sector.Value, "sector {0}", sector.Key);
        }

        image.ReadSector(1000, false, out byte[] empty, out _).Should().Be(ErrorNumber.NoError);
        empty.Should().OnlyContain(static b => b == 0);
    }
}