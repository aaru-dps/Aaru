// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : QedWriteTests.cs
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
using System.Numerics;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.Core;
using Aaru.Filters;
using Aaru.Images;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Images;

/// <summary>Checks that written QED images meet the invariants of QEMU's qed-check</summary>
[TestFixture]
[Category("Unit")]
public class QedWriteTests
{
    [OneTimeSetUp]
    public void InitTest() => PluginBase.Init();

    [SetUp]
    public void SetUp() => _directory = Directory.CreateTempSubdirectory("aaru-qed-").FullName;

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, true);

    /// <summary>8 GiB, spanning four L2 tables of 2 GiB each</summary>
    const ulong SECTORS = 16777216;
    /// <summary>Maximum QEMU accepts with 64 KiB clusters and 4 cluster tables, in sectors</summary>
    const ulong MAX_SECTORS = 32768UL * 32768 * 65536 / 512;
    string _directory;

    /// <summary>Writes an image with a contiguous run and scattered sectors, returning what was written</summary>
    static Dictionary<ulong, byte[]> WriteImage(string path)
    {
        Qed image = new();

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

    [Test]
    public void ClustersAreReferencedOnceWithoutLeaks()
    {
        string path = Path.Combine(_directory, "test.qed");
        WriteImage(path);

        byte[] file = File.ReadAllBytes(path);

        BinaryPrimitives.ReadUInt32LittleEndian(file).Should().Be(0x00444551);

        uint  clusterSize = BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(4));
        uint  tableSize   = BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(8));
        uint  headerSize  = BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(12));
        ulong features    = BinaryPrimitives.ReadUInt64LittleEndian(file.AsSpan(16));
        ulong l1Offset    = BinaryPrimitives.ReadUInt64LittleEndian(file.AsSpan(40));
        ulong imageSize   = BinaryPrimitives.ReadUInt64LittleEndian(file.AsSpan(48));

        // Header is 64 bytes and the rest of the header cluster is unused
        file.AsSpan(64, (int)(headerSize * clusterSize) - 64).ToArray().Should().OnlyContain(static b => b == 0);

        features.Should().Be(0);
        BitOperations.IsPow2(clusterSize).Should().BeTrue();
        clusterSize.Should().BeInRange(4096u, 67108864u);
        BitOperations.IsPow2(tableSize).Should().BeTrue();
        tableSize.Should().BeInRange(1u, 16u);

        ulong tableEntries = (ulong)tableSize * clusterSize / 8;

        imageSize.Should().Be(SECTORS * 512);
        imageSize.Should().BeLessThanOrEqualTo(tableEntries * tableEntries * clusterSize);

        (file.LongLength % clusterSize).Should().Be(0);

        long   fileClusters = file.LongLength / clusterSize;
        bool[] used         = new bool[fileClusters];

        // Same rules as qed_check_cluster_offset and qed_check_table_offset
        void MarkUsed(ulong offset, uint clusters, string what)
        {
            (offset % clusterSize).Should().Be(0, "{0} must be cluster aligned", what);
            offset.Should().BeGreaterThanOrEqualTo((ulong)headerSize * clusterSize, "{0} must be after the header", what);

            for(uint i = 0; i < clusters; i++)
            {
                long cluster = (long)(offset / clusterSize) + i;

                cluster.Should().BeLessThan(fileClusters, "{0} must be inside the file", what);
                used[cluster].Should().BeFalse("cluster {0} of {1} is already referenced", cluster, what);
                used[cluster] = true;
            }
        }

        MarkUsed(l1Offset, tableSize, "L1 table");

        int l2Tables = 0;

        for(ulong i = 0; i < tableEntries; i++)
        {
            ulong l2Offset = BinaryPrimitives.ReadUInt64LittleEndian(file.AsSpan((int)(l1Offset + i * 8)));

            if(l2Offset == 0) continue;

            l2Tables++;
            MarkUsed(l2Offset, tableSize, $"L2 table {i}");

            for(ulong j = 0; j < tableEntries; j++)
            {
                ulong dataOffset = BinaryPrimitives.ReadUInt64LittleEndian(file.AsSpan((int)(l2Offset + j * 8)));

                if(dataOffset is 0 or 1) continue;

                MarkUsed(dataOffset, 1, $"data cluster {j} of L2 table {i}");
            }
        }

        l2Tables.Should().BeGreaterThan(1);

        // Same rule as qed_check_for_leaks
        for(long cluster = headerSize; cluster < fileClusters; cluster++)
            used[cluster].Should().BeTrue("cluster {0} is leaked", cluster);
    }

    [Test]
    public void WrittenSectorsReadBack()
    {
        string                    path    = Path.Combine(_directory, "test.qed");
        Dictionary<ulong, byte[]> written = WriteImage(path);

        ZZZNoFilter filter = new();
        filter.Open(path).Should().Be(ErrorNumber.NoError);

        Qed image = new();
        image.Open(filter).Should().Be(ErrorNumber.NoError);
        image.Info.Sectors.Should().Be(SECTORS);

        foreach(KeyValuePair<ulong, byte[]> sector in written)
        {
            image.ReadSector(sector.Key, false, out byte[] buffer, out _).Should().Be(ErrorNumber.NoError);
            buffer.Should().Equal(sector.Value, "sector {0}", sector.Key);
        }

        image.ReadSector(1000, false, out byte[] empty, out _).Should().Be(ErrorNumber.NoError);
        empty.Should().OnlyContain(static b => b == 0);
    }

    [Test]
    public void ImagesLargerThanQemuMaximumAreRefused()
    {
        Qed tooLarge = new();

        tooLarge.Create(Path.Combine(_directory, "large.qed"),
                        MediaType.GENERIC_HDD,
                        new Dictionary<string, string>(),
                        MAX_SECTORS + 1,
                        0,
                        0,
                        512)
                .Should()
                .BeFalse();

        Qed maximum = new();

        maximum.Create(Path.Combine(_directory, "max.qed"),
                       MediaType.GENERIC_HDD,
                       new Dictionary<string, string>(),
                       MAX_SECTORS,
                       0,
                       0,
                       512)
               .Should()
               .BeTrue(maximum.ErrorMessage);

        maximum.Close().Should().BeTrue(maximum.ErrorMessage);
    }
}