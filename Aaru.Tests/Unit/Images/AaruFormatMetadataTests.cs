// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : AaruFormatMetadataTests.cs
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
using Aaru.CommonTypes;
using Aaru.CommonTypes.AaruMetadata;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;
using Aaru.Core;
using Aaru.Filters;
using Aaru.Images;
using FluentAssertions;
using NUnit.Framework;
using Directory = System.IO.Directory;
using Track = Aaru.CommonTypes.Structs.Track;
using TrackType = Aaru.CommonTypes.Enums.TrackType;

namespace Aaru.Tests.Unit.Images;

[TestFixture]
[Category("Unit")]
public class AaruFormatMetadataTests
{
    [OneTimeSetUp]
    public void InitTest() => PluginBase.Init();

    [SetUp]
    public void SetUp() => _directory = Directory.CreateTempSubdirectory("aaru-metadata-").FullName;

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, true);

    const ulong SECTORS = 100;
    string      _directory;

    static void WriteImage(string path, Metadata metadata)
    {
        var image = new AaruFormat();

        image.Create(path, MediaType.CDROM, new Dictionary<string, string>(), SECTORS, 0, 0, 2352)
             .Should()
             .BeTrue(image.ErrorMessage);

        image.SetTracks([
                            new Track
                            {
                                Sequence          = 1,
                                Session           = 1,
                                StartSector       = 0,
                                EndSector         = SECTORS - 1,
                                Type              = TrackType.CdMode1,
                                BytesPerSector    = 2048,
                                RawBytesPerSector = 2352,
                                SubchannelType    = TrackSubchannelType.None,
                                Indexes = new Dictionary<ushort, int>
                                {
                                    [1] = 0
                                }
                            }
                        ])
             .Should()
             .BeTrue(image.ErrorMessage);

        var status = new SectorStatus[SECTORS];
        Array.Fill(status, SectorStatus.Dumped);

        image.WriteSectorsLong(new byte[2352 * SECTORS], 0, false, (uint)SECTORS, status)
             .Should()
             .BeTrue(image.ErrorMessage);

        if(metadata != null) image.SetMetadata(metadata).Should().BeTrue(image.ErrorMessage);

        image.Close().Should().BeTrue(image.ErrorMessage);
    }

    static Metadata ReadMetadata(string path)
    {
        var filter = new ZZZNoFilter();
        filter.Open(path).Should().Be(ErrorNumber.NoError);

        var image = new AaruFormat();
        image.Open(filter).Should().Be(ErrorNumber.NoError);

        return image.AaruMetadata;
    }

    [Test]
    public void MediaTypeChangedAfterCreateIsKept()
    {
        string     path  = Path.Combine(_directory, "mediatype.aif");
        AaruFormat image = new();

        image.Create(path, MediaType.Unknown, new Dictionary<string, string>(), 2880, 0, 0, 512)
             .Should()
             .BeTrue(image.ErrorMessage);

        for(ulong s = 0; s < 2880; s++) image.WriteSector(new byte[512], s, false, SectorStatus.Dumped);

        image.SetMediaType(MediaType.DOS_35_HD).Should().BeTrue(image.ErrorMessage);
        image.Info.MediaType.Should().Be(MediaType.DOS_35_HD);
        image.Close().Should().BeTrue(image.ErrorMessage);

        AaruFormat read = new();
        read.Open(PluginRegister.Singleton.GetFilter(path)).Should().Be(ErrorNumber.NoError);
        read.Info.MediaType.Should().Be(MediaType.DOS_35_HD);

        // Only while writing
        read.SetMediaType(MediaType.DOS_35_ED).Should().BeFalse();
        read.Close();
    }

    [Test]
    public void OpticalDiscMetadataRoundTrips()
    {
        var written = new Metadata
        {
            Name = "Test disc",
            OpticalDiscs =
            [
                new OpticalDisc
                {
                    Offset       = -647,
                    PartNumber   = "PN-0001",
                    SerialNumber = "SN-0002",
                    RingCode =
                    [
                        new LayeredText
                        {
                            Text = "IFPI L123"
                        }
                    ],
                    MouldText =
                    [
                        new LayeredText
                        {
                            Layer = 0,
                            Text  = "MADE IN EU"
                        }
                    ]
                }
            ]
        };

        string path = Path.Combine(_directory, "metadata.aif");
        WriteImage(path, written);

        Metadata read = ReadMetadata(path);

        read.Should().NotBeNull();
        read.Name.Should().Be("Test disc");
        read.OpticalDiscs.Should().ContainSingle();
        read.OpticalDiscs[0].Offset.Should().Be(-647);
        read.OpticalDiscs[0].PartNumber.Should().Be("PN-0001");
        read.OpticalDiscs[0].SerialNumber.Should().Be("SN-0002");
        read.OpticalDiscs[0].RingCode.Should().ContainSingle().Which.Text.Should().Be("IFPI L123");
        read.OpticalDiscs[0].MouldText.Should().ContainSingle().Which.Text.Should().Be("MADE IN EU");
    }

    [Test]
    public void MetadataSurvivesSecondConversion()
    {
        var written = new Metadata
        {
            OpticalDiscs =
            [
                new OpticalDisc
                {
                    Offset = 6
                }
            ]
        };

        string first  = Path.Combine(_directory, "first.aif");
        string second = Path.Combine(_directory, "second.aif");

        WriteImage(first,  written);
        WriteImage(second, ReadMetadata(first));

        ReadMetadata(second).OpticalDiscs.Should().ContainSingle().Which.Offset.Should().Be(6);
    }
}