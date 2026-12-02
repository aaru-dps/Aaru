// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : QcowWriteTests.cs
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

/// <summary>Checks that written QCOW images are laid out as QEMU's qcow driver creates them</summary>
[TestFixture]
[Category("Unit")]
public class QcowWriteTests
{
    [OneTimeSetUp]
    public void InitTest() => PluginBase.Init();

    [SetUp]
    public void SetUp() => _directory = Directory.CreateTempSubdirectory("aaru-qcow-").FullName;

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, true);

    /// <summary>64 MiB, spanning 32 L2 tables of 2 MiB each</summary>
    const ulong SECTORS = 131072;
    string _directory;

    /// <summary>Writes an image with a contiguous run and scattered sectors, returning what was written</summary>
    static Dictionary<ulong, byte[]> WriteImage(string path)
    {
        Qcow image = new();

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
    public void LayoutMatchesQemu()
    {
        string path = Path.Combine(_directory, "test.qcow");
        WriteImage(path);
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        byte[] file = File.ReadAllBytes(path);

        BinaryPrimitives.ReadUInt32BigEndian(file).Should().Be(0x514649FB);
        BinaryPrimitives.ReadUInt32BigEndian(file.AsSpan(4)).Should().Be(1);
        BinaryPrimitives.ReadUInt64BigEndian(file.AsSpan(8)).Should().Be(0, "there is no backing file");
        BinaryPrimitives.ReadUInt32BigEndian(file.AsSpan(36)).Should().Be(0, "there is no encryption");

        // Seconds since the Unix epoch, in UTC
        long mtime = BinaryPrimitives.ReadUInt32BigEndian(file.AsSpan(20));
        mtime.Should().BeInRange(now - 60, now);

        ulong size        = BinaryPrimitives.ReadUInt64BigEndian(file.AsSpan(24));
        int   clusterBits = file[32];
        int   l2Bits      = file[33];
        ulong l1Offset    = BinaryPrimitives.ReadUInt64BigEndian(file.AsSpan(40));

        // Same defaults as qcow_co_create
        size.Should().Be(SECTORS * 512);
        clusterBits.Should().Be(12);
        l2Bits.Should().Be(9);
        l1Offset.Should().Be(48);

        int   clusterSize = 1 << clusterBits;
        int   shift       = clusterBits + l2Bits;
        ulong l1Size      = (size + (1UL << shift) - 1) >> shift;
        long  firstFree   = ((long)l1Offset + ((long)l1Size * 8) + clusterSize - 1) / clusterSize * clusterSize;

        HashSet<ulong> used     = [];
        int            l2Tables = 0;

        void MarkUsed(ulong offset, string what)
        {
            (offset % (ulong)clusterSize).Should().Be(0, "{0} must be cluster aligned", what);
            ((long)offset).Should().BeGreaterThanOrEqualTo(firstFree, "{0} must be after the L1 table", what);
            ((long)offset + clusterSize).Should().BeLessThanOrEqualTo(file.LongLength, "{0} must be in the file", what);
            used.Add(offset).Should().BeTrue("{0} must be referenced only once", what);
        }

        for(ulong i = 0; i < l1Size; i++)
        {
            ulong l2Offset = BinaryPrimitives.ReadUInt64BigEndian(file.AsSpan((int)(l1Offset + (i * 8))));

            if(l2Offset == 0) continue;

            l2Tables++;
            MarkUsed(l2Offset, $"L2 table {i}");

            for(int j = 0; j < 1 << l2Bits; j++)
            {
                ulong dataOffset = BinaryPrimitives.ReadUInt64BigEndian(file.AsSpan((int)l2Offset + (j * 8)));

                if(dataOffset == 0) continue;

                MarkUsed(dataOffset, $"data cluster {j} of L2 table {i}");
            }
        }

        l2Tables.Should().BeGreaterThan(1);

        // Nothing is allocated that no table points to
        used.Count.Should().Be((int)((file.LongLength - firstFree) / clusterSize));
    }

    [Test]
    public void WrittenSectorsReadBack()
    {
        string                    path    = Path.Combine(_directory, "test.qcow");
        Dictionary<ulong, byte[]> written = WriteImage(path);

        ZZZNoFilter filter = new();
        filter.Open(path).Should().Be(ErrorNumber.NoError);

        Qcow image = new();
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
    public void EmptyImageHasL1TablePaddedToSectorsAndReadsBack()
    {
        string path  = Path.Combine(_directory, "empty.qcow");
        Qcow   image = new();

        // 32 MiB, 16 L1 entries, 128 bytes of L1 table
        image.Create(path, MediaType.GENERIC_HDD, new Dictionary<string, string>(), 65536, 0, 0, 512)
             .Should()
             .BeTrue(image.ErrorMessage);

        image.Close().Should().BeTrue(image.ErrorMessage);

        // As qcow_co_create, the L1 table is written in whole 512-byte sectors after the 48-byte header
        byte[] file = File.ReadAllBytes(path);
        file.LongLength.Should().Be(48 + 512);
        file.AsSpan(48).ToArray().Should().OnlyContain(static b => b == 0);

        ZZZNoFilter filter = new();
        filter.Open(path).Should().Be(ErrorNumber.NoError);

        Qcow reader = new();
        reader.Identify(filter).Should().BeTrue();
        reader.Open(filter).Should().Be(ErrorNumber.NoError);
        reader.ReadSector(65535, false, out byte[] buffer, out _).Should().Be(ErrorNumber.NoError);
        buffer.Should().OnlyContain(static b => b == 0);
    }

    [Test]
    public void ImagesWithUnpaddedL1TableAreRead()
    {
        string path  = Path.Combine(_directory, "unpadded.qcow");
        Qcow   image = new();

        image.Create(path, MediaType.GENERIC_HDD, new Dictionary<string, string>(), 65536, 0, 0, 512)
             .Should()
             .BeTrue(image.ErrorMessage);

        image.Close().Should().BeTrue(image.ErrorMessage);

        // As written by earlier versions, header and L1 table only, under 512 bytes
        using(FileStream fs = new(path, FileMode.Open, FileAccess.ReadWrite)) fs.SetLength(48 + 16 * 8);

        ZZZNoFilter filter = new();
        filter.Open(path).Should().Be(ErrorNumber.NoError);

        Qcow reader = new();
        reader.Identify(filter).Should().BeTrue();
        reader.Open(filter).Should().Be(ErrorNumber.NoError);
        reader.ReadSector(0, false, out byte[] buffer, out _).Should().Be(ErrorNumber.NoError);
        buffer.Should().OnlyContain(static b => b == 0);
    }
}