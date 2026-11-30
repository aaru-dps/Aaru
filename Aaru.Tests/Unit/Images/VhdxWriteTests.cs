// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : VhdxWriteTests.cs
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

/// <summary>Checks that written VHDX images follow the MS-VHDX specification and read back</summary>
[TestFixture]
[Category("Unit")]
public class VhdxWriteTests
{
    [OneTimeSetUp]
    public void InitTest() => PluginBase.Init();

    [SetUp]
    public void SetUp() => _directory = Directory.CreateTempSubdirectory("aaru-vhdxw-").FullName;

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, true);

    const int    MIB        = 1048576;
    const ulong  DISK_SIZE  = 16 * MIB;
    const ulong  STATE_MASK = 7;
    const ulong  ZERO       = 2;
    const ulong  PRESENT    = 6;
    string       _directory;

    static readonly Dictionary<string, string> _oneMiBBlocks = new() { ["block_size"] = "1048576" };

    /// <summary>CRC-32C, bit by bit, independent of the implementation under test</summary>
    static uint Crc32C(ReadOnlySpan<byte> data, int checksumOffset)
    {
        uint crc = 0xFFFFFFFF;

        for(int i = 0; i < data.Length; i++)
        {
            crc ^= i >= checksumOffset && i < checksumOffset + 4 ? (byte)0 : data[i];

            for(int bit = 0; bit < 8; bit++) crc = (crc & 1) != 0 ? crc >> 1 ^ 0x82F63B78 : crc >> 1;
        }

        return ~crc;
    }

    static Vhdx Create(string path, uint sectorSize, bool dynamic)
    {
        Vhdx image = new();

        image.Create(path,
                     MediaType.GENERIC_HDD,
                     new Dictionary<string, string>(_oneMiBBlocks) { ["dynamic"] = dynamic.ToString() },
                     DISK_SIZE / sectorSize,
                     0,
                     0,
                     sectorSize)
             .Should()
             .BeTrue(image.ErrorMessage);

        return image;
    }

    /// <summary>
    ///     Writes a run at the start, a run crossing from the third to the fourth block, scattered sectors and zeros,
    ///     returning the expected contents of the disk
    /// </summary>
    static byte[] WriteImage(string path, uint sectorSize, bool dynamic)
    {
        Vhdx   image    = Create(path, sectorSize, dynamic);
        byte[] expected = new byte[DISK_SIZE];
        var    random   = new Random(644);

        void Write(ulong sector, uint count, bool zeros = false)
        {
            byte[] data = new byte[count * sectorSize];

            if(!zeros) random.NextBytes(data);

            image.WriteSectors(data, sector, false, count, new SectorStatus[count]).Should().BeTrue(image.ErrorMessage);
            data.CopyTo(expected, (long)(sector * sectorSize));
        }

        Write(0,                                    (uint)(256 * 1024 / sectorSize));
        Write((3 * MIB - 8192)   / sectorSize, (uint)(16384 / sectorSize));
        Write((9 * MIB + 4096)   / sectorSize, 1);
        Write((15 * MIB + 512 * 1024) / sectorSize, 1);

        // All zeros on a block never written must not allocate it
        Write((7 * MIB) / sectorSize, (uint)(65536 / sectorSize), true);

        image.Close().Should().BeTrue(image.ErrorMessage);

        return expected;
    }

    static Vhdx OpenImage(string path)
    {
        ZZZNoFilter filter = new();
        filter.Open(path).Should().Be(ErrorNumber.NoError);

        Vhdx image = new();
        image.Open(filter).Should().Be(ErrorNumber.NoError);

        return image;
    }

    [TestCase(512u,  true)]
    [TestCase(4096u, true)]
    [TestCase(512u,  false)]
    [TestCase(4096u, false)]
    public void WrittenImagesReadBack(uint sectorSize, bool dynamic)
    {
        string path     = Path.Combine(_directory, "test.vhdx");
        byte[] expected = WriteImage(path, sectorSize, dynamic);

        Vhdx image = OpenImage(path);
        image.Info.SectorSize.Should().Be(sectorSize);
        image.Info.Sectors.Should().Be(DISK_SIZE / sectorSize);

        image.ReadSectors(0, false, (uint)image.Info.Sectors, out byte[] buffer, out _)
             .Should()
             .Be(ErrorNumber.NoError);

        buffer.Should().Equal(expected);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void StructuresFollowTheSpecification(bool dynamic)
    {
        string path = Path.Combine(_directory, "test.vhdx");
        WriteImage(path, 512, dynamic);
        byte[] file = File.ReadAllBytes(path);

        Encoding.ASCII.GetString(file, 0, 8).Should().Be("vhdxfile");
        Encoding.Unicode.GetString(file, 8, 10).Should().Be("Aaru ");

        // Both headers valid, version 1, and the log empty
        ulong[] sequences = new ulong[2];

        for(int i = 0; i < 2; i++)
        {
            ReadOnlySpan<byte> header = file.AsSpan((i + 1) * 65536, 4096);
            Encoding.ASCII.GetString(header[..4]).Should().Be("head");
            BinaryPrimitives.ReadUInt32LittleEndian(header[4..]).Should().Be(Crc32C(header, 4));
            new Guid(header.Slice(48, 16)).Should().Be(Guid.Empty, "the log is empty");
            BinaryPrimitives.ReadUInt16LittleEndian(header[64..]).Should().Be(0);
            BinaryPrimitives.ReadUInt16LittleEndian(header[66..]).Should().Be(1);
            sequences[i] = BinaryPrimitives.ReadUInt64LittleEndian(header[8..]);
        }

        sequences[0].Should().NotBe(sequences[1]);

        // Both region tables valid and the same
        file.AsSpan(3 * 65536, 65536).SequenceEqual(file.AsSpan(4 * 65536, 65536)).Should().BeTrue();
        ReadOnlySpan<byte> regions = file.AsSpan(3 * 65536, 65536);
        Encoding.ASCII.GetString(regions[..4]).Should().Be("regi");
        BinaryPrimitives.ReadUInt32LittleEndian(regions[4..]).Should().Be(Crc32C(regions, 4));
        BinaryPrimitives.ReadUInt32LittleEndian(regions[8..]).Should().Be(2);

        long batOffset = 0, metadataOffset = 0;

        for(int i = 0; i < 2; i++)
        {
            ReadOnlySpan<byte> entry  = regions.Slice(16 + i * 32, 32);
            var                guid   = new Guid(entry[..16]);
            long               offset = (long)BinaryPrimitives.ReadUInt64LittleEndian(entry[16..]);

            (offset                                           % MIB).Should().Be(0);
            (BinaryPrimitives.ReadUInt32LittleEndian(entry[20..]) % MIB).Should().Be(0);
            BinaryPrimitives.ReadUInt32LittleEndian(entry[28..]).Should().Be(1, "both regions are required");

            if(guid == new Guid("2DC27766-F623-4200-9D64-115E9BFD4A08"))
                batOffset = offset;
            else if(guid == new Guid("8B7CA206-4790-4B9A-B8FE-575F050F886E")) metadataOffset = offset;
        }

        batOffset.Should().BeGreaterThan(0);
        metadataOffset.Should().BeGreaterThan(0);

        // Five metadata items, all required
        Encoding.ASCII.GetString(file, (int)metadataOffset, 8).Should().Be("metadata");
        BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan((int)metadataOffset + 10)).Should().Be(5);

        for(int i = 0; i < 5; i++)
        {
            (BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan((int)metadataOffset + 32 + i * 32 + 24)) & 4)
               .Should()
               .Be(4u);
        }

        // Blocks 0, 2, 3, 9 and 15 were written, the zeros in block 7 did not allocate it
        HashSet<long> offsets = [];
        int[]         written = [0, 2, 3, 9, 15];

        for(int block = 0; block < 16; block++)
        {
            ulong entry  = BinaryPrimitives.ReadUInt64LittleEndian(file.AsSpan((int)batOffset + block * 8));
            long  offset = (long)(entry & 0xFFFFFFFFFFF00000);

            (entry & 0xFFFF8).Should().Be(0, "reserved bits are zero");

            if(dynamic && !written.Contains(block))
            {
                (entry & STATE_MASK).Should().Be(ZERO, "block {0} was never written", block);

                continue;
            }

            (entry & STATE_MASK).Should().Be(PRESENT, "block {0}", block);
            offset.Should().BeGreaterThan(metadataOffset);
            (offset + MIB).Should().BeLessThanOrEqualTo(file.LongLength);
            offsets.Add(offset).Should().BeTrue("block {0} has its own place", block);
        }
    }

    [Test]
    public void RewritingABlockThatLeftTheCacheKeepsTheRest()
    {
        string path  = Path.Combine(_directory, "test.vhdx");
        Vhdx   image = Create(path, 512, true);
        byte[] first = new byte[1024];
        byte[] other = new byte[512];
        new Random(1).NextBytes(first);
        new Random(2).NextBytes(other);

        image.WriteSectors(first, 0, false, 2, new SectorStatus[2]).Should().BeTrue();
        image.WriteSector(other, 5000, false, SectorStatus.Dumped).Should().BeTrue();
        image.WriteSector(other, 1, false, SectorStatus.Dumped).Should().BeTrue();
        image.Close().Should().BeTrue();

        OpenImage(path).ReadSectors(0, false, 2, out byte[] buffer, out _).Should().Be(ErrorNumber.NoError);
        buffer.AsSpan(0, 512).SequenceEqual(first.AsSpan(0, 512)).Should().BeTrue();
        buffer.AsSpan(512).SequenceEqual(other).Should().BeTrue();
    }

    [TestCase("524288",    512u,  32768UL,           "block size under 1 MiB")]
    [TestCase("3145728",   512u,  32768UL,           "block size not a power of two")]
    [TestCase("536870912", 512u,  32768UL,           "block size over 256 MiB")]
    [TestCase("1048576",   1024u, 32768UL,           "sector size")]
    [TestCase("1048576",   512u,  137438953473UL,    "over 64 TiB")]
    public void InvalidParametersAreRefused(string blockSize, uint sectorSize, ulong sectors, string reason)
    {
        new Vhdx().Create(Path.Combine(_directory, "invalid.vhdx"),
                          MediaType.GENERIC_HDD,
                          new Dictionary<string, string> { ["block_size"] = blockSize },
                          sectors,
                          0,
                          0,
                          sectorSize)
                  .Should()
                  .BeFalse(reason);
    }
}