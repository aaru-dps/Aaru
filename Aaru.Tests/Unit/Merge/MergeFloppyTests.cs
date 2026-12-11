// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : MergeFloppyTests.cs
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
using System.Linq;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;
using Aaru.Core;
using Aaru.Core.Image;
using Aaru.Filters;
using Aaru.Images;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Merge;

/// <summary>Merging floppy images track by track, with their physical layout</summary>
[TestFixture]
[Category("Unit")]
public class MergeFloppyTests
{
    [OneTimeSetUp]
    public void InitTest()
    {
        PluginBase.Init();

        // The merger records statistics, which are off with empty settings
        Aaru.Settings.Settings.Current ??= new Aaru.Settings.DicSettings();
    }

    [SetUp]
    public void SetUp() => _directory = Directory.CreateTempSubdirectory("aaru-merge-floppy-").FullName;

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, true);

    string _directory;

    static FloppyMapping Mapping(ushort cylinders) => new()
    {
        FirstLba        = 0,
        Region          = FloppyMappingRegion.User,
        FirstCylinder   = 0,
        LastCylinder    = (ushort)(cylinders - 1),
        FirstHead       = 0,
        LastHead        = 1,
        SectorsPerTrack = 9,
        FirstSectorId   = 1,
        SectorSize      = 512,
        SizeCode        = 2
    };

    static byte[] Data(ushort cylinder, byte head, ushort id) =>
        Enumerable.Repeat((byte)(cylinder * 16 + head * 8 + id), 512).ToArray();

    /// <summary>
    ///     Writes a 40 cylinder DOS disk with the given cylinders formatted. In the primary one, sector 3 of track 0 head
    ///     0 is errored and track 1 head 0 is missing; the secondary one has them right, and a protection sector 0xF7 on
    ///     track 2 head 1.
    /// </summary>
    string Write(string name, bool primary, ushort mappedCylinders = 40)
    {
        string path  = Path.Combine(_directory, name);
        var    image = new AaruFormat();

        image.Create(path, MediaType.DOS_525_DS_DD_9, new Dictionary<string, string>(), 720, 0, 0, 512)
             .Should()
             .BeTrue(image.ErrorMessage);

        image.SetFloppyMappings([Mapping(mappedCylinders)]).Should().BeTrue(image.ErrorMessage);

        for(ushort cylinder = 0; cylinder < 3; cylinder++)
        for(byte head = 0; head < 2; head++)
        {
            if(primary && cylinder == 1 && head == 0) continue;

            var sectors = new List<FloppySectorInfo>();
            var data    = new List<byte>();

            List<ushort> ids = Enumerable.Range(1, 9).Select(static r => (ushort)r).ToList();

            if(!primary && cylinder == 2 && head == 1) ids.Add(0xF7);

            foreach(ushort id in ids)
            {
                bool errored = primary && cylinder == 0 && head == 0 && id == 3;

                byte[] bytes = errored ? new byte[512] : Data(cylinder, head, id);

                sectors.Add(new FloppySectorInfo
                {
                    IdCylinder = cylinder,
                    IdHead     = head,
                    IdSector   = id,
                    IdSizeCode = 2,
                    Flags      = errored ? FloppySectorFlags.DataCrcError : FloppySectorFlags.None,
                    Status     = errored ? SectorStatus.Errored : SectorStatus.Dumped,
                    Offset     = (uint)data.Count,
                    Length     = 512
                });

                data.AddRange(bytes);
            }

            image.WriteFloppyTrack(new FloppyTrackInfo
                                   {
                                       Head     = head,
                                       Track    = cylinder,
                                       Encoding = FloppyEncoding.Mfm,
                                       Flags    = FloppyTrackFlags.Complete
                                   },
                                   sectors.ToArray(),
                                   data.ToArray())
                 .Should()
                 .BeTrue(image.ErrorMessage);
        }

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

    static AaruFormat Open(string path)
    {
        var filter = new ZZZNoFilter();
        filter.Open(path).Should().Be(ErrorNumber.NoError);

        var image = new AaruFormat();
        image.Open(filter).Should().Be(ErrorNumber.NoError);

        return image;
    }

    [Test]
    public void Merges_tracks_and_sectors_from_both_images()
    {
        string output = Path.Combine(_directory, "merged.aif");

        Merge(Write("primary.aif", true), Write("secondary.aif", false), output).Should().Be(ErrorNumber.NoError);

        AaruFormat merged = Open(output);

        merged.FloppyMappings.Should().Equal(Mapping(40));
        merged.FloppyTracks.Should().HaveCount(6);

        // The errored sector comes from the secondary image
        merged.ReadSector(2, false, out byte[] sector3, out SectorStatus status).Should().Be(ErrorNumber.NoError);
        sector3.Should().Equal(Data(0, 0, 3));
        status.Should().Be(SectorStatus.Dumped);

        // The track the primary image lacks, from the secondary one
        merged.ReadSector((1 * 2 + 0) * 9 + 4, false, out byte[] missing, out _).Should().Be(ErrorNumber.NoError);
        missing.Should().Equal(Data(1, 0, 5));

        // The protection sector only the secondary image has
        merged.GetFloppyTrackLayout(1, 2, 0, out _, out FloppySectorInfo[] extra).Should().Be(ErrorNumber.NoError);
        extra.Should().HaveCount(10);
        merged.FindFloppySector(1, 2, 0, 0xF7, 0, out uint slot).Should().Be(ErrorNumber.NoError);
        merged.ReadFloppySector(1, 2, 0, slot, out byte[] protection, out _).Should().Be(ErrorNumber.NoError);
        protection.Should().Equal(Data(2, 1, 0xF7));

        merged.Close();
    }

    [Test]
    public void Refuses_images_with_different_mappings()
    {
        string output = Path.Combine(_directory, "merged.aif");

        Merge(Write("primary.aif", true), Write("secondary.aif", false, 41), output)
           .Should()
           .Be(ErrorNumber.InvalidArgument);
    }
}