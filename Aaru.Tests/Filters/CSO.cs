using Aaru.Checksums;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.Helpers;
using FluentAssertions;
using NUnit.Framework;
using System.IO;

namespace Aaru.Tests.Filters;

[TestFixture]
public class CSO
{
    static readonly byte[] _expectedFile =
    [
        0xdf, 0x05, 0x80, 0x05, 0x46, 0xf7, 0x3e, 0x2a, 0x8a, 0xac, 0x8d, 0xb3, 0x37, 0x1e, 0xd5, 0x61,
    ];
    static readonly byte[] _expectedContents =
    [
        0x8f, 0x83, 0xe5, 0x09, 0xaa, 0xc1, 0x43, 0x72, 0x42, 0x20, 0x6d, 0xb0, 0x49, 0xb6, 0xf9, 0x03,
    ];
    readonly string _location = Path.Combine(Consts.TestFilesRoot, "Filters", "cso.cso");

    [Test]
    public void CheckContents()
    {
        IFilter filter = new Aaru.Filters.CSO();
        filter.Open(_location);
        Stream str = filter.GetDataForkStream();
        var data = new byte[63_488];
        str.EnsureRead(data, 0, 63_488);
        str.Close();
        str.Dispose();
        filter.Close();
        Md5Context.Data(data, out byte[] result);
        result.Should().Equal(_expectedContents);
    }

    [Test]
    public void CheckCorrectFile()
    {
        byte[] result = Md5Context.File(_location);
        result.Should().Equal(_expectedFile);
    }

    [Test]
    public void CheckFilterId()
    {
        IFilter filter = new Aaru.Filters.CSO();
        filter.Identify(_location).Should().BeTrue();
    }

    [Test]
    public void Test()
    {
        IFilter filter = new Aaru.Filters.CSO();
        filter.Open(_location).Should().Be(ErrorNumber.NoError);
        filter.DataForkLength.Should().Be(63_488);
        filter.GetDataForkStream().Should().NotBeNull();
        filter.ResourceForkLength.Should().Be(0);
        filter.GetResourceForkStream().Should().BeNull();
        filter.HasResourceFork.Should().BeFalse();
        filter.Close();
    }
}
