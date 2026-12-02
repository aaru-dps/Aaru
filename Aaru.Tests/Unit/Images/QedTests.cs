// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : QedTests.cs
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
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.Core;
using Aaru.Filters;
using Aaru.Images;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Images;

/// <summary>Reading differencing QED images, whose unallocated clusters come from a backing file</summary>
[TestFixture]
[Category("Unit")]
public class QedTests
{
    [OneTimeSetUp]
    public void InitTest() => PluginBase.Init();

    [SetUp]
    public void SetUp() => _directory = Directory.CreateTempSubdirectory("aaru-qed-backing-").FullName;

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, true);

    /// <summary>4 GiB, so the second L1 entry, covering 2 GiB onwards, stays unallocated</summary>
    const ulong SECTORS = 8388608;
    /// <summary>Sectors in a 64 KiB cluster</summary>
    const ulong CLUSTER_SECTORS = 128;
    /// <summary>First sector covered by the second L1 entry</summary>
    const ulong SECOND_L1_SECTOR = 4194304;
    const ulong FEATURE_BACKING_FILE = 0x01;
    const ulong FEATURE_RAW_BACKING  = 0x04;
    string _directory;

    /// <summary>Writes a QED image with whole clusters filled with a byte</summary>
    static void WriteQed(string path, ulong sectors, IEnumerable<(ulong cluster, byte fill)> clusters)
    {
        Qed image = new();

        image.Create(path, MediaType.GENERIC_HDD, new Dictionary<string, string>(), sectors, 0, 0, 512)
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

    /// <summary>Turns a QED image into a differencing one, as qemu-img create -b does</summary>
    static void SetBackingFile(string path, string backingFilename, ulong features, uint? offset = null)
    {
        byte[] name = System.Text.Encoding.UTF8.GetBytes(backingFilename);

        using FileStream fs     = new(path, FileMode.Open, FileAccess.ReadWrite);
        byte[]           header = new byte[64];
        fs.ReadExactly(header);

        BinaryPrimitives.WriteUInt64LittleEndian(header.AsSpan(16), features);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(56), offset ?? 64);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(60), (uint)name.Length);
        fs.Seek(0, SeekOrigin.Begin);
        fs.Write(header);

        if(offset is not null) return;

        fs.Write(name);
    }

    /// <summary>Writes a raw backing file of the given length with each sector filled with its number</summary>
    string WriteRawBacking(string name, long length, params ulong[] sectors)
    {
        string path = Path.Combine(_directory, name);

        using FileStream fs = new(path, FileMode.Create, FileAccess.Write);
        fs.SetLength(length);

        foreach(ulong sector in sectors)
        {
            fs.Seek((long)(sector * 512), SeekOrigin.Begin);
            fs.Write(SectorPattern(sector), 0, (int)Math.Min(512, length - (long)(sector * 512)));
        }

        return path;
    }

    static byte[] SectorPattern(ulong sector) => Enumerable.Repeat((byte)(sector % 251 + 1), 512).ToArray();

    static Qed OpenImage(string path, ErrorNumber expected = ErrorNumber.NoError)
    {
        ZZZNoFilter filter = new();
        filter.Open(path).Should().Be(ErrorNumber.NoError);

        Qed image = new();
        image.Open(filter).Should().Be(expected);

        return image;
    }

    static byte[] Read(Qed image, ulong sector)
    {
        image.ReadSector(sector, false, out byte[] buffer, out _).Should().Be(ErrorNumber.NoError);

        return buffer;
    }

    [Test]
    public void RawBackingFillsUnallocatedClusters()
    {
        string child = Path.Combine(_directory, "child.qed");
        WriteQed(child, SECTORS, [(0, 0xC0)]);
        WriteRawBacking("base.img", (long)(SECOND_L1_SECTOR + 16) * 512, 5, 130, SECOND_L1_SECTOR + 7);
        SetBackingFile(child, "base.img", FEATURE_BACKING_FILE | FEATURE_RAW_BACKING);

        Qed image = OpenImage(child);

        // Allocated in the child
        Read(image, 5).Should().OnlyContain(static b => b == 0xC0);

        // Unallocated L2 entry
        Read(image, 130).Should().Equal(SectorPattern(130));

        // Unallocated L1 entry
        Read(image, SECOND_L1_SECTOR + 7).Should().Equal(SectorPattern(SECOND_L1_SECTOR + 7));

        // Unallocated and not written in the backing file
        Read(image, 131).Should().OnlyContain(static b => b == 0);
    }

    [Test]
    public void ProbedQedBackingIsReadThroughItsPlugin()
    {
        string parent = Path.Combine(_directory, "parent.qed");
        WriteQed(parent, SECTORS, [(0, 0xA0), (1, 0xA1), (SECOND_L1_SECTOR / CLUSTER_SECTORS, 0xA2)]);

        string child = Path.Combine(_directory, "child.qed");
        WriteQed(child, SECTORS, [(0, 0xC0)]);
        SetBackingFile(child, "parent.qed", FEATURE_BACKING_FILE);

        Qed image = OpenImage(child);

        Read(image, 0).Should().OnlyContain(static b => b == 0xC0);
        Read(image, CLUSTER_SECTORS + 3).Should().OnlyContain(static b => b == 0xA1);
        Read(image, SECOND_L1_SECTOR).Should().OnlyContain(static b => b == 0xA2);
        Read(image, CLUSTER_SECTORS * 2).Should().OnlyContain(static b => b == 0);
    }

    [Test]
    public void UnrecognizedBackingFormatIsReadAsRaw()
    {
        string child = Path.Combine(_directory, "child.qed");
        WriteQed(child, SECTORS, []);
        WriteRawBacking("base.backing", 1048576, 9);
        SetBackingFile(child, "base.backing", FEATURE_BACKING_FILE);

        Read(OpenImage(child), 9).Should().Equal(SectorPattern(9));
    }

    [Test]
    public void ReadsPastTheEndOfTheBackingFileAreZeros()
    {
        string child = Path.Combine(_directory, "child.qed");
        WriteQed(child, SECTORS, []);

        // Backing file ends in the middle of sector 129
        WriteRawBacking("base.img", 129 * 512 + 256, 128, 129);
        SetBackingFile(child, "base.img", FEATURE_BACKING_FILE | FEATURE_RAW_BACKING);

        Qed image = OpenImage(child);

        Read(image, 128).Should().Equal(SectorPattern(128));

        byte[] straddling = Read(image, 129);
        straddling[..256].Should().Equal(SectorPattern(129)[..256]);
        straddling[256..].Should().OnlyContain(static b => b == 0);

        Read(image, SECOND_L1_SECTOR).Should().OnlyContain(static b => b == 0);
    }

    [Test]
    public void ZeroClustersAreNotReadFromTheBackingFile()
    {
        string child = Path.Combine(_directory, "child.qed");
        WriteQed(child, SECTORS, [(0, 0xC0), (1, 0xC1)]);
        WriteRawBacking("base.img", 1048576, 128);
        SetBackingFile(child, "base.img", FEATURE_BACKING_FILE | FEATURE_RAW_BACKING);

        // Mark the second cluster as a zero cluster, QED_CLUSTER_ZERO
        byte[] file     = File.ReadAllBytes(child);
        ulong  l1Offset = BinaryPrimitives.ReadUInt64LittleEndian(file.AsSpan(40));
        ulong  l2Offset = BinaryPrimitives.ReadUInt64LittleEndian(file.AsSpan((int)l1Offset));
        BinaryPrimitives.WriteUInt64LittleEndian(file.AsSpan((int)l2Offset + 8), 1);
        File.WriteAllBytes(child, file);

        Read(OpenImage(child), 128).Should().OnlyContain(static b => b == 0);
    }

    [Test]
    public void MissingBackingFileIsRefused()
    {
        string child = Path.Combine(_directory, "child.qed");
        WriteQed(child, SECTORS, []);
        SetBackingFile(child, "missing.img", FEATURE_BACKING_FILE);

        OpenImage(child, ErrorNumber.NoSuchFile);
    }

    [Test]
    public void BackingFilenameOutsideTheHeaderIsRefused()
    {
        string child = Path.Combine(_directory, "child.qed");
        WriteQed(child, SECTORS, []);
        WriteRawBacking("base.img", 1048576);
        SetBackingFile(child, "base.img", FEATURE_BACKING_FILE, 65536 - 4);

        OpenImage(child, ErrorNumber.InvalidArgument);
    }

    [Test]
    public void BackingChainThatLoopsIsRefused()
    {
        string child = Path.Combine(_directory, "child.qed");
        WriteQed(child, SECTORS, []);
        SetBackingFile(child, "child.qed", FEATURE_BACKING_FILE);

        OpenImage(child, ErrorNumber.InvalidArgument);
    }
}