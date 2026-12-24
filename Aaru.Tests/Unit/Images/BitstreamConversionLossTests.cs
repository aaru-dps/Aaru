// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : BitstreamConversionLossTests.cs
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
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Core.Image;
using Aaru.Filters;
using Aaru.Images;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Images;

/// <summary>What <see cref="ConversionLoss" /> reports converting images that hold bitstreams</summary>
[TestFixture]
[Category("Unit")]
public class BitstreamConversionLossTests
{
    [SetUp]
    public void SetUp() => _directory = Directory.CreateTempSubdirectory("aaru-bitloss-").FullName;

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, true);

    string _directory;

    static byte[] Cells(uint bitLength) => new byte[(bitLength + 7) / 8];

    static BitstreamInfo Info(uint head, ushort track, byte subTrack = 0,
                              BitstreamConstruction construction = BitstreamConstruction.Imported) => new()
    {
        Head            = head,
        Track           = track,
        SubTrack        = subTrack,
        Construction    = construction,
        Encoding        = FloppyEncoding.Mfm,
        BitLength       = 100_000,
        NominalCellTime = 2_000_000,
        Agreement       = 0xFFFF
    };

    static T Open<T>(T image, string path) where T : IBaseImage
    {
        var filter = new ZZZNoFilter();
        filter.Open(path).Should().Be(ErrorNumber.NoError);
        ((dynamic)image).Open(filter);

        return image;
    }

    string MakeHfe()
    {
        string path  = Path.Combine(_directory, "in.hfe");
        var    image = new HFE();
        image.Create(path, MediaType.Unknown, new Dictionary<string, string>(), 0, 0, 0, 0).Should().BeTrue();

        for(ushort t = 0; t < 4; t++)
            image.WriteBitstream(Info(0, t), Cells(100_000), [0], null, null, null, null)
                 .Should()
                 .Be(ErrorNumber.NoError, image.ErrorMessage);

        image.Close().Should().BeTrue(image.ErrorMessage);

        return path;
    }

    /// <summary>An AaruFormat image whose bitstreams have one of each thing HFE cannot store</summary>
    string MakeRichAaruFormat(ulong sectors)
    {
        string path  = Path.Combine(_directory, "rich.aif");
        var    image = new AaruFormat();
        image.Create(path, MediaType.DOS_35_DS_DD_9, new Dictionary<string, string>(), sectors, 0, 0, 512)
             .Should()
             .BeTrue(image.ErrorMessage);

        BitstreamCellRun[] runs = [new() { FirstCell = 0, CellTime = 2_000_000 }, new() { FirstCell = 10, CellTime = 1_000_000 }];
        BitstreamSource[] sources = [new() { CaptureIndex = 0, Revolution = 1, FirstCell = 0, LastCell = 99_999 }];

        BitstreamInfo splice = Info(0, 5);
        splice.Flags       = BitstreamFlags.HasWriteSplice;
        splice.WriteSplice = 50_000;

        (BitstreamInfo info, uint[] index, byte[] weak, BitstreamCellRun[] runs, BitstreamSource[] sources,
            string provenance)[] tracks =
            [
                (Info(0, 0), [0], Cells(100_000), null, null, null),                                  // weak mask
                (Info(0, 1), [0], null, runs, null, null),                                            // cell times
                (Info(0, 2), [0], null, null, sources, null),                                         // sources
                (Info(0, 3, construction: BitstreamConstruction.Joint), [0], null, null, null, "{}"), // provenance
                (Info(0, 3, 2), [0], null, null, null, null),                                         // sub-track
                (Info(0, 4), [0, 50_000], null, null, null, null),                                    // sector hole
                (Info(1, 4), [], null, null, null, null),                                             // no index
                (splice, [0], null, null, null, null),                                                // write splice
                (Info(1, 6), [0], null, null, null, "{\"format\":\"HFE\"}")                           // imported
            ];

        foreach((BitstreamInfo info, uint[] index, byte[] weak, BitstreamCellRun[] r, BitstreamSource[] s, string p) in
                tracks)
            image.WriteBitstream(info, Cells(100_000), index, weak, r, s, p)
                 .Should()
                 .Be(ErrorNumber.NoError, image.ErrorMessage);

        image.Close().Should().BeTrue(image.ErrorMessage);

        return path;
    }

    static List<ConversionLossItem> Analyze(IBaseImage input, IBaseWritableImage output) =>
        ConversionLoss.Analyze(input, output, input.Info.MediaType, 0, 0, false, false);

    [Test]
    public void Hfe_to_bitstream_formats_loses_nothing()
    {
        HFE input = Open(new HFE(), MakeHfe());

        Analyze(input, new HFE()).Should().BeEmpty();
        Analyze(input, new AaruFormat()).Should().BeEmpty();
    }

    [Test]
    public void Bitstreams_only_cannot_become_a_sector_image()
    {
        HFE input = Open(new HFE(), MakeHfe());

        List<ConversionLossItem> losses = Analyze(input, new ZZZRawImage());

        losses.Should().ContainSingle();
        losses[0].Kind.Should().Be(ConversionLossKind.Bitstreams);
        losses[0].Blocking.Should().BeTrue();
    }

    [Test]
    public void Sectors_and_bitstreams_to_a_sector_image_lose_the_bitstreams()
    {
        AaruFormat input = Open(new AaruFormat(), MakeRichAaruFormat(1440));

        List<ConversionLossItem> losses = Analyze(input, new ZZZRawImage());

        losses.Should().Contain(static l => l.Kind == ConversionLossKind.Bitstreams && !l.Blocking);
        losses.Should().NotContain(static l => l.Kind == ConversionLossKind.BitstreamDetails);
    }

    [Test]
    public void Everything_hfe_cannot_store_is_reported()
    {
        AaruFormat input = Open(new AaruFormat(), MakeRichAaruFormat(0));

        List<ConversionLossItem> details = Analyze(input, new HFE())
                                          .Where(static l => l.Kind == ConversionLossKind.BitstreamDetails)
                                          .ToList();

        // One each: sources, provenance of a decoded bitstream, sub-track, no index, write splice. HFE version 3 keeps
        // weak masks, cell times and sector holes. The imported bitstream's provenance is not a loss.
        details.Should().HaveCount(5);
        details.Should().OnlyContain(static l => !l.Blocking);
        details.Should().OnlyContain(static l => l.Description.Contains('1'));

        Analyze(input, new AaruFormat()).Should().BeEmpty();
    }
}