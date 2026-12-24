// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : AaruFormatBitstreamTests.cs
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
using System.Linq;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;
using Aaru.Filters;
using Aaru.Images;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Images;

/// <summary>Bitstreams in AaruFormat: every stream written and read back, alone and with sectors</summary>
[TestFixture]
[Category("Unit")]
public class AaruFormatBitstreamTests
{
    [SetUp]
    public void SetUp() => _directory = Directory.CreateTempSubdirectory("aaru-bits-").FullName;

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, true);

    string _directory;

    const string PROVENANCE = "{\"decoder\":\"unit test\",\"version\":1}";

    static byte[] Cells(uint bitLength, int seed)
    {
        byte[] bits = new byte[(bitLength + 7) / 8];
        new Random(seed).NextBytes(bits);

        if(bitLength % 8 != 0) bits[^1] &= (byte)(0xFF << (int)(8 - bitLength % 8));

        return bits;
    }

    static BitstreamInfo Info(uint head, ushort track, uint bitLength) => new()
    {
        Head            = head,
        Track           = track,
        Construction    = BitstreamConstruction.Composite,
        Encoding        = FloppyEncoding.Mfm,
        BitLength       = bitLength,
        NominalCellTime = 2_000_000,
        Agreement       = 9_950,
        Flags           = BitstreamFlags.HasWriteSplice,
        WriteSplice     = bitLength - 64
    };

    static readonly BitstreamCellRun[] Runs =
    [
        new()
        {
            FirstCell = 0,
            CellTime  = 2_000_000
        },
        new()
        {
            FirstCell = 40_000,
            CellTime  = 1_990_000
        }
    ];

    static readonly BitstreamSource[] Sources =
    [
        new()
        {
            CaptureIndex = 0,
            Revolution   = 2,
            FirstCell    = 0,
            LastCell     = 49_999
        },
        new()
        {
            CaptureIndex = 1,
            Revolution   = 0,
            FirstCell    = 50_000,
            LastCell     = 99_996
        }
    ];

    static AaruFormat OpenImage(string path)
    {
        var filter = new ZZZNoFilter();
        filter.Open(path).Should().Be(ErrorNumber.NoError);

        var image = new AaruFormat();
        image.Open(filter).Should().Be(ErrorNumber.NoError);

        return image;
    }

    string WriteImage(ulong sectors)
    {
        string path  = Path.Combine(_directory, "bits.aif");
        var    image = new AaruFormat();

        image.Create(path, MediaType.DOS_35_DS_DD_9, new Dictionary<string, string>(), sectors, 0, 0, 512)
             .Should()
             .BeTrue(image.ErrorMessage);

        if(sectors > 0)
            image.WriteSector(new byte[512], 0, false, SectorStatus.Dumped).Should().BeTrue(image.ErrorMessage);

        image.WriteBitstream(Info(0, 0, 99_997), Cells(99_997, 1), [0, 25_000], Cells(99_997, 2), Runs, Sources,
                             PROVENANCE)
             .Should()
             .Be(ErrorNumber.NoError, image.ErrorMessage);

        BitstreamInfo plain = Info(1, 0, 100_000);
        plain.Flags = BitstreamFlags.None;
        image.WriteBitstream(plain, Cells(100_000, 3), [0], null, null, null, null)
             .Should()
             .Be(ErrorNumber.NoError, image.ErrorMessage);

        // Readable before closing
        image.GetAllBitstreams(out List<BitstreamInfo> written).Should().Be(ErrorNumber.NoError);
        written.Should().HaveCount(2);

        image.Close().Should().BeTrue(image.ErrorMessage);

        return path;
    }

    void CheckImage(string path)
    {
        AaruFormat image = OpenImage(path);

        image.GetAllBitstreams(out List<BitstreamInfo> list).Should().Be(ErrorNumber.NoError);
        list.Should().HaveCount(2);

        image.ReadBitstream(0, 0, 0, out BitstreamInfo info, out byte[] bits, out uint[] index)
             .Should()
             .Be(ErrorNumber.NoError, image.ErrorMessage);

        bits.Should().Equal(Cells(99_997, 1));
        index.Should().Equal(0u, 25_000u);
        info.BitLength.Should().Be(99_997);
        info.Construction.Should().Be(BitstreamConstruction.Composite);
        info.Encoding.Should().Be(FloppyEncoding.Mfm);
        info.NominalCellTime.Should().Be(2_000_000);
        info.Agreement.Should().Be(9_950);
        info.Flags.Should().Be(BitstreamFlags.HasWeakMask | BitstreamFlags.HasWriteSplice);
        info.WriteSplice.Should().Be(99_997 - 64);

        image.ReadBitstreamWeakMask(0, 0, 0, out byte[] weak).Should().Be(ErrorNumber.NoError);
        weak.Should().Equal(Cells(99_997, 2));
        image.ReadBitstreamCellTimes(0, 0, 0, out BitstreamCellRun[] runs).Should().Be(ErrorNumber.NoError);
        runs.Should().Equal(Runs);
        image.ReadBitstreamSources(0, 0, 0, out BitstreamSource[] sources).Should().Be(ErrorNumber.NoError);
        sources.Should().Equal(Sources);
        image.ReadBitstreamProvenance(0, 0, 0, out string provenance).Should().Be(ErrorNumber.NoError);
        provenance.Should().Be(PROVENANCE);

        image.ReadBitstream(1, 0, 0, out info, out bits, out index).Should().Be(ErrorNumber.NoError);
        bits.Should().Equal(Cells(100_000, 3));
        index.Should().Equal(0u);
        info.Flags.Should().Be(BitstreamFlags.None);
        image.ReadBitstreamWeakMask(1, 0, 0, out _).Should().Be(ErrorNumber.NoData);
        image.ReadBitstreamCellTimes(1, 0, 0, out _).Should().Be(ErrorNumber.NoData);
        image.ReadBitstreamSources(1, 0, 0, out _).Should().Be(ErrorNumber.NoData);
        image.ReadBitstreamProvenance(1, 0, 0, out _).Should().Be(ErrorNumber.NoData);

        image.ReadBitstream(0, 1, 0, out _, out _, out _).Should().Be(ErrorNumber.SectorNotFound);

        image.Close();
    }

    [Test]
    public void ImageOfBitstreamsOnly() => CheckImage(WriteImage(0));

    [Test]
    public void ImageWithSectorsAndBitstreams() => CheckImage(WriteImage(1440));

    [Test]
    public void ImageOfFluxAndBitstreamsWithoutSectors()
    {
        string path  = Path.Combine(_directory, "flux_bits.aif");
        var    image = new AaruFormat();

        image.Create(path, MediaType.DOS_35_DS_DD_9, new Dictionary<string, string>(), 0, 0, 0, 512)
             .Should()
             .BeTrue(image.ErrorMessage);

        byte[] flux  = Enumerable.Repeat((byte)0x30, 512).ToArray();
        byte[] index = new byte[16];

        image.WriteFluxCapture(41_619, 41_619, index, flux, 0, 0, 0, 0)
             .Should()
             .Be(ErrorNumber.NoError, image.ErrorMessage);

        image.WriteBitstream(Info(0, 0, 99_997), Cells(99_997, 1), [0, 25_000], Cells(99_997, 2), Runs, Sources,
                             PROVENANCE)
             .Should()
             .Be(ErrorNumber.NoError, image.ErrorMessage);

        image.Close().Should().BeTrue(image.ErrorMessage);

        image = OpenImage(path);
        image.Info.Sectors.Should().Be(0);
        image.FluxCaptures.Should().ContainSingle();
        image.ReadFluxCapture(0, 0, 0, 0, out _, out _, out byte[] readIndex, out byte[] readFlux)
             .Should()
             .Be(ErrorNumber.NoError);
        readFlux.Should().Equal(flux);
        readIndex.Should().Equal(index);

        image.GetAllBitstreams(out List<BitstreamInfo> list).Should().Be(ErrorNumber.NoError);
        list.Should().ContainSingle();
        image.ReadBitstream(0, 0, 0, out _, out byte[] bits, out _).Should().Be(ErrorNumber.NoError);
        bits.Should().Equal(Cells(99_997, 1));
        image.ReadSector(0, false, out _, out _).Should().NotBe(ErrorNumber.NoError, "the image has no sectors");
        image.Close();
    }

    [Test]
    public void ImageWithoutBitstreamsListsNone()
    {
        string path  = Path.Combine(_directory, "sectors.aif");
        var    image = new AaruFormat();

        image.Create(path, MediaType.DOS_35_DS_DD_9, new Dictionary<string, string>(), 1440, 0, 0, 512)
             .Should()
             .BeTrue(image.ErrorMessage);

        image.Close().Should().BeTrue(image.ErrorMessage);

        image = OpenImage(path);
        image.GetAllBitstreams(out List<BitstreamInfo> list).Should().Be(ErrorNumber.NoError);
        list.Should().BeEmpty();
        image.ReadBitstream(0, 0, 0, out _, out _, out _).Should().Be(ErrorNumber.SectorNotFound);
        image.Close();
    }

    [Test]
    public void InvalidBitstreamIsRefused()
    {
        string path  = Path.Combine(_directory, "invalid.aif");
        var    image = new AaruFormat();

        image.Create(path, MediaType.DOS_35_DS_DD_9, new Dictionary<string, string>(), 1440, 0, 0, 512)
             .Should()
             .BeTrue(image.ErrorMessage);

        image.WriteBitstream(Info(0, 0, 1000), Cells(1000, 1), [500, 10], null, null, null, null)
             .Should()
             .Be(ErrorNumber.InvalidArgument, "index offsets must increase");

        image.WriteBitstream(Info(0, 0, 1000), new byte[10], [0], null, null, null, null)
             .Should()
             .Be(ErrorNumber.InvalidArgument, "the cells must cover the length");

        image.Close().Should().BeTrue(image.ErrorMessage);
    }
}