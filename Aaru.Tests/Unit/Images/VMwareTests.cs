// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : VMwareTests.cs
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
using System.IO.Compression;
using System.Text;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.Core;
using Aaru.Filters;
using Aaru.Images;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Images;

/// <summary>Checks VMware images built the way QEMU and VirtualBox lay them out</summary>
[TestFixture]
[Category("Unit")]
public class VMwareTests
{
    [OneTimeSetUp]
    public void InitTest() => PluginBase.Init();

    [SetUp]
    public void SetUp() => _directory = Directory.CreateTempSubdirectory("aaru-vmdk-").FullName;

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, true);

    const int    SECTOR    = 512;
    const ulong  GD_AT_END = 0xFFFFFFFFFFFFFFFF;
    const string CID_LINES = "CID=12345678\nparentCID=ffffffff\n";
    string       _directory;

    /// <summary>Random data at the start, middle and end, zeros elsewhere</summary>
    static byte[] Contents(int megabytes, int seed, int randomMegabytes = 1)
    {
        byte[] contents = new byte[megabytes * 1048576];
        Random random   = new(seed);
        random.NextBytes(contents.AsSpan(0, randomMegabytes * 1048576));
        random.NextBytes(contents.AsSpan(contents.Length / 2 - 524288, 1048576));
        random.NextBytes(contents.AsSpan(contents.Length - 65536));

        return contents;
    }

    static VMware OpenImage(string path)
    {
        ZZZNoFilter filter = new();
        filter.Open(path).Should().Be(ErrorNumber.NoError);

        VMware image = new();
        image.Open(filter).Should().Be(ErrorNumber.NoError);

        return image;
    }

    static void ShouldReadAs(string path, byte[] contents)
    {
        VMware image = OpenImage(path);
        image.Info.Sectors.Should().Be((ulong)(contents.Length / SECTOR));

        image.ReadSectors(0, false, (uint)(contents.Length / SECTOR), out byte[] buffer, out _)
             .Should()
             .Be(ErrorNumber.NoError);

        buffer.Should().Equal(contents);
    }

    static string Descriptor(string createType, params string[] extents)
    {
        StringBuilder sb = new();
        sb.Append("# Disk DescriptorFile\nversion=1\n").Append(CID_LINES);
        sb.Append($"createType=\"{createType}\"\n\n# Extent description\n");

        foreach(string extent in extents) sb.Append(extent).Append('\n');

        return sb.ToString();
    }

    static void WriteHostedSparseHeader(Span<byte> header, uint flags, ulong capacity, ulong grainSize,
                                        ulong descriptorOffset, ulong descriptorSize, uint gtEntries, ulong rgdOffset,
                                        ulong gdOffset, ulong overhead, ushort compression)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(header,               0x564D444B);
        BinaryPrimitives.WriteUInt32LittleEndian(header.Slice(4),      compression == 0 ? 1u : 3u);
        BinaryPrimitives.WriteUInt32LittleEndian(header.Slice(8),      flags);
        BinaryPrimitives.WriteUInt64LittleEndian(header.Slice(12),     capacity);
        BinaryPrimitives.WriteUInt64LittleEndian(header.Slice(20),     grainSize);
        BinaryPrimitives.WriteUInt64LittleEndian(header.Slice(28),     descriptorOffset);
        BinaryPrimitives.WriteUInt64LittleEndian(header.Slice(36),     descriptorSize);
        BinaryPrimitives.WriteUInt32LittleEndian(header.Slice(44),     gtEntries);
        BinaryPrimitives.WriteUInt64LittleEndian(header.Slice(48),     rgdOffset);
        BinaryPrimitives.WriteUInt64LittleEndian(header.Slice(56),     gdOffset);
        BinaryPrimitives.WriteUInt64LittleEndian(header.Slice(64),     overhead);
        header[73] = (byte)'\n';
        header[74] = (byte)' ';
        header[75] = (byte)'\r';
        header[76] = (byte)'\n';
        BinaryPrimitives.WriteUInt16LittleEndian(header.Slice(77), compression);
    }

    /// <summary>Builds a hosted sparse (KDMV) extent: header, descriptor, redundant and primary tables, grains</summary>
    /// <param name="contents">Extent contents</param>
    /// <param name="descriptor">Embedded descriptor, or null</param>
    /// <param name="compressed">Stream optimized: compressed grains with markers and the header in a footer</param>
    /// <param name="garbageRgd">Redundant grain tables point to the header, to check the primary ones are used</param>
    static byte[] BuildHostedSparse(byte[] contents, string descriptor, bool compressed, bool garbageRgd)
    {
        const ulong grainSize = 128;
        const uint  gtEntries = 512;

        ulong capacity    = (ulong)(contents.Length / SECTOR);
        ulong grains      = (capacity + grainSize - 1) / grainSize;
        ulong gdEntries   = (grains + gtEntries - 1) / gtEntries;
        ulong descSectors = descriptor is null ? 0 : 20UL;
        ulong gdSectors   = (gdEntries * 4 + SECTOR - 1) / SECTOR;
        ulong gtSectors   = gtEntries * 4 / SECTOR;
        ulong rgdOffset   = 1 + descSectors;
        ulong rgtOffset   = rgdOffset + gdSectors;
        ulong gdOffset    = rgtOffset + gdEntries * gtSectors;
        ulong gtOffset    = gdOffset  + gdSectors;
        ulong dataOffset  = gtOffset  + gdEntries * gtSectors;

        MemoryStream file = new();
        file.SetLength((long)dataOffset * SECTOR);
        file.Position = file.Length;

        uint[] gt = new uint[gdEntries * gtEntries];

        for(ulong g = 0; g < grains; g++)
        {
            byte[] chunk = new byte[grainSize * SECTOR];
            Array.Copy(contents, (long)(g * grainSize * SECTOR), chunk, 0, Math.Min(chunk.Length, contents.Length - (long)(g * grainSize * SECTOR)));

            if(Array.TrueForAll(chunk, static b => b == 0)) continue;

            gt[g] = (uint)(file.Position / SECTOR);

            if(!compressed)
            {
                file.Write(chunk);

                continue;
            }

            MemoryStream zlib = new();

            using(ZLibStream z = new(zlib, CompressionLevel.Optimal, true)) z.Write(chunk);

            byte[] marker = new byte[12];
            BinaryPrimitives.WriteUInt64LittleEndian(marker,           g * grainSize);
            BinaryPrimitives.WriteUInt32LittleEndian(marker.AsSpan(8), (uint)zlib.Length);
            file.Write(marker);
            file.Write(zlib.ToArray());
            file.Position = (file.Position + SECTOR - 1) / SECTOR * SECTOR;
            file.SetLength(file.Position);
        }

        byte[] metadata = new byte[dataOffset * SECTOR];

        for(ulong i = 0; i < gdEntries; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(metadata.AsSpan((int)(gdOffset * SECTOR + i * 4)),
                                                     (uint)(gtOffset + i * gtSectors));

            BinaryPrimitives.WriteUInt32LittleEndian(metadata.AsSpan((int)(rgdOffset * SECTOR + i * 4)),
                                                     (uint)(rgtOffset + i * gtSectors));
        }

        for(ulong i = 0; i < (ulong)gt.Length; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(metadata.AsSpan((int)(gtOffset * SECTOR + i * 4)), gt[i]);

            BinaryPrimitives.WriteUInt32LittleEndian(metadata.AsSpan((int)(rgtOffset * SECTOR + i * 4)),
                                                     garbageRgd ? 1u : gt[i]);
        }

        if(descriptor is not null) Encoding.ASCII.GetBytes(descriptor).CopyTo(metadata, SECTOR);

        uint   flags       = compressed ? 0x30003u : 0x3u;
        ushort compression = compressed ? (ushort)1 : (ushort)0;

        WriteHostedSparseHeader(metadata,
                                flags,
                                capacity,
                                grainSize,
                                descriptor is null ? 0 : 1UL,
                                descSectors,
                                gtEntries,
                                rgdOffset,
                                compressed ? GD_AT_END : gdOffset,
                                dataOffset,
                                compression);

        file.Position = 0;
        file.Write(metadata);

        if(compressed)
        {
            // Footer marker, header copy with the real grain directory, end of stream marker
            byte[] footer = new byte[SECTOR * 3];
            BinaryPrimitives.WriteUInt32LittleEndian(footer.AsSpan(12), 3);

            WriteHostedSparseHeader(footer.AsSpan(SECTOR),
                                    flags,
                                    capacity,
                                    grainSize,
                                    1,
                                    descSectors,
                                    gtEntries,
                                    rgdOffset,
                                    gdOffset,
                                    dataOffset,
                                    compression);

            file.Position = file.Length;
            file.Write(footer);
        }

        return file.ToArray();
    }

    /// <summary>Builds a COWD extent with 4096 entry grain tables, as QEMU reads them</summary>
    static byte[] BuildCowd(byte[] contents, uint grainSize)
    {
        const uint gtEntries = 4096;

        uint sectors   = (uint)(contents.Length / SECTOR);
        uint grains    = (sectors + grainSize - 1) / grainSize;
        uint gdEntries = (grains + gtEntries - 1) / gtEntries;
        uint gdOffset  = 4;
        uint gtOffset  = gdOffset + (gdEntries * 4 + SECTOR - 1) / SECTOR;
        uint dataStart = gtOffset + gdEntries * gtEntries * 4 / SECTOR;

        List<byte[]> data = [];
        uint[]       gt   = new uint[gdEntries * gtEntries];

        for(uint g = 0; g < grains; g++)
        {
            byte[] chunk = new byte[grainSize * SECTOR];
            Array.Copy(contents, g * grainSize * SECTOR, chunk, 0, Math.Min(chunk.Length, contents.Length - g * grainSize * SECTOR));

            if(Array.TrueForAll(chunk, static b => b == 0)) continue;

            gt[g] = dataStart + (uint)data.Count * grainSize;
            data.Add(chunk);
        }

        byte[] file = new byte[(dataStart + data.Count * grainSize) * SECTOR];
        Encoding.ASCII.GetBytes("COWD").CopyTo(file, 0);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(4),  1);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(8),  3);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(12), sectors);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(16), grainSize);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(20), gdOffset);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(24), gdEntries);

        for(uint i = 0; i < gdEntries; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan((int)(gdOffset * SECTOR + i * 4)),
                                                     gtOffset + i * gtEntries * 4 / SECTOR);
        }

        for(int i = 0; i < gt.Length; i++)
            BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan((int)gtOffset * SECTOR + i * 4), gt[i]);

        for(int i = 0; i < data.Count; i++) data[i].CopyTo(file, (dataStart + i * grainSize) * SECTOR);

        return file;
    }

    /// <summary>Builds an ESXi SESPARSE extent, encoded the way QEMU decodes it</summary>
    static byte[] BuildSeSparse(byte[] contents)
    {
        const ulong grainSize = 8;
        const ulong gtEntries = 4096;
        const ulong gtSectors = gtEntries * 8 / SECTOR;

        ulong sectors   = (ulong)(contents.Length / SECTOR);
        ulong grains    = (sectors + grainSize - 1) / grainSize;
        ulong gdNeeded  = (grains + gtEntries - 1) / gtEntries;
        ulong gdSectors = (gdNeeded * 8 + SECTOR - 1) / SECTOR;
        ulong gdOffset  = 2;
        ulong gtOffset  = gdOffset + gdSectors;

        ulong[]       gd     = new ulong[gdSectors * SECTOR / 8];
        List<ulong[]> tables = [];
        List<byte[]>  data   = [];

        for(ulong t = 0; t < gdNeeded; t++)
        {
            ulong[] gt   = new ulong[gtEntries];
            bool    used = false;

            for(ulong j = 0; j < gtEntries; j++)
            {
                ulong g = t * gtEntries + j;

                if(g >= grains) break;

                byte[] chunk = new byte[grainSize * SECTOR];
                Array.Copy(contents, (long)(g * grainSize * SECTOR), chunk, 0, chunk.Length);

                if(!Array.TrueForAll(chunk, static b => b == 0))
                {
                    ulong n = (ulong)data.Count;
                    data.Add(chunk);
                    gt[j] = 0x3000000000000000 | (n & 0xFFF) << 48 | n >> 12;
                    used  = true;
                }
                else if(g % 3 == 0)
                {
                    // Explicit zero grain
                    gt[j] = 0x2000000000000000;
                    used  = true;
                }
            }

            if(!used) continue;

            gd[t] = 0x1000000000000000 | (ulong)tables.Count;
            tables.Add(gt);
        }

        ulong grainsOffset = gtOffset + (ulong)tables.Count * gtSectors;

        byte[] file = new byte[(grainsOffset + (ulong)data.Count * grainSize) * SECTOR];

        ulong[] header =
        [
            0xCAFEBABE, 0x0000000200000001, sectors, grainSize, 64, 0, 0, 0, 0, 0, 1, 1, 0, 0, 0, 0, gdOffset,
            gdSectors, gtOffset, (ulong)tables.Count * gtSectors, 0, 0, 0, 0, grainsOffset,
            (ulong)data.Count * grainSize
        ];

        for(int i = 0; i < header.Length; i++)
            BinaryPrimitives.WriteUInt64LittleEndian(file.AsSpan(i * 8), header[i]);

        BinaryPrimitives.WriteUInt64LittleEndian(file.AsSpan(SECTOR), 0xCAFECAFE);

        for(int i = 0; i < gd.Length; i++)
            BinaryPrimitives.WriteUInt64LittleEndian(file.AsSpan((int)gdOffset * SECTOR + i * 8), gd[i]);

        for(int t = 0; t < tables.Count; t++)
        {
            for(int j = 0; j < (int)gtEntries; j++)
            {
                BinaryPrimitives.WriteUInt64LittleEndian(file.AsSpan((int)((gtOffset + (ulong)t * gtSectors) * SECTOR) + j * 8),
                                                         tables[t][j]);
            }
        }

        for(int i = 0; i < data.Count; i++) data[i].CopyTo(file, (int)((grainsOffset + (ulong)i * grainSize) * SECTOR));

        return file;
    }

    [Test]
    public void WrittenFlatImageCanBeMovedAndCoversTheWholeDisk()
    {
        const ulong sectors = 20480;
        string      path    = Path.Combine(_directory, "test.vmdk");
        VMware      image   = new();

        image.Create(path, MediaType.GENERIC_HDD, new Dictionary<string, string>(), sectors, 0, 0, 512)
             .Should()
             .BeTrue(image.ErrorMessage);

        // The last sectors are never written
        byte[] data = new byte[512];
        new Random(644).NextBytes(data);
        image.WriteSector(data, 10, false, SectorStatus.Dumped).Should().BeTrue(image.ErrorMessage);
        image.Close().Should().BeTrue(image.ErrorMessage);

        File.ReadAllText(path).Should().Contain($"RW {sectors} FLAT \"test-flat.vmdk\" 0\n");
        new FileInfo(Path.Combine(_directory, "test-flat.vmdk")).Length.Should().Be((long)sectors * 512);

        // Extent names are relative to the descriptor, so the image keeps working after being moved
        string moved = Path.Combine(_directory, "moved");
        Directory.CreateDirectory(moved);
        File.Move(path,                                        Path.Combine(moved, "test.vmdk"));
        File.Move(Path.Combine(_directory, "test-flat.vmdk"), Path.Combine(moved, "test-flat.vmdk"));

        VMware reopened = OpenImage(Path.Combine(moved, "test.vmdk"));
        reopened.ReadSector(10, false, out byte[] buffer, out _).Should().Be(ErrorNumber.NoError);
        buffer.Should().Equal(data);
    }

    [Test]
    public void ExtentsLargerThan2TiBKeepTheirSize()
    {
        const ulong sectors = 6442450944;
        File.WriteAllBytes(Path.Combine(_directory, "big-flat.vmdk"), new byte[1048576]);

        File.WriteAllText(Path.Combine(_directory, "big.vmdk"),
                          Descriptor("monolithicFlat", $"RW {sectors} FLAT \"big-flat.vmdk\" 0"));

        OpenImage(Path.Combine(_directory, "big.vmdk")).Info.Sectors.Should().Be(sectors);
    }

    [Test]
    public void MonolithicSparseUsesPrimaryGrainDirectory()
    {
        byte[] contents = Contents(40, 1);
        string path     = Path.Combine(_directory, "sparse.vmdk");

        File.WriteAllBytes(path,
                           BuildHostedSparse(contents,
                                             Descriptor("monolithicSparse",
                                                        $"RW {contents.Length / SECTOR} SPARSE \"sparse.vmdk\""),
                                             false,
                                             true));

        ShouldReadAs(path, contents);
    }

    [Test]
    public void SplitSparseUsesEachExtentGrainTables()
    {
        byte[] first  = Contents(24, 2);
        byte[] second = Contents(24, 3);
        File.WriteAllBytes(Path.Combine(_directory, "split-s001.vmdk"), BuildHostedSparse(first,  null, false, false));
        File.WriteAllBytes(Path.Combine(_directory, "split-s002.vmdk"), BuildHostedSparse(second, null, false, false));

        File.WriteAllText(Path.Combine(_directory, "split.vmdk"),
                          Descriptor("twoGbMaxExtentSparse",
                                     $"RW {first.Length  / SECTOR} SPARSE \"split-s001.vmdk\"",
                                     $"RW {second.Length / SECTOR} SPARSE \"split-s002.vmdk\""));

        byte[] contents = new byte[first.Length + second.Length];
        first.CopyTo(contents, 0);
        second.CopyTo(contents, first.Length);

        ShouldReadAs(Path.Combine(_directory, "split.vmdk"), contents);
    }

    [Test]
    public void StreamOptimizedIsRead()
    {
        byte[] contents = Contents(40, 4);
        string path     = Path.Combine(_directory, "stream.vmdk");

        File.WriteAllBytes(path,
                           BuildHostedSparse(contents,
                                             Descriptor("streamOptimized",
                                                        $"RW {contents.Length / SECTOR} SPARSE \"stream.vmdk\""),
                                             true,
                                             false));

        ShouldReadAs(path, contents);
    }

    [Test]
    public void CowdUses4096EntryGrainTables()
    {
        // 24 MiB with 8 sector grains is not a multiple of a grain table's 16 MiB
        byte[] contents = Contents(24, 5);
        string path     = Path.Combine(_directory, "cowd.vmdk");
        File.WriteAllBytes(path, BuildCowd(contents, 8));

        ShouldReadAs(path, contents);
    }

    [Test]
    public void VmfsSparseExtentIsRead()
    {
        byte[] contents = Contents(24, 6);
        File.WriteAllBytes(Path.Combine(_directory, "vmfs-delta.vmdk"), BuildCowd(contents, 8));

        File.WriteAllText(Path.Combine(_directory, "vmfs.vmdk"),
                          Descriptor("vmfsSparse", $"RW {contents.Length / SECTOR} VMFSSPARSE \"vmfs-delta.vmdk\""));

        ShouldReadAs(Path.Combine(_directory, "vmfs.vmdk"), contents);
    }

    [Test]
    public void SeSparseExtentIsRead()
    {
        // More than 4096 allocated grains, so the split grain index is exercised
        byte[] contents = Contents(48, 7, 20);
        File.WriteAllBytes(Path.Combine(_directory, "se-sesparse.vmdk"), BuildSeSparse(contents));

        File.WriteAllText(Path.Combine(_directory, "se.vmdk"),
                          Descriptor("seSparse", $"RW {contents.Length / SECTOR} SESPARSE \"se-sesparse.vmdk\""));

        ShouldReadAs(Path.Combine(_directory, "se.vmdk"), contents);
    }

    [Test]
    public void ZeroExtentsWithAndWithoutFileNameAreRead()
    {
        byte[] first  = Contents(2, 8);
        byte[] second = Contents(2, 9);
        File.WriteAllBytes(Path.Combine(_directory, "zero-f001.vmdk"), first);
        File.WriteAllBytes(Path.Combine(_directory, "zero-f002.vmdk"), second);

        // VirtualBox writes ZERO extents without file name and with a trailing space, a file name points nowhere
        File.WriteAllText(Path.Combine(_directory, "zero.vmdk"),
                          Descriptor("twoGbMaxExtentFlat",
                                     $"RW {first.Length / SECTOR} FLAT \"zero-f001.vmdk\" 0",
                                     "RW 2048 ZERO ",
                                     $"RW {second.Length / SECTOR} FLAT \"zero-f002.vmdk\" 0",
                                     "RW 4096 ZERO \"missing.vmdk\""));

        byte[] contents = new byte[first.Length + 1048576 + second.Length + 2097152];
        first.CopyTo(contents, 0);
        second.CopyTo(contents, first.Length + 1048576);

        ShouldReadAs(Path.Combine(_directory, "zero.vmdk"), contents);
    }

    [Test]
    public void RawDiskImagesWithExtentsInFilesAreRead()
    {
        // Same layout VirtualBox's createrawvmdk writes: the partition table in its own file, partitions from the disk,
        // gaps between partitions as ZERO extents
        byte[] disk = Contents(8, 10, 8);
        File.WriteAllBytes(Path.Combine(_directory, "disk.img"), disk);
        File.WriteAllBytes(Path.Combine(_directory, "part-pt.vmdk"), disk[..65536]);

        File.WriteAllText(Path.Combine(_directory, "part.vmdk"),
                          Descriptor("partitionedDevice",
                                     "RW 128 FLAT \"part-pt.vmdk\" 0",
                                     "RW 4096 FLAT \"disk.img\" 128",
                                     "RW 4096 ZERO ",
                                     "RW 4096 FLAT \"disk.img\" 8320",
                                     "RW 3968 ZERO "));

        byte[] partitioned = (byte[])disk.Clone();
        Array.Clear(partitioned, 4224  * SECTOR, 4096 * SECTOR);
        Array.Clear(partitioned, 12416  * SECTOR, 3968 * SECTOR);

        ShouldReadAs(Path.Combine(_directory, "part.vmdk"), partitioned);

        File.WriteAllText(Path.Combine(_directory, "full.vmdk"),
                          Descriptor("fullDevice", $"RW {disk.Length / SECTOR} FLAT \"disk.img\" 0"));

        ShouldReadAs(Path.Combine(_directory, "full.vmdk"), disk);
    }

    [Test]
    public void RawDiskImagesPointingToDevicesAreRefused()
    {
        // Devices have no length, so they cannot be told apart from an empty file
        File.WriteAllBytes(Path.Combine(_directory, "device"), []);

        File.WriteAllText(Path.Combine(_directory, "full.vmdk"),
                          Descriptor("fullDevice", "RW 16384 FLAT \"device\" 0"));

        File.WriteAllText(Path.Combine(_directory, "missing.vmdk"),
                          Descriptor("fullDevice", "RW 16384 FLAT \"\\\\.\\PhysicalDrive9\" 0"));

        foreach(string name in (string[])["full.vmdk", "missing.vmdk"])
        {
            ZZZNoFilter filter = new();
            filter.Open(Path.Combine(_directory, name)).Should().Be(ErrorNumber.NoError);

            new VMware().Open(filter).Should().Be(ErrorNumber.NotSupported, name);
        }
    }
}