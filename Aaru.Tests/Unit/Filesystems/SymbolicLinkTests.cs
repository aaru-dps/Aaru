// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : SymbolicLinkTests.cs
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
using System.Collections.Generic;
using System.IO;
using System.Text;
using Aaru.CommonTypes;
using FileSystem = Aaru.CommonTypes.AaruMetadata.FileSystem;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Core;
using FluentAssertions;
using NUnit.Framework;
using FileAttributes = Aaru.CommonTypes.Structs.FileAttributes;
using FileSystemInfo = Aaru.CommonTypes.Structs.FileSystemInfo;
using Partition = Aaru.CommonTypes.Partition;

namespace Aaru.Tests.Unit.Filesystems;

[TestFixture]
[Category("Unit")]
public class SymbolicLinkTests
{
    [SetUp]
    public void SetUp()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "aaru-symlink-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    [TearDown]
    public void TearDown()
    {
        if(Directory.Exists(_tempDir)) Directory.Delete(_tempDir, true);
    }

    string _tempDir;

    static void IgnoreIfNotPermitted(ErrorNumber error)
    {
        if(error == ErrorNumber.AccessDenied && OperatingSystem.IsWindows())
            Assert.Ignore("Creating symbolic links needs privileges on Windows");
    }

    [Test]
    public void CreatesRelativeLinkWithVerbatimTarget()
    {
        var    fs      = new FakeFilesystem(new Dictionary<string, string> { ["/dir/link"] = "../target" });
        string outPath = Path.Combine(_tempDir, "link");

        ErrorNumber error = SymbolicLink.Extract(fs, "/dir/link", outPath, out string target);
        IgnoreIfNotPermitted(error);

        error.Should().Be(ErrorNumber.NoError);
        target.Should().Be("../target");
        new FileInfo(outPath).LinkTarget.Should().Be(OperatingSystem.IsWindows() ? "..\\target" : "../target");
        SymbolicLink.IsSymbolicLink(outPath).Should().BeTrue();
    }

    [Test]
    public void CreatesDanglingAbsoluteLink()
    {
        var    fs      = new FakeFilesystem(new Dictionary<string, string> { ["/abs"] = "/nonexistent/file" });
        string outPath = Path.Combine(_tempDir, "abs");

        ErrorNumber error = SymbolicLink.Extract(fs, "/abs", outPath, out _);
        IgnoreIfNotPermitted(error);

        error.Should().Be(ErrorNumber.NoError);
        SymbolicLink.IsSymbolicLink(outPath).Should().BeTrue();

        new FileInfo(outPath).LinkTarget.Should()
                             .Be(OperatingSystem.IsWindows() ? "\\nonexistent\\file" : "/nonexistent/file");
    }

    [Test]
    public void ReadLinkFailureIsPropagated()
    {
        var    fs      = new FakeFilesystem(new Dictionary<string, string>());
        string outPath = Path.Combine(_tempDir, "missing");

        ErrorNumber error = SymbolicLink.Extract(fs, "/missing", outPath, out string target);

        error.Should().Be(ErrorNumber.NoSuchFile);
        target.Should().BeNull();
        SymbolicLink.IsSymbolicLink(outPath).Should().BeFalse();
        File.Exists(outPath).Should().BeFalse();
    }

    [Test]
    public void ExistingOutputIsNotOverwritten()
    {
        var    fs      = new FakeFilesystem(new Dictionary<string, string> { ["/link"] = "target" });
        string outPath = Path.Combine(_tempDir, "link");
        File.WriteAllText(outPath, "data");

        ErrorNumber error = SymbolicLink.Extract(fs, "/link", outPath, out _);

        error.Should().NotBe(ErrorNumber.NoError);
        SymbolicLink.IsSymbolicLink(outPath).Should().BeFalse();
        File.ReadAllText(outPath).Should().Be("data");
    }

    [Test]
    public void RegularFileAndMissingPathAreNotSymbolicLinks()
    {
        string file = Path.Combine(_tempDir, "file");
        File.WriteAllText(file, "data");

        SymbolicLink.IsSymbolicLink(file).Should().BeFalse();
        SymbolicLink.IsSymbolicLink(Path.Combine(_tempDir, "nothing")).Should().BeFalse();
    }

#region Nested type: FakeFilesystem

    sealed class FakeFilesystem(Dictionary<string, string> links) : IReadOnlyFilesystem
    {
        public string Name   => "Fake";
        public Guid   Id     => Guid.Empty;
        public string Author => "Aaru";

        public bool Identify(IMediaImage imagePlugin, Partition partition) => false;

        public void GetInformation(IMediaImage    imagePlugin, Partition partition, Encoding encoding,
                                   out string     information, out FileSystem metadata)
        {
            information = null;
            metadata    = null;
        }

        public FileSystem Metadata => null;

        public IEnumerable<(string name, Type type, string description)> SupportedOptions => [];

        public Dictionary<string, string> Namespaces => null;

        public ErrorNumber Mount(IMediaImage                imagePlugin, Partition partition, Encoding encoding,
                                 Dictionary<string, string> options,     string    @namespace) =>
            ErrorNumber.NoError;

        public ErrorNumber Unmount() => ErrorNumber.NoError;

        public ErrorNumber ListXAttr(string path, out List<string> xattrs)
        {
            xattrs = null;

            return ErrorNumber.NotSupported;
        }

        public ErrorNumber GetXattr(string path, string xattr, ref byte[] buf) => ErrorNumber.NotSupported;

        public ErrorNumber StatFs(out FileSystemInfo stat)
        {
            stat = null;

            return ErrorNumber.NotSupported;
        }

        public ErrorNumber Stat(string path, out FileEntryInfo stat)
        {
            stat = null;

            if(!links.ContainsKey(path)) return ErrorNumber.NoSuchFile;

            stat = new FileEntryInfo
            {
                Attributes = FileAttributes.Symlink
            };

            return ErrorNumber.NoError;
        }

        public ErrorNumber ReadLink(string path, out string dest)
        {
            if(links.TryGetValue(path, out dest)) return ErrorNumber.NoError;

            dest = null;

            return ErrorNumber.NoSuchFile;
        }

        public ErrorNumber OpenFile(string path, out IFileNode node)
        {
            node = null;

            return ErrorNumber.NotSupported;
        }

        public ErrorNumber CloseFile(IFileNode node) => ErrorNumber.NotSupported;

        public ErrorNumber ReadFile(IFileNode node, long length, byte[] buffer, out long read)
        {
            read = 0;

            return ErrorNumber.NotSupported;
        }

        public ErrorNumber OpenDir(string path, out IDirNode node)
        {
            node = null;

            return ErrorNumber.NotSupported;
        }

        public ErrorNumber CloseDir(IDirNode node) => ErrorNumber.NotSupported;

        public ErrorNumber ReadDir(IDirNode node, out string filename)
        {
            filename = null;

            return ErrorNumber.NotSupported;
        }
    }

#endregion
}