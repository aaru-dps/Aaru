// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : PbitTests.cs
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

using System.Collections.Generic;
using System.IO;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;
using Aaru.Filters;
using Aaru.Images;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Images;

/// <summary>Writing and reading the PCE emulator's older bitstream images</summary>
[TestFixture]
[Category("Unit")]
public class PbitTests
{
    [SetUp]
    public void SetUp() => _directory = Directory.CreateTempSubdirectory("aaru-pbit-").FullName;

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, true);

    string _directory;

    PBIT Create(out string path)
    {
        path = Path.Combine(_directory, "test.pbit");
        PBIT image = new();

        image.Create(path, MediaType.Unknown, new Dictionary<string, string>(), 0, 0, 0, 0)
             .Should()
             .BeTrue(image.ErrorMessage);

        return image;
    }

    static PBIT Open(string path)
    {
        ZZZNoFilter filter = new();
        filter.Open(path).Should().Be(ErrorNumber.NoError);

        PBIT image = new();
        image.Identify(filter).Should().BeTrue();
        image.Open(filter).Should().Be(ErrorNumber.NoError);

        return image;
    }

    [Test]
    public void TracksRoundTrip()
    {
        PBIT image = Create(out string path);

        for(ushort t = 0; t < 10; t++)
        {
            image.WriteBitstream(PriTests.Info(0, t, 50_001, 4_000_000), PriTests.Cells(50_001, t), [0], null, null,
                                 null, null)
                 .Should()
                 .Be(ErrorNumber.NoError, image.ErrorMessage);
        }

        image.SetImageInfo(new ImageInfo
              {
                  Comments = "Bits"
              })
             .Should()
             .BeTrue();

        image.Close().Should().BeTrue(image.ErrorMessage);

        image = Open(path);
        image.Info.Comments.Should().Be("Bits");
        image.GetAllBitstreams(out List<BitstreamInfo> list).Should().Be(ErrorNumber.NoError);
        list.Should().HaveCount(10);

        for(ushort t = 0; t < 10; t++)
        {
            image.ReadBitstream(0, t, 0, out BitstreamInfo info, out byte[] bits, out uint[] index)
                 .Should()
                 .Be(ErrorNumber.NoError);

            bits.Should().Equal(PriTests.Cells(50_001, t));
            index.Should().Equal(0u);
            info.BitLength.Should().Be(50_001);
            info.NominalCellTime.Should().Be(4_000_000);
        }
    }

    [Test]
    public void TracksWhoseCellTimeChangesAreRefused()
    {
        PBIT image = Create(out _);

        BitstreamCellRun[] runs =
        [
            new()
            {
                FirstCell = 0,
                CellTime  = 2_000_000
            },
            new()
            {
                FirstCell = 100,
                CellTime  = 2_200_000
            }
        ];

        image.WriteBitstream(PriTests.Info(0, 0, 1000), PriTests.Cells(1000, 0), [0], null, runs, null, null)
             .Should()
             .Be(ErrorNumber.NotSupported);
    }

    [Test]
    public void ReadsATrackHeaderWithFlags()
    {
        string path = Path.Combine(_directory, "handmade.pbit");

        File.WriteAllBytes(path,
                           [
                               .. PriTests.Chunk("PBIT", new byte[8]),
                               .. PriTests.Chunk("TRAK", PriTests.BigEndian(3, 0, 16, 500_000, 0)),
                               .. PriTests.Chunk("DATA", [0x44, 0x89]), .. PriTests.Chunk("END ", [])
                           ]);

        PBIT image = Open(path);
        image.ReadBitstream(0, 3, 0, out BitstreamInfo info, out byte[] bits, out _).Should().Be(ErrorNumber.NoError);
        info.BitLength.Should().Be(16);
        info.NominalCellTime.Should().Be(2_000_000);
        bits.Should().Equal(0x44, 0x89);

        // A PRI file is not a PBIT one
        File.WriteAllBytes(path, [.. PriTests.Chunk("PRI ", new byte[4]), .. PriTests.Chunk("END ", [])]);
        ZZZNoFilter filter = new();
        filter.Open(path);
        new PBIT().Identify(filter).Should().BeFalse();
    }
}