// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : MergeBitstreamTests.cs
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
using Aaru.Core;
using Aaru.Core.Image;
using Aaru.Filters;
using Aaru.Images;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Merge;

/// <summary>Merging images that hold bitstreams: the primary's tracks, and the secondary's for the others</summary>
[TestFixture]
[Category("Unit")]
public class MergeBitstreamTests
{
    [OneTimeSetUp]
    public void InitTest()
    {
        PluginBase.Init();

        // The merger records statistics, which are off with empty settings
        Aaru.Settings.Settings.Current ??= new Aaru.Settings.DicSettings();
    }

    [SetUp]
    public void SetUp() => _directory = Directory.CreateTempSubdirectory("aaru-merge-bits-").FullName;

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, true);

    string _directory;

    static byte[] Cells(int seed)
    {
        byte[] bits = new byte[12_500];
        new Random(seed).NextBytes(bits);

        return bits;
    }

    static BitstreamInfo Info(ushort track) => new()
    {
        Track           = track,
        Construction    = BitstreamConstruction.SingleRevolution,
        Encoding        = FloppyEncoding.Mfm,
        BitLength       = 100_000,
        NominalCellTime = 2_000_000
    };

    /// <summary>An HFE image of the given tracks, whose cells depend on the seed and the track</summary>
    string Hfe(string name, int seed, params ushort[] tracks)
    {
        string path  = Path.Combine(_directory, name);
        var    image = new HFE();
        image.Create(path, MediaType.Unknown, new Dictionary<string, string>(), 0, 0, 0, 0).Should().BeTrue();

        foreach(ushort t in tracks)
            image.WriteBitstream(Info(t), Cells(seed * 100 + t), [0], null, null, null, null)
                 .Should()
                 .Be(ErrorNumber.NoError, image.ErrorMessage);

        image.Close().Should().BeTrue(image.ErrorMessage);

        return path;
    }

    ErrorNumber Merge(string primary, string secondary, string output, bool force = false)
    {
        var merger = new Merger(primary, secondary, output, false, null, false, false, null, 64, null, null, null,
                                null, null, null, null, 0, null, null, null, 0, null, null,
                                new Dictionary<string, string>(), null, null, null, false, false, false, false, false,
                                false, false, false, 0, force);


        return merger.Start();
    }

    static IBitstreamImage Open(string path)
    {
        var filter = new ZZZNoFilter();
        filter.Open(path).Should().Be(ErrorNumber.NoError);

        IBitstreamImage image = path.EndsWith(".hfe") ? new HFE() : new AaruFormat();
        ((dynamic)image).Open(filter);

        return image;
    }

    [TestCase("merged.aif")]
    [TestCase("merged.hfe")]
    public void Primary_tracks_win_and_secondary_fills_the_rest(string name)
    {
        string output = Path.Combine(_directory, name);

        Merge(Hfe("primary.hfe", 1, 0, 1, 2), Hfe("secondary.hfe", 2, 1, 2, 3, 4), output)
           .Should()
           .Be(ErrorNumber.NoError);

        IBitstreamImage merged = Open(output);
        merged.GetAllBitstreams(out List<BitstreamInfo> list).Should().Be(ErrorNumber.NoError);
        list.Select(static b => (int)b.Track).Order().Should().Equal(0, 1, 2, 3, 4);

        for(ushort t = 0; t < 5; t++)
        {
            merged.ReadBitstream(0, t, 0, out _, out byte[] bits, out _).Should().Be(ErrorNumber.NoError);
            bits.Should().Equal(Cells((t <= 2 ? 1 : 2) * 100 + t), $"track {t}");
        }
    }

    /// <summary>A weak mask the output format cannot store stops the merge, unless forced</summary>
    [Test]
    public void Weak_masks_go_to_hfe_version_3()
    {
        string primary = Path.Combine(_directory, "primary.aif");
        var    image   = new AaruFormat();
        image.Create(primary, MediaType.Unknown, new Dictionary<string, string>(), 0, 0, 0, 512).Should().BeTrue();
        image.WriteBitstream(Info(0), Cells(1), [0], new byte[12_500], null, null, null)
             .Should()
             .Be(ErrorNumber.NoError, image.ErrorMessage);
        image.Close().Should().BeTrue(image.ErrorMessage);

        string secondary = Hfe("secondary.hfe", 2, 1);
        string output    = Path.Combine(_directory, "merged.hfe");

        // HFE holds weak masks since version 3, which the writer chooses for them: nothing is lost
        Merge(primary, secondary, output).Should().Be(ErrorNumber.NoError);

        Open(output).GetAllBitstreams(out List<BitstreamInfo> list).Should().Be(ErrorNumber.NoError);
        list.Should().HaveCount(2);
    }

    [Test]
    public void Bitstreams_only_cannot_merge_into_a_sector_image()
    {
        Merge(Hfe("primary.hfe", 1, 0), Hfe("secondary.hfe", 2, 1), Path.Combine(_directory, "merged.img"), true)
           .Should()
           .Be(ErrorNumber.UnsupportedMedia);
    }
}