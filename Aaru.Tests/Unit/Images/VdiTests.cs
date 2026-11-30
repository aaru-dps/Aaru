// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : VdiTests.cs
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
using System.Text;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.Core;
using Aaru.Filters;
using Aaru.Images;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Images;

/// <summary>Checks VDI images against the rules VirtualBox applies when opening and reading them</summary>
[TestFixture]
[Category("Unit")]
public class VdiTests
{
    [OneTimeSetUp]
    public void InitTest() => PluginBase.Init();

    [SetUp]
    public void SetUp() => _directory = Directory.CreateTempSubdirectory("aaru-vdi-").FullName;

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, true);

    /// <summary>64 MiB, 64 blocks of 1 MiB</summary>
    const ulong SECTORS    = 131072;
    const uint  BLOCK_SIZE = 1048576;
    const uint  ALIGNMENT  = 1048576;
    string      _directory;

    /// <summary>Writes an image with a contiguous run and scattered sectors, returning what was written</summary>
    static Dictionary<ulong, byte[]> WriteImage(string path)
    {
        Vdi image = new();

        image.Create(path, MediaType.GENERIC_HDD, new Dictionary<string, string>(), SECTORS, 0, 0, 512)
             .Should()
             .BeTrue(image.ErrorMessage);

        Dictionary<ulong, byte[]> written = [];
        Random                    random  = new(644);

        for(ulong sector = 0; sector < 1000; sector++) written[sector] = null;

        // Includes the last sector, so the last allocated block is only partially written
        written[SECTORS - 1] = null;

        for(int i = 0; i < 100; i++) written[(ulong)random.NextInt64((long)SECTORS)] = null;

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

    static Vdi OpenImage(string path)
    {
        ZZZNoFilter filter = new();
        filter.Open(path).Should().Be(ErrorNumber.NoError);

        Vdi image = new();
        image.Open(filter).Should().Be(ErrorNumber.NoError);

        return image;
    }

    /// <summary>Builds a dynamic or fixed image by hand, with the given header version and block extra data</summary>
    static void BuildImage(string path, byte[] contents, bool version0, uint type, uint extraData)
    {
        uint blocks       = (uint)((contents.Length + BLOCK_SIZE - 1) / BLOCK_SIZE);
        uint headerLength = version0 ? 420u : 472u;
        uint offsetBlocks = headerLength;
        uint offsetData   = offsetBlocks + blocks * 4;

        if(!version0)
        {
            offsetBlocks = ALIGNMENT;
            offsetData   = 2 * ALIGNMENT;
        }

        List<uint>   map  = [];
        MemoryStream data = new();

        for(uint b = 0; b < blocks; b++)
        {
            byte[] block = new byte[BLOCK_SIZE];
            Array.Copy(contents, b * BLOCK_SIZE, block, 0, Math.Min(BLOCK_SIZE, contents.Length - b * BLOCK_SIZE));

            // Fixed images allocate every block, dynamic ones only the used ones
            if(type == 1 && Array.TrueForAll(block, static x => x == 0))
            {
                map.Add(0xFFFFFFFF);

                continue;
            }

            map.Add((uint)(data.Length / (BLOCK_SIZE + extraData)));
            data.Write(new byte[extraData]);
            data.Write(block);
        }

        byte[] header = new byte[headerLength];
        Encoding.ASCII.GetBytes("<<< Oracle VM VirtualBox Disk Image >>>\n").CopyTo(header, 0);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(64), 0xBEDA107F);
        Guid.NewGuid().TryWriteBytes(header.AsSpan(version0 ? 372 : 392));
        Guid.NewGuid().TryWriteBytes(header.AsSpan(version0 ? 388 : 408));

        if(version0)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(68),  0x00000002);
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(72),  type);
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(348), 512);
            BinaryPrimitives.WriteUInt64LittleEndian(header.AsSpan(352), (ulong)contents.Length);
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(360), BLOCK_SIZE);
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(364), blocks);
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(368), (uint)map.FindAll(static e => e != 0xFFFFFFFF).Count);
        }
        else
        {
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(68),  0x00010001);
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(72),  400);
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(76),  type);
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(340), offsetBlocks);
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(344), offsetData);
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(360), 512);
            BinaryPrimitives.WriteUInt64LittleEndian(header.AsSpan(368), (ulong)contents.Length);
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(376), BLOCK_SIZE);
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(380), extraData);
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(384), blocks);
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(388), (uint)map.FindAll(static e => e != 0xFFFFFFFF).Count);
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(468), 512);
        }

        using FileStream file = File.Create(path);
        file.Write(header);
        file.Position = offsetBlocks;

        foreach(uint entry in map)
        {
            byte[] entryBytes = new byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(entryBytes, entry);
            file.Write(entryBytes);
        }

        file.Position = offsetData;
        data.Position = 0;
        data.CopyTo(file);
    }

    static byte[] BuildContents()
    {
        // 4 MiB of data, a 2 MiB hole, then 1 MiB of data
        byte[] contents = new byte[7 * BLOCK_SIZE];
        Random random   = new(644);
        random.NextBytes(contents.AsSpan(0, (int)(4 * BLOCK_SIZE)));
        random.NextBytes(contents.AsSpan((int)(6 * BLOCK_SIZE)));

        return contents;
    }

    static void ShouldReadAs(string path, byte[] contents)
    {
        Vdi image = OpenImage(path);
        image.Info.Sectors.Should().Be((ulong)contents.Length / 512);

        image.ReadSectors(0, false, (uint)(contents.Length / 512), out byte[] buffer, out _)
             .Should()
             .Be(ErrorNumber.NoError);

        buffer.Should().Equal(contents);
    }

    [Test]
    public void WrittenHeaderPassesVirtualBoxValidation()
    {
        string path = Path.Combine(_directory, "test.vdi");
        WriteImage(path);

        byte[] file = File.ReadAllBytes(path);

        // vdiValidatePreHeader
        BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(64)).Should().Be(0xBEDA107F);
        BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(68)).Should().Be(1, "minor version comes first");
        BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(70)).Should().Be(1, "major version comes second");

        uint  headerSize     = BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(72));
        uint  type           = BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(76));
        uint  offsetBlocks   = BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(340));
        uint  offsetData     = BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(344));
        uint  legacySector   = BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(360));
        ulong diskSize       = BinaryPrimitives.ReadUInt64LittleEndian(file.AsSpan(368));
        uint  blockSize      = BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(376));
        uint  extraData      = BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(380));
        uint  blocks         = BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(384));
        uint  allocated      = BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(388));
        Guid  creationUuid   = new(file.AsSpan(392, 16));
        Guid  modifyUuid     = new(file.AsSpan(408, 16));
        uint  logicalSector  = BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(468));

        // vdiValidateHeader
        headerSize.Should().Be(400);
        type.Should().Be(1);
        offsetBlocks.Should().BeGreaterThanOrEqualTo(472);
        offsetData.Should().BeGreaterThanOrEqualTo(offsetBlocks + blocks * 4);
        logicalSector.Should().Be(512, "VirtualBox refuses any other LCHS sector size");
        diskSize.Should().Be(SECTORS * 512);
        BitOperations.IsPow2(blockSize).Should().BeTrue();
        extraData.Should().Be(0);
        allocated.Should().BeLessThanOrEqualTo(blocks);
        ((ulong)blockSize * blocks).Should().BeGreaterThanOrEqualTo(diskSize);
        creationUuid.Should().NotBe(Guid.Empty);
        modifyUuid.Should().NotBe(Guid.Empty);

        // Same layout as vdiInitHeader
        legacySector.Should().Be(512);
        offsetBlocks.Should().Be(ALIGNMENT);
        (offsetData % ALIGNMENT).Should().Be(0);

        // vdiRead refuses blocks past the end of the file, vdiRepair clears duplicated entries
        HashSet<uint> used = [];

        for(uint i = 0; i < blocks; i++)
        {
            uint entry = BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan((int)(offsetBlocks + (i * 4))));

            if(entry >= 0xFFFFFFFE) continue;

            entry.Should().BeLessThan(allocated, "entry {0}", i);
            used.Add(entry).Should().BeTrue("entry {0} must not be referenced twice", i);

            ulong blockEnd = offsetData + ((entry + 1UL) * blockSize);
            blockEnd.Should().BeLessThanOrEqualTo((ulong)file.LongLength, "block {0} must fit in the file", i);
        }

        used.Count.Should().Be((int)allocated);
    }

    [Test]
    public void WrittenSectorsReadBack()
    {
        string                    path    = Path.Combine(_directory, "test.vdi");
        Dictionary<ulong, byte[]> written = WriteImage(path);

        Vdi image = OpenImage(path);
        image.Info.Sectors.Should().Be(SECTORS);

        foreach(KeyValuePair<ulong, byte[]> sector in written)
        {
            image.ReadSector(sector.Key, false, out byte[] buffer, out _).Should().Be(ErrorNumber.NoError);
            buffer.Should().Equal(sector.Value, "sector {0}", sector.Key);
        }

        image.ReadSector(1000, false, out byte[] empty, out _).Should().Be(ErrorNumber.NoError);
        empty.Should().OnlyContain(static b => b == 0);
    }

    [TestCase(false, 1u, 0u, TestName = "Dynamic")]
    [TestCase(false, 2u, 0u, TestName = "Fixed")]
    [TestCase(false, 1u, 4096u, TestName = "Dynamic with block extra data")]
    [TestCase(true, 1u, 0u, TestName = "Version 0 dynamic")]
    [TestCase(true, 2u, 0u, TestName = "Version 0 fixed")]
    public void HandMadeImagesRead(bool version0, uint type, uint extraData)
    {
        string path     = Path.Combine(_directory, "built.vdi");
        byte[] contents = BuildContents();
        BuildImage(path, contents, version0, type, extraData);

        ShouldReadAs(path, contents);
    }

    [Test]
    public void UnsupportedVersionIsRefused()
    {
        string path = Path.Combine(_directory, "built.vdi");
        BuildImage(path, BuildContents(), false, 1, 0);

        using(FileStream file = File.OpenWrite(path))
        {
            file.Position = 68;
            file.Write([0x00, 0x00, 0x02, 0x00]);
        }

        ZZZNoFilter filter = new();
        filter.Open(path).Should().Be(ErrorNumber.NoError);

        new Vdi().Open(filter).Should().Be(ErrorNumber.NotSupported);
    }
}