// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : VhdTests.cs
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

/// <summary>Checks VHD images against the way QEMU and VirtualBox read and write them</summary>
[TestFixture]
[Category("Unit")]
public class VhdTests
{
    [OneTimeSetUp]
    public void InitTest() => PluginBase.Init();

    [SetUp]
    public void SetUp() => _directory = Directory.CreateTempSubdirectory("aaru-vhd-").FullName;

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, true);

    const int    SECTOR     = 512;
    const int    BLOCK_SIZE = 2097152;
    const int    BAT_OFFSET = 1536;
    const ulong  UNUSED     = 0xFFFFFFFFFFFFFFFF;
    const uint   FREE       = 0xFFFFFFFF;
    const string COOKIE     = "conectix";
    string       _directory;

    static uint Checksum(ReadOnlySpan<byte> data)
    {
        uint sum = 0;

        foreach(byte b in data) sum += b;

        return ~sum;
    }

    static byte[] Footer(ulong size, uint type, string creator = "test")
    {
        byte[] footer = new byte[SECTOR];
        Encoding.ASCII.GetBytes(COOKIE).CopyTo(footer, 0);
        BinaryPrimitives.WriteUInt32BigEndian(footer.AsSpan(0x08), 2);
        BinaryPrimitives.WriteUInt32BigEndian(footer.AsSpan(0x0C), 0x00010000);
        BinaryPrimitives.WriteUInt64BigEndian(footer.AsSpan(0x10), type == 2 ? UNUSED : 512);
        Encoding.ASCII.GetBytes(creator).CopyTo(footer, 0x1C);
        Encoding.ASCII.GetBytes("Wi2k").CopyTo(footer, 0x24);
        BinaryPrimitives.WriteUInt64BigEndian(footer.AsSpan(0x28), size);
        BinaryPrimitives.WriteUInt64BigEndian(footer.AsSpan(0x30), size);
        BinaryPrimitives.WriteUInt32BigEndian(footer.AsSpan(0x3C), type);
        Guid.NewGuid().ToByteArray(true).CopyTo(footer, 0x44);
        BinaryPrimitives.WriteUInt32BigEndian(footer.AsSpan(0x40), Checksum(footer));

        return footer;
    }

    static byte[] DynamicHeader(uint entries)
    {
        byte[] header = new byte[1024];
        Encoding.ASCII.GetBytes("cxsparse").CopyTo(header, 0);
        BinaryPrimitives.WriteUInt64BigEndian(header.AsSpan(0x08), UNUSED);
        BinaryPrimitives.WriteUInt64BigEndian(header.AsSpan(0x10), BAT_OFFSET);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(0x18), 0x00010000);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(0x1C), entries);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(0x20), BLOCK_SIZE);

        return header;
    }

    static void FixDynamicChecksum(byte[] header)
    {
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(0x24), 0);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(0x24), Checksum(header));
    }

    /// <summary>Writes a dynamic or differencing image whose blocks are at the given file offsets</summary>
    static void WriteDynamic(string path, byte[] footer, byte[] header, uint[] bat,
                             Dictionary<long, (byte[] bitmap, byte[] data)> blocks, long footerOffset)
    {
        FixDynamicChecksum(header);

        using FileStream fs = new(path, FileMode.CreateNew);
        fs.SetLength(footerOffset + SECTOR);
        fs.Write(footer);
        fs.Write(header);

        Span<byte> be = stackalloc byte[4];

        foreach(uint entry in bat)
        {
            BinaryPrimitives.WriteUInt32BigEndian(be, entry);
            fs.Write(be);
        }

        foreach(KeyValuePair<long, (byte[] bitmap, byte[] data)> block in blocks)
        {
            fs.Position = block.Key;
            fs.Write(block.Value.bitmap);
            fs.Write(block.Value.data);
        }

        fs.Position = footerOffset;
        fs.Write(footer);
    }

    static byte[] Random(int length, int seed)
    {
        byte[] data = new byte[length];
        new Random(seed).NextBytes(data);

        return data;
    }

    static Vhd OpenImage(string path, ErrorNumber expected = ErrorNumber.NoError)
    {
        ZZZNoFilter filter = new();
        filter.Open(path).Should().Be(ErrorNumber.NoError);

        Vhd image = new();
        image.Open(filter).Should().Be(expected);

        return image;
    }

    static byte[] ReadAll(Vhd image)
    {
        image.ReadSectors(0, false, (uint)image.Info.Sectors, out byte[] buffer, out _)
             .Should()
             .Be(ErrorNumber.NoError);

        return buffer;
    }

    static Vhd CreateImage(string path, ulong sectors)
    {
        Vhd image = new();

        image.Create(path, MediaType.GENERIC_HDD, new Dictionary<string, string>(), sectors, 0, 0, SECTOR)
             .Should()
             .BeTrue(image.ErrorMessage);

        return image;
    }

    [Test]
    public void BlocksPastFourGiBInTheFileAreRead()
    {
        const long far  = 4831838208; // 4.5 GiB
        const long near = 2048;
        byte[]     full = new byte[SECTOR];
        Array.Fill(full, (byte)0xFF);

        byte[] farData  = Random(BLOCK_SIZE, 1);
        byte[] nearData = Random(BLOCK_SIZE, 2);
        string path     = Path.Combine(_directory, "far.vhd");

        WriteDynamic(path,
                     Footer(4 * BLOCK_SIZE, 3),
                     DynamicHeader(4),
                     [FREE, (uint)(far / SECTOR), FREE, (uint)(near / SECTOR)],
                     new Dictionary<long, (byte[] bitmap, byte[] data)>
                     {
                         [far]  = (full, farData),
                         [near] = (full, nearData)
                     },
                     far + SECTOR + BLOCK_SIZE);

        byte[] expected = new byte[4 * BLOCK_SIZE];
        farData.CopyTo(expected, BLOCK_SIZE);
        nearData.CopyTo(expected, 3 * BLOCK_SIZE);

        ReadAll(OpenImage(path)).Should().Equal(expected);
    }

    [Test]
    public void DifferencingImageReadsParentThroughLittleEndianLocator()
    {
        byte[] parentData = Random(4 * BLOCK_SIZE, 3);
        Vhd    parent     = CreateImage(Path.Combine(_directory, "parent.vhd"), 4 * BLOCK_SIZE / SECTOR);

        parent.WriteSectors(parentData, 0, false, 4 * BLOCK_SIZE / SECTOR, new SectorStatus[4 * BLOCK_SIZE / SECTOR])
              .Should()
              .BeTrue(parent.ErrorMessage);

        parent.Close().Should().BeTrue(parent.ErrorMessage);

        // Only even sectors of the first block are in the child, the other blocks are not allocated
        byte[] bitmap = new byte[SECTOR];
        Array.Fill(bitmap, (byte)0xAA, 0, BLOCK_SIZE / SECTOR / 8);
        byte[] childData = Random(BLOCK_SIZE, 4);

        // VirtualBox writes the relative locator as little endian UTF-16, in a sector after the BAT
        byte[] locator = Encoding.Unicode.GetBytes("parent.vhd");
        byte[] header  = DynamicHeader(4);
        Encoding.BigEndianUnicode.GetBytes("parent.vhd").CopyTo(header, 0x40);
        Encoding.ASCII.GetBytes("W2ru").CopyTo(header, 0x240);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(0x244), SECTOR);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(0x248), (uint)locator.Length);
        BinaryPrimitives.WriteUInt64BigEndian(header.AsSpan(0x250), 2048);

        string path = Path.Combine(_directory, "child.vhd");

        WriteDynamic(path,
                     Footer(4 * BLOCK_SIZE, 4),
                     header,
                     [3072 / SECTOR, FREE, FREE, FREE],
                     new Dictionary<long, (byte[] bitmap, byte[] data)>
                     {
                         [2048] = (locator, []),
                         [3072] = (bitmap, childData)
                     },
                     3072 + SECTOR + BLOCK_SIZE);

        byte[] expected = (byte[])parentData.Clone();

        for(int sector = 0; sector < BLOCK_SIZE / SECTOR; sector += 2)
            Array.Copy(childData, sector * SECTOR, expected, sector * SECTOR, SECTOR);

        ReadAll(OpenImage(path)).Should().Equal(expected);
    }

    // Same geometry VirtualBox's VBoxManage createmedium gives
    [TestCase(100UL,    1003u,  12u, 17u)]
    [TestCase(5120UL,   10402u, 16u, 63u)]
    [TestCase(40960UL,  20560u, 16u, 255u)]
    [TestCase(204800UL, 65535u, 16u, 255u)]
    public void GeometryMatchesVirtualBox(ulong megabytes, uint cylinders, uint heads, uint sectorsPerTrack)
    {
        string path = Path.Combine(_directory, "geometry.vhd");
        CreateImage(path, megabytes * 2048).Close().Should().BeTrue();

        byte[] footer = File.ReadAllBytes(path)[..SECTOR];

        BinaryPrimitives.ReadUInt16BigEndian(footer.AsSpan(0x38)).Should().Be((ushort)cylinders);
        footer[0x3A].Should().Be((byte)heads);
        footer[0x3B].Should().Be((byte)sectorsPerTrack);
    }

    [Test]
    public void WrittenHeadersMatchQemuAndVirtualBox()
    {
        string path = Path.Combine(_directory, "headers.vhd");
        long   now  = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 946684800;
        CreateImage(path, 16384).Close().Should().BeTrue();

        byte[] file   = File.ReadAllBytes(path);
        byte[] footer = file[^SECTOR..];

        file[..SECTOR].Should().Equal(footer, "the footer is copied at the start");
        Encoding.ASCII.GetString(footer, 0x1C, 4).Should().Be("aaru");

        // Seconds since 2000-01-01 in UTC
        long timestamp = BinaryPrimitives.ReadUInt32BigEndian(footer.AsSpan(0x18));
        timestamp.Should().BeInRange(now - 60, now + 1);

        // Unique ID uses all of its 16 bytes
        footer.AsSpan(0x48, 12).ToArray().Should().NotEqual(new byte[12]);

        BinaryPrimitives.ReadUInt64BigEndian(file.AsSpan(SECTOR + 0x08)).Should().Be(UNUSED);

        Vhd image = OpenImage(path);
        image.Info.Application.Should().Be("Aaru");

        image.Info.CreationTime.Should().Be(new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(timestamp));
    }

    [Test]
    public void MultiSectorWriteOfZerosClearsEverySector()
    {
        string path  = Path.Combine(_directory, "zeros.vhd");
        Vhd    image = CreateImage(path, 16384);
        byte[] data  = Random(8 * SECTOR, 5);

        image.WriteSectors(data, 100, false, 8, new SectorStatus[8]).Should().BeTrue(image.ErrorMessage);

        // Another block, so the first one is not in the cache anymore
        image.WriteSectors(data, 8000, false, 8, new SectorStatus[8]).Should().BeTrue(image.ErrorMessage);

        image.WriteSectors(new byte[8 * SECTOR], 100, false, 8, new SectorStatus[8])
             .Should()
             .BeTrue(image.ErrorMessage);

        image.Close().Should().BeTrue(image.ErrorMessage);

        Vhd written = OpenImage(path);
        written.ReadSectors(100, false, 8, out byte[] cleared, out _).Should().Be(ErrorNumber.NoError);
        cleared.Should().OnlyContain(static b => b == 0);
        written.ReadSectors(8000, false, 8, out byte[] kept, out _).Should().Be(ErrorNumber.NoError);
        kept.Should().Equal(data);
    }

    [TestCase(0x00, 0x00000000u, "magic")]
    [TestCase(0x20, 0x00000300u, "block size not a power of two")]
    [TestCase(0x20, 0x00000100u, "block size smaller than a sector")]
    [TestCase(0x1C, 0x00000001u, "table too small")]
    public void InvalidDynamicHeadersAreRefused(int offset, uint value, string reason)
    {
        string path = Path.Combine(_directory, "invalid.vhd");
        CreateImage(path, 16384).Close().Should().BeTrue();

        byte[] file   = File.ReadAllBytes(path);
        byte[] header = file[SECTOR..(SECTOR + 1024)];
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(offset), value);
        FixDynamicChecksum(header);
        header.CopyTo(file, SECTOR);
        File.WriteAllBytes(path, file);

        OpenImage(path, ErrorNumber.InvalidArgument);
    }

    [Test]
    public void UnknownCreatorIsNamedFromCreatorApplication()
    {
        string path = Path.Combine(_directory, "unknown.vhd");
        byte[] data = new byte[1048576];
        File.WriteAllBytes(path, [.. data, .. Footer((ulong)data.Length, 2, "abcd")]);

        OpenImage(path).Info.Application.Should().Contain("abcd");
    }
}