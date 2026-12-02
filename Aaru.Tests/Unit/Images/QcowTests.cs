// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : QcowTests.cs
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

/// <summary>Reading differencing QCOW images, whose unallocated clusters come from a backing file</summary>
[TestFixture]
[Category("Unit")]
public class QcowTests
{
    [OneTimeSetUp]
    public void InitTest() => PluginBase.Init();

    [SetUp]
    public void SetUp() => _directory = Directory.CreateTempSubdirectory("aaru-qcow-backing-").FullName;

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, true);

    /// <summary>8 MiB, four L2 tables of 2 MiB each</summary>
    const ulong SECTORS = 16384;
    /// <summary>Sectors in a 4 KiB cluster, as written by Aaru</summary>
    const ulong CLUSTER_SECTORS = 8;
    /// <summary>First sector covered by the third L1 entry</summary>
    const ulong THIRD_L1_SECTOR = 8192;
    /// <summary>
    ///     Cluster in the last L2 table, written so files are at least 512 bytes as QEMU makes them, not read by tests
    /// </summary>
    const ulong FILLER_CLUSTER = 2000;
    string _directory;

    /// <summary>Writes a QCOW image with whole clusters filled with a byte</summary>
    static void WriteQcow(string path, IEnumerable<(ulong cluster, byte fill)> clusters)
    {
        Qcow image = new();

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

    /// <summary>Turns a QCOW image into a differencing one, with the backing filename at the end of the file</summary>
    static void SetBackingFile(string path, string backingFilename, uint? length = null)
    {
        byte[] name = Encoding.UTF8.GetBytes(backingFilename);

        using FileStream fs     = new(path, FileMode.Open, FileAccess.ReadWrite);
        long             offset = fs.Length;
        byte[]           header = new byte[48];
        fs.ReadExactly(header);

        BinaryPrimitives.WriteUInt64BigEndian(header.AsSpan(8),  (ulong)offset);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(16), length ?? (uint)name.Length);
        fs.Seek(0, SeekOrigin.Begin);
        fs.Write(header);
        fs.Seek(offset, SeekOrigin.Begin);
        fs.Write(name);

        // Room for an overlong name to be read
        if(length > name.Length) fs.Write(new byte[(int)length - name.Length]);
    }

    static Qcow OpenImage(string path, ErrorNumber expected = ErrorNumber.NoError)
    {
        ZZZNoFilter filter = new();
        filter.Open(path).Should().Be(ErrorNumber.NoError);

        Qcow image = new();
        image.Open(filter).Should().Be(expected);

        return image;
    }

    static byte[] Read(Qcow image, ulong sector)
    {
        image.ReadSector(sector, false, out byte[] buffer, out _).Should().Be(ErrorNumber.NoError);

        return buffer;
    }

    [Test]
    public void ProbedQcowBackingFillsUnallocatedClusters()
    {
        string parent = Path.Combine(_directory, "parent.qcow");
        WriteQcow(parent, [(0, 0xA0), (1, 0xA1), (THIRD_L1_SECTOR / CLUSTER_SECTORS, 0xA2)]);

        string child = Path.Combine(_directory, "child.qcow");
        WriteQcow(child, [(0, 0xC0)]);
        SetBackingFile(child, "parent.qcow");

        Qcow image = OpenImage(child);

        // Allocated in the child
        Read(image, 3).Should().OnlyContain(static b => b == 0xC0);

        // Unallocated L2 entry
        Read(image, CLUSTER_SECTORS + 3).Should().OnlyContain(static b => b == 0xA1);

        // Unallocated L1 entry
        Read(image, THIRD_L1_SECTOR).Should().OnlyContain(static b => b == 0xA2);

        // Unallocated in both
        Read(image, CLUSTER_SECTORS * 2).Should().OnlyContain(static b => b == 0);
    }

    [Test]
    public void BackingOfAnotherQemuFormatIsReadThroughItsPlugin()
    {
        string parent = Path.Combine(_directory, "parent.qed");
        Qed    qed    = new();

        qed.Create(parent, MediaType.GENERIC_HDD, new Dictionary<string, string>(), SECTORS, 0, 0, 512)
           .Should()
           .BeTrue(qed.ErrorMessage);

        qed.WriteSector(Enumerable.Repeat((byte)0xB5, 512).ToArray(), 100, false, SectorStatus.Dumped)
           .Should()
           .BeTrue(qed.ErrorMessage);

        qed.Close().Should().BeTrue(qed.ErrorMessage);

        string child = Path.Combine(_directory, "child.qcow");
        WriteQcow(child, [(FILLER_CLUSTER, 0xEE)]);
        SetBackingFile(child, "parent.qed");

        Read(OpenImage(child), 100).Should().OnlyContain(static b => b == 0xB5);
    }

    [Test]
    public void UnrecognizedBackingIsReadAsRawAndZeroFilledPastItsEnd()
    {
        // Ends in the middle of sector 9
        byte[] raw = new byte[9 * 512 + 256];
        raw.AsSpan(9 * 512).Fill(0x5A);
        raw.AsSpan(4 * 512, 512).Fill(0x4A);
        File.WriteAllBytes(Path.Combine(_directory, "base.backing"), raw);

        string child = Path.Combine(_directory, "child.qcow");
        WriteQcow(child, [(FILLER_CLUSTER, 0xEE)]);
        SetBackingFile(child, "base.backing");

        Qcow image = OpenImage(child);

        Read(image, 4).Should().OnlyContain(static b => b == 0x4A);

        byte[] straddling = Read(image, 9);
        straddling[..256].Should().OnlyContain(static b => b == 0x5A);
        straddling[256..].Should().OnlyContain(static b => b == 0);

        Read(image, THIRD_L1_SECTOR).Should().OnlyContain(static b => b == 0);
    }

    [Test]
    public void MissingBackingFileIsRefused()
    {
        string child = Path.Combine(_directory, "child.qcow");
        WriteQcow(child, [(FILLER_CLUSTER, 0xEE)]);
        SetBackingFile(child, "missing.img");

        OpenImage(child, ErrorNumber.NoSuchFile);
    }

    [Test]
    public void BackingFilenameLongerThanQemuReadsIsRefused()
    {
        string child = Path.Combine(_directory, "child.qcow");
        WriteQcow(child, [(FILLER_CLUSTER, 0xEE)]);
        SetBackingFile(child, "base.img", 1024);

        OpenImage(child, ErrorNumber.InvalidArgument);
    }

    [Test]
    public void BackingChainThatLoopsIsRefused()
    {
        string child = Path.Combine(_directory, "child.qcow");
        WriteQcow(child, [(FILLER_CLUSTER, 0xEE)]);
        SetBackingFile(child, "child.qcow");

        OpenImage(child, ErrorNumber.InvalidArgument);
    }
}