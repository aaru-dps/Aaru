// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : ParallelsTests.cs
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
using System.Text;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.Core;
using Aaru.Filters;
using Aaru.Images;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Images;

/// <summary>Checks Parallels images against QEMU's format specification (docs/interop/parallels.rst)</summary>
[TestFixture]
[Category("Unit")]
public class ParallelsTests
{
    [OneTimeSetUp]
    public void InitTest() => PluginBase.Init();

    [SetUp]
    public void SetUp() => _directory = Directory.CreateTempSubdirectory("aaru-hdd-").FullName;

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, true);

    const int    SECTOR          = 512;
    const uint   CLUSTER_SECTORS = 2048;
    const ulong  SECTORS         = 16384;
    const uint   CLOSED          = 0x312E3276;
    string       _directory;

    static Parallels Create(string path, ulong sectors)
    {
        Parallels image = new();

        image.Create(path, MediaType.GENERIC_HDD, new Dictionary<string, string>(), sectors, 0, 0, SECTOR)
             .Should()
             .BeTrue(image.ErrorMessage);

        return image;
    }

    static Parallels OpenImage(string path, ErrorNumber expected = ErrorNumber.NoError)
    {
        ZZZNoFilter filter = new();
        filter.Open(path).Should().Be(ErrorNumber.NoError);

        Parallels image = new();
        image.Open(filter).Should().Be(expected);

        return image;
    }

    /// <summary>
    ///     Writes a run crossing a cluster boundary, scattered sectors, zeros and a sector at the start of the last
    ///     cluster, returning the expected disk contents
    /// </summary>
    static byte[] WriteImage(string path)
    {
        Parallels image    = Create(path, SECTORS);
        byte[]    expected = new byte[SECTORS * SECTOR];
        var       random   = new Random(644);

        void Write(ulong sector, uint count, bool zeros = false)
        {
            byte[] data = new byte[count * SECTOR];

            if(!zeros) random.NextBytes(data);

            image.WriteSectors(data, sector, false, count, new SectorStatus[count]).Should().BeTrue(image.ErrorMessage);
            data.CopyTo(expected, (long)(sector * SECTOR));
        }

        Write(0,     300);
        Write(4000,  200);
        Write(9000,  1);
        Write(6200,  64, true);
        Write(14337, 2);

        image.Close().Should().BeTrue(image.ErrorMessage);

        return expected;
    }

    [Test]
    public void WrittenImageReadsBack()
    {
        string path     = Path.Combine(_directory, "test.hdd");
        byte[] expected = WriteImage(path);

        Parallels image = OpenImage(path);
        image.Info.Sectors.Should().Be(SECTORS);

        image.ReadSectors(0, false, (uint)SECTORS, out byte[] buffer, out _).Should().Be(ErrorNumber.NoError);
        buffer.Should().Equal(expected);
    }

    [Test]
    public void WrittenImageFollowsTheSpecification()
    {
        string path = Path.Combine(_directory, "test.hdd");
        WriteImage(path);
        byte[] file = File.ReadAllBytes(path);

        Encoding.ASCII.GetString(file, 0, 16).Should().Be("WithoutFreeSpace");
        BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(16)).Should().Be(2);
        BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(28)).Should().Be(CLUSTER_SECTORS);
        BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(32)).Should().Be(8);
        BinaryPrimitives.ReadUInt64LittleEndian(file.AsSpan(36)).Should().Be(SECTORS);
        BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(44)).Should().Be(CLOSED);

        // In sectors, aligned to the cluster size and after the header and BAT
        uint dataOffset = BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(48));
        (dataOffset % CLUSTER_SECTORS).Should().Be(0);
        ((long)dataOffset * SECTOR).Should().BeGreaterThanOrEqualTo(64 + 8 * 4);

        // Clusters 0, 1, 2, 4 and 7 have data, the zeros alone did not allocate cluster 3
        HashSet<uint> offsets   = [];
        int[]         allocated = [0, 1, 2, 4, 7];

        for(int i = 0; i < 8; i++)
        {
            uint offset = BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(64 + i * 4));

            if(Array.IndexOf(allocated, i) < 0)
            {
                offset.Should().Be(0, "cluster {0} was not written", i);

                continue;
            }

            offset.Should().BeGreaterThanOrEqualTo(dataOffset);
            ((offset - dataOffset) % CLUSTER_SECTORS).Should().Be(0);
            ((long)(offset + CLUSTER_SECTORS) * SECTOR).Should().BeLessThanOrEqualTo(file.LongLength,
                "cluster {0} must be inside the file", i);
            offsets.Add(offset).Should().BeTrue();
        }
    }

    [Test]
    public void DisksOf2TiBOrMoreUseTheExtendedFormat()
    {
        const ulong sectors = (1UL << 32) + 4096;
        string      path    = Path.Combine(_directory, "big.hdd");
        Parallels   image   = Create(path, sectors);
        byte[]      first   = new byte[SECTOR];
        byte[]      last    = new byte[SECTOR];
        Array.Fill(first, (byte)0xA5);
        Array.Fill(last,  (byte)0x5A);

        image.WriteSector(first, 0,           false, SectorStatus.Dumped).Should().BeTrue();
        image.WriteSector(last,  sectors - 1, false, SectorStatus.Dumped).Should().BeTrue();
        image.Close().Should().BeTrue();

        byte[] header = new byte[64];

        using(FileStream fs = File.OpenRead(path))
            fs.ReadExactly(header);


        Encoding.ASCII.GetString(header, 0, 16).Should().Be("WithouFreSpacExt");
        BinaryPrimitives.ReadUInt64LittleEndian(header.AsSpan(36)).Should().Be(sectors);

        Parallels written = OpenImage(path);
        written.Info.Sectors.Should().Be(sectors);
        written.ReadSector(0, false, out byte[] buffer, out _).Should().Be(ErrorNumber.NoError);
        buffer.Should().Equal(first);
        written.ReadSector(sectors - 1, false, out buffer, out _).Should().Be(ErrorNumber.NoError);
        buffer.Should().Equal(last);
    }

    [Test]
    public void ZerosOverWrittenSectorsClearThem()
    {
        string    path  = Path.Combine(_directory, "zeros.hdd");
        Parallels image = Create(path, SECTORS);
        byte[]    data  = new byte[4 * SECTOR];
        new Random(1).NextBytes(data);

        image.WriteSectors(data,                  0, false, 4, new SectorStatus[4]).Should().BeTrue();
        image.WriteSectors(new byte[2 * SECTOR], 1, false, 2, new SectorStatus[2]).Should().BeTrue();
        image.WriteSector(new byte[SECTOR], 3, false, SectorStatus.Dumped).Should().BeTrue();
        image.Close().Should().BeTrue();

        Array.Clear(data, SECTOR, 3 * SECTOR);
        OpenImage(path).ReadSectors(0, false, 4, out byte[] buffer, out _).Should().Be(ErrorNumber.NoError);
        buffer.Should().Equal(data);
    }

    /// <summary>Writes a header and a BAT with no clusters allocated</summary>
    string WriteHeader(string magic,    uint version, uint heads, uint cylinders, uint clusterSectors, uint batEntries,
                       ulong sectors)
    {
        byte[] file = new byte[Math.Max(4096, 64 + batEntries * 4)];
        Encoding.ASCII.GetBytes(magic).CopyTo(file, 0);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(16), version);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(20), heads);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(24), cylinders);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(28), clusterSectors);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(32), batEntries);
        BinaryPrimitives.WriteUInt64LittleEndian(file.AsSpan(36), sectors);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(44), CLOSED);

        string path = Path.Combine(_directory, "header.hdd");
        File.WriteAllBytes(path, file);

        return path;
    }

    [Test]
    public void SmallDisksWithoutCylindersOpen()
    {
        // QEMU writes 0 cylinders for disks under 256 KiB
        Parallels image = OpenImage(WriteHeader("WithouFreSpacExt", 2, 16, 0, CLUSTER_SECTORS, 1, 200));
        image.Info.Sectors.Should().Be(200);
        image.ReadSector(199, false, out byte[] buffer, out _).Should().Be(ErrorNumber.NoError);
        buffer.Should().OnlyContain(static b => b == 0);
    }

    [Test]
    public void OldFormatUsesOnlyTheLow32BitsOfTheSectorCount()
    {
        OpenImage(WriteHeader("WithoutFreeSpace", 2, 16, 20, CLUSTER_SECTORS, 1, 0xDEAD000000000000 | 1000))
           .Info.Sectors.Should()
           .Be(1000);
    }

    [TestCase(3u, CLUSTER_SECTORS, 8u, "version")]
    [TestCase(2u, 0u,              8u, "cluster size")]
    [TestCase(2u, CLUSTER_SECTORS, 7u, "BAT too small")]
    public void InvalidHeadersAreRefused(uint version, uint clusterSectors, uint batEntries, string reason)
    {
        string path = WriteHeader("WithoutFreeSpace", version, 16, 16, clusterSectors, batEntries, SECTORS);

        ZZZNoFilter filter = new();
        filter.Open(path).Should().Be(ErrorNumber.NoError);
        new Parallels().Open(filter).Should().NotBe(ErrorNumber.NoError, reason);
    }
}