// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Qcow2Tests.cs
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
using System.Linq;
using System.Text;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.Core;
using Aaru.Filters;
using Aaru.Images;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Images;

/// <summary>Reading differencing QCOW2 and QCOW3 images, whose unallocated clusters come from a backing file</summary>
[TestFixture]
[Category("Unit")]
public class Qcow2Tests
{
    [OneTimeSetUp]
    public void InitTest() => PluginBase.Init();

    [SetUp]
    public void SetUp() => _directory = Directory.CreateTempSubdirectory("aaru-qcow2-backing-").FullName;

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, true);

    /// <summary>1 GiB, two L2 tables of 512 MiB each with 64 KiB clusters</summary>
    const ulong SECTORS = 2097152;
    /// <summary>Sectors in a 64 KiB cluster, as written by Aaru</summary>
    const ulong CLUSTER_SECTORS = 128;
    /// <summary>First sector covered by the second L1 entry</summary>
    const ulong SECOND_L1_SECTOR = 1048576;
    /// <summary>Where the backing filename is stored, inside the header cluster</summary>
    const uint NAME_OFFSET = 512;
    const ulong OFFSET_MASK = 0x00FFFFFFFFFFFE00;
    string _directory;

    /// <summary>Writes a QCOW2 or QCOW3 image, by its extension, with whole clusters filled with a byte</summary>
    static void WriteQcow2(string path, IEnumerable<(ulong cluster, byte fill)> clusters)
    {
        Qcow2 image = new();

        image.Create(path, MediaType.GENERIC_HDD, new Dictionary<string, string>(), SECTORS, 0, 0, 512)
             .Should()
             .BeTrue(image.ErrorMessage);

        SectorStatus[] status = Enumerable.Repeat(SectorStatus.Dumped, (int)CLUSTER_SECTORS).ToArray();

        foreach((ulong cluster, byte fill) in clusters)
        {
            byte[] data = Enumerable.Repeat(fill, (int)(CLUSTER_SECTORS * 512)).ToArray();

            image.WriteSectors(data, cluster * CLUSTER_SECTORS, false, (uint)CLUSTER_SECTORS, status)
                 .Should()
                 .BeTrue(image.ErrorMessage);
        }

        image.Close().Should().BeTrue(image.ErrorMessage);
    }

    /// <summary>
    ///     Turns an image into a differencing one, as qemu-img create -b does: the backing format header extension, if
    ///     any, after the header, and the backing filename later in the header cluster
    /// </summary>
    static void SetBackingFile(string path,                     string backingFilename, string backingFormat = null,
                               uint   nameOffset = NAME_OFFSET, uint?  nameLength = null, uint? formatLength = null)
    {
        byte[] name = Encoding.UTF8.GetBytes(backingFilename);

        using FileStream fs     = new(path, FileMode.Open, FileAccess.ReadWrite);
        byte[]           header = new byte[104];
        fs.ReadExactly(header);

        uint version      = BinaryPrimitives.ReadUInt32BigEndian(header.AsSpan(4));
        uint headerLength = version >= 3 ? BinaryPrimitives.ReadUInt32BigEndian(header.AsSpan(100)) : 72;

        BinaryPrimitives.WriteUInt64BigEndian(header.AsSpan(8),  nameOffset);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(16), nameLength ?? (uint)name.Length);
        fs.Seek(0, SeekOrigin.Begin);
        fs.Write(header, 0, (int)Math.Min(headerLength, 104));

        if(backingFormat != null)
        {
            byte[] format = Encoding.ASCII.GetBytes(backingFormat);
            byte[] ext    = new byte[8 + (format.Length + 7 & ~7) + 8];
            BinaryPrimitives.WriteUInt32BigEndian(ext, 0xE2792ACA);
            BinaryPrimitives.WriteUInt32BigEndian(ext.AsSpan(4), formatLength ?? (uint)format.Length);
            format.CopyTo(ext, 8);
            fs.Seek(headerLength, SeekOrigin.Begin);
            fs.Write(ext);
        }

        if(nameOffset + name.Length > 65536) return;

        fs.Seek(nameOffset, SeekOrigin.Begin);
        fs.Write(name);
    }

    /// <summary>Gets the offset in the file of an entry of the first L2 table</summary>
    static long L2EntryOffset(byte[] file, int entry)
    {
        ulong l1Offset = BinaryPrimitives.ReadUInt64BigEndian(file.AsSpan(40));
        ulong l2Offset = BinaryPrimitives.ReadUInt64BigEndian(file.AsSpan((int)l1Offset)) & OFFSET_MASK;

        return (long)l2Offset + entry * 8;
    }

    static Qcow2 OpenImage(string path, ErrorNumber expected = ErrorNumber.NoError)
    {
        ZZZNoFilter filter = new();
        filter.Open(path).Should().Be(ErrorNumber.NoError);

        Qcow2 image = new();
        image.Open(filter).Should().Be(expected);

        return image;
    }

    static byte[] Read(Qcow2 image, ulong sector)
    {
        image.ReadSector(sector, false, out byte[] buffer, out _).Should().Be(ErrorNumber.NoError);

        return buffer;
    }

    [TestCase(".qcow2")]
    [TestCase(".qcow3")]
    public void ProbedBackingFillsUnallocatedClusters(string extension)
    {
        string parent = Path.Combine(_directory, "parent.qcow2");
        WriteQcow2(parent, [(0, 0xA0), (1, 0xA1), (SECOND_L1_SECTOR / CLUSTER_SECTORS, 0xA2)]);

        string child = Path.Combine(_directory, "child" + extension);
        WriteQcow2(child, [(0, 0xC0)]);
        SetBackingFile(child, "parent.qcow2");

        Qcow2 image = OpenImage(child);

        // Allocated in the child
        Read(image, 3).Should().OnlyContain(static b => b == 0xC0);

        // Unallocated L2 entry
        Read(image, CLUSTER_SECTORS + 3).Should().OnlyContain(static b => b == 0xA1);

        // Unallocated L1 entry
        Read(image, SECOND_L1_SECTOR).Should().OnlyContain(static b => b == 0xA2);

        // Unallocated in both
        Read(image, CLUSTER_SECTORS * 2).Should().OnlyContain(static b => b == 0);
    }

    [TestCase(".qcow2")]
    [TestCase(".qcow3")]
    public void BackingFormatExtensionNamingRawDisablesProbing(string extension)
    {
        string parent = Path.Combine(_directory, "parent.qcow2");
        WriteQcow2(parent, [(0, 0xA0)]);

        string child = Path.Combine(_directory, "child" + extension);
        WriteQcow2(child, [(1, 0xC1)]);
        SetBackingFile(child, "parent.qcow2", "raw");

        // The parent is read as bytes, its first sector is its own QCOW2 header
        BinaryPrimitives.ReadUInt32BigEndian(Read(OpenImage(child), 0)).Should().Be(0x514649FB);
    }

    [Test]
    public void BackingFormatExtensionNamingAFormatIsProbed()
    {
        string parent = Path.Combine(_directory, "parent.qcow2");
        WriteQcow2(parent, [(0, 0xA0)]);

        string child = Path.Combine(_directory, "child.qcow3");
        WriteQcow2(child, []);
        SetBackingFile(child, "parent.qcow2", "qcow2");

        Read(OpenImage(child), 0).Should().OnlyContain(static b => b == 0xA0);
    }

    [Test]
    public void ZeroClustersAreNotReadFromTheBackingFile()
    {
        string parent = Path.Combine(_directory, "parent.qcow2");
        WriteQcow2(parent, [(0, 0xA0), (1, 0xA1)]);

        string child = Path.Combine(_directory, "child.qcow3");
        WriteQcow2(child, [(0, 0xC0), (1, 0xC1)]);
        SetBackingFile(child, "parent.qcow2");

        // Second cluster becomes a zero cluster, QCOW_OFLAG_ZERO
        byte[] file = File.ReadAllBytes(child);
        BinaryPrimitives.WriteUInt64BigEndian(file.AsSpan((int)L2EntryOffset(file, 1)), 1);
        File.WriteAllBytes(child, file);

        Read(OpenImage(child), CLUSTER_SECTORS).Should().OnlyContain(static b => b == 0);
    }

    [Test]
    public void L2EntriesWithFlagsButNoOffsetAreReadFromTheBackingFile()
    {
        string parent = Path.Combine(_directory, "parent.qcow2");
        WriteQcow2(parent, [(0, 0xA0), (1, 0xA1)]);

        string child = Path.Combine(_directory, "child.qcow3");
        WriteQcow2(child, [(0, 0xC0), (1, 0xC1)]);
        SetBackingFile(child, "parent.qcow2");

        // Only QCOW_OFLAG_COPIED is left, QEMU's qcow2_get_cluster_type sees an unallocated cluster
        byte[] file = File.ReadAllBytes(child);
        BinaryPrimitives.WriteUInt64BigEndian(file.AsSpan((int)L2EntryOffset(file, 1)), 0x8000000000000000);
        File.WriteAllBytes(child, file);

        Qcow2 image = OpenImage(child);

        Read(image, 0).Should().OnlyContain(static b => b == 0xC0);
        Read(image, CLUSTER_SECTORS).Should().OnlyContain(static b => b == 0xA1);
    }

    [Test]
    public void MissingBackingFileIsRefused()
    {
        string child = Path.Combine(_directory, "child.qcow3");
        WriteQcow2(child, []);
        SetBackingFile(child, "missing.img");

        OpenImage(child, ErrorNumber.NoSuchFile);
    }

    [Test]
    public void BackingFilenameLongerThanQemuReadsIsRefused()
    {
        string child = Path.Combine(_directory, "child.qcow3");
        WriteQcow2(child, []);
        SetBackingFile(child, "base.img", nameLength: 1024);

        OpenImage(child, ErrorNumber.InvalidArgument);
    }

    [Test]
    public void BackingFilenamePastTheFirstClusterIsRefused()
    {
        string child = Path.Combine(_directory, "child.qcow3");
        WriteQcow2(child, []);
        SetBackingFile(child, "base.img", nameOffset: 65536 - 4);

        OpenImage(child, ErrorNumber.InvalidArgument);
    }

    [Test]
    public void BackingFormatNameLongerThanQemuReadsIsRefused()
    {
        string child = Path.Combine(_directory, "child.qcow3");
        WriteQcow2(child, []);
        SetBackingFile(child, "base.img", "abcdefghijklmnop");

        OpenImage(child, ErrorNumber.InvalidArgument);
    }

    [Test]
    public void HeaderExtensionPastTheBackingFilenameIsRefused()
    {
        string child = Path.Combine(_directory, "child.qcow3");
        WriteQcow2(child, []);
        SetBackingFile(child, "base.img", "raw", formatLength: 1000);

        OpenImage(child, ErrorNumber.InvalidArgument);
    }

    [Test]
    public void BackingChainThatLoopsIsRefused()
    {
        string child = Path.Combine(_directory, "child.qcow3");
        WriteQcow2(child, []);
        SetBackingFile(child, "child.qcow3");

        OpenImage(child, ErrorNumber.InvalidArgument);
    }
}