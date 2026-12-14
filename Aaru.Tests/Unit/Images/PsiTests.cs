// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : PsiTests.cs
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
using Aaru.Filters;
using Aaru.Images;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Images;

/// <summary>Writing and reading the PCE emulator's sector images</summary>
[TestFixture]
[Category("Unit")]
public class PsiTests
{
    [SetUp]
    public void SetUp() => _directory = Directory.CreateTempSubdirectory("aaru-psi-").FullName;

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, true);

    string _directory;

    internal static byte[] Data(int length, int seed)
    {
        byte[] data = new byte[length];
        new Random(seed).NextBytes(data);

        return data;
    }

    /// <summary>A sector of an MFM track, its data at an offset of the track's</summary>
    static FloppySectorInfo Sector(ushort cylinder, byte head, ushort sector, byte sizeCode, uint offset, uint length,
                                   FloppySectorFlags flags = FloppySectorFlags.None,
                                   SectorStatus status = SectorStatus.Dumped) => new()
    {
        IdCylinder = cylinder,
        IdHead     = head,
        IdSector   = sector,
        IdSizeCode = sizeCode,
        Offset     = offset,
        Length     = length,
        Flags      = flags,
        Status     = status
    };

    /// <summary>
    ///     Writes a disk with every kind of sector: an MFM track with deleted, errored, misplaced, uniform, dataless,
    ///     positioned and twin sectors, an FM track and a Macintosh GCR one
    /// </summary>
    /// <param name="image">Image created to write</param>
    /// <param name="weakMasks">If the format stores weak masks</param>
    internal static void WriteDisk(IWritableFloppyImage image, bool weakMasks)
    {
        // MFM double density
        byte[] mfm = [.. Data(512, 1), .. Data(512, 2), .. Data(512, 3), .. Enumerable.Repeat((byte)0xE5, 512),
                      .. Data(512, 5), .. Data(512, 6), .. Data(256, 7), .. Data(512, 8)];

        FloppySectorInfo[] sectors =
        [
            Sector(0, 0, 1, 2, 0,    512),
            Sector(0, 0, 2, 2, 512,  512, FloppySectorFlags.DeletedMark),
            Sector(0, 0, 3, 2, 1024, 512, FloppySectorFlags.DataCrcError, SectorStatus.Errored),
            Sector(5, 1, 4, 2, 1536, 512, FloppySectorFlags.IdMismatch),
            Sector(0, 0, 5, 2, 0,    0,   FloppySectorFlags.NoDataField, SectorStatus.NotDumped),
            Sector(0, 0, 6, 2, 2048, 512),
            Sector(0, 0, 6, 2, 2560, 512),
            Sector(0, 0, 7, 1, 3072, 256),
            Sector(0, 0, 8, 3, 3328, 512)
        ];

        sectors[5].BitOffset = 2000;
        sectors[6].BitOffset = 2000;
        sectors[6].TwinIndex = 1;

        image.WriteFloppyTrack(new FloppyTrackInfo
              {
                  Head         = 0,
                  Track        = 0,
                  Encoding     = FloppyEncoding.Mfm,
                  DataRateKbps = 250
              }, sectors, mfm)
             .Should()
             .BeTrue(image.ErrorMessage);

        byte[] weak = new byte[512];
        weak[100] = 0xF0;

        image.WriteFloppySectorTag(0, 0, 0, 5, SectorTagType.FloppyWeakMask, weak).Should().Be(weakMasks);

        // FM single density
        image.WriteFloppyTrack(new FloppyTrackInfo
              {
                  Head         = 0,
                  Track        = 1,
                  Encoding     = FloppyEncoding.Fm,
                  DataRateKbps = 125
              }, [Sector(1, 0, 1, 0, 0, 128), Sector(1, 0, 2, 0, 128, 128)], Data(256, 10))
             .Should()
             .BeTrue(image.ErrorMessage);

        // Macintosh GCR, with tags after the data in the long sectors
        FloppySectorInfo[] gcr = [Sector(2, 0, 0, 2, 0, 524), Sector(2, 0, 1, 2, 524, 524)];
        gcr[0].IdFormat = 0x22;
        gcr[1].IdFormat = 0x22;
        gcr[0].Flags    = FloppySectorFlags.NoSizeCode;
        gcr[1].Flags    = FloppySectorFlags.NoSizeCode;

        image.WriteFloppyTrackLong(new FloppyTrackInfo
              {
                  Head     = 0,
                  Track    = 2,
                  Encoding = FloppyEncoding.SonyGcr
              }, gcr, [.. Data(512, 20), .. Data(12, 21), .. Data(512, 22), .. Data(12, 23)])
             .Should()
             .BeTrue(image.ErrorMessage);
    }

    /// <summary>Checks a disk written by <see cref="WriteDisk" /> reads back as it was written</summary>
    internal static void CheckDisk(IFloppyImage image, bool weakMasks, bool positions)
    {
        image.FloppyTracks.Should().HaveCount(3);

        image.GetFloppyTrackLayout(0, 0, 0, out FloppyTrackInfo track, out FloppySectorInfo[] sectors)
             .Should()
             .Be(ErrorNumber.NoError);

        track.Encoding.Should().Be(FloppyEncoding.Mfm);
        track.DataRateKbps.Should().Be(250);
        sectors.Should().HaveCount(9);
        sectors.Select(static s => s.IdSector).Should().Equal(1, 2, 3, 4, 5, 6, 6, 7, 8);

        byte[][] data = new byte[9][];

        for(uint slot = 0; slot < 9; slot++)
        {
            image.ReadFloppySector(0, 0, 0, slot, out data[slot], out _)
                 .Should()
                 .Be(slot == 4 ? ErrorNumber.NoData : ErrorNumber.NoError);
        }

        data[0].Should().Equal(Data(512, 1));
        sectors[1].Flags.Should().HaveFlag(FloppySectorFlags.DeletedMark);
        data[1].Should().Equal(Data(512, 2));
        sectors[2].Flags.Should().HaveFlag(FloppySectorFlags.DataCrcError);
        sectors[2].Status.Should().Be(SectorStatus.Errored);
        data[2].Should().Equal(Data(512, 3));
        sectors[3].IdCylinder.Should().Be(5);
        sectors[3].IdHead.Should().Be(1);
        sectors[3].Flags.Should().HaveFlag(FloppySectorFlags.IdMismatch);
        data[3].Should().AllBeEquivalentTo((byte)0xE5);
        sectors[4].Flags.Should().HaveFlag(FloppySectorFlags.NoDataField);
        data[5].Should().Equal(Data(512, 5));
        sectors[6].TwinIndex.Should().Be(1);
        data[6].Should().Equal(Data(512, 6));
        sectors[7].IdSizeCode.Should().Be(1);
        data[7].Should().Equal(Data(256, 7));
        sectors[8].IdSizeCode.Should().Be(3);
        data[8].Should().Equal(Data(512, 8));

        if(positions)
        {
            sectors[5].BitOffset.Should().Be(2000);
            sectors[6].BitOffset.Should().Be(2000);
        }

        if(weakMasks)
        {
            sectors[5].Flags.Should().HaveFlag(FloppySectorFlags.Weak);
            image.ReadFloppySectorTag(0, 0, 0, 5, SectorTagType.FloppyWeakMask, out byte[] weak)
                 .Should()
                 .Be(ErrorNumber.NoError);

            weak[100].Should().Be(0xF0);
        }

        image.GetFloppyTrackLayout(0, 1, 0, out track, out sectors).Should().Be(ErrorNumber.NoError);
        track.Encoding.Should().Be(FloppyEncoding.Fm);
        track.DataRateKbps.Should().Be(125);
        image.ReadFloppyTrack(0, 1, 0, out byte[] fm, out _).Should().Be(ErrorNumber.NoError);
        fm.Should().Equal(Data(256, 10));

        image.GetFloppyTrackLayout(0, 2, 0, out track, out sectors).Should().Be(ErrorNumber.NoError);
        track.Encoding.Should().Be(FloppyEncoding.SonyGcr);
        sectors.Should().HaveCount(2);
        sectors[1].IdFormat.Should().Be(0x22);
        image.ReadFloppySector(0, 2, 0, 1, out byte[] gcr, out _).Should().Be(ErrorNumber.NoError);
        gcr.Should().Equal(Data(512, 22));
        image.ReadFloppySectorTag(0, 2, 0, 1, SectorTagType.AppleSonyTag, out byte[] tag)
             .Should()
             .Be(ErrorNumber.NoError);

        tag.Should().Equal(Data(12, 23));
    }

    PSI Create(out string path, MediaType mediaType = MediaType.Unknown)
    {
        path = Path.Combine(_directory, "test.psi");
        PSI image = new();

        image.Create(path, mediaType, new Dictionary<string, string>(), 0, 0, 0, 512)
             .Should()
             .BeTrue(image.ErrorMessage);

        return image;
    }

    static PSI Open(string path)
    {
        ZZZNoFilter filter = new();
        filter.Open(path).Should().Be(ErrorNumber.NoError);

        PSI image = new();
        image.Identify(filter).Should().BeTrue();
        image.Open(filter).Should().Be(ErrorNumber.NoError);

        return image;
    }

    [Test]
    public void TracksRoundTrip()
    {
        PSI image = Create(out string path);
        WriteDisk(image, true);

        image.SetImageInfo(new ImageInfo
              {
                  Comments = "Every kind of sector"
              })
             .Should()
             .BeTrue();

        image.Close().Should().BeTrue(image.ErrorMessage);

        image = Open(path);
        image.Info.Comments.Should().Be("Every kind of sector");
        CheckDisk(image, true, true);
    }

    [Test]
    public void SectorsByAddressAreLaidOutByTheGeometry()
    {
        PSI image = Create(out string path, MediaType.DOS_35_DS_DD_9);
        image.SetGeometry(80, 2, 9).Should().BeTrue();

        byte[] disk = Data(1440 * 512, 30);

        image.WriteSectors(disk, 0, false, 1440, Enumerable.Repeat(SectorStatus.Dumped, 1440).ToArray())
             .Should()
             .BeTrue(image.ErrorMessage);

        image.Close().Should().BeTrue(image.ErrorMessage);

        image = Open(path);
        image.Info.Sectors.Should().Be(1440);
        image.Info.SectorSize.Should().Be(512);
        image.Info.MediaType.Should().Be(MediaType.DOS_35_DS_DD_9);
        image.ReadSectors(0, false, 1440, out byte[] read, out _).Should().Be(ErrorNumber.NoError);
        read.Should().Equal(disk);

        image.GetFloppyTrackLayout(1, 79, 0, out FloppyTrackInfo track, out FloppySectorInfo[] sectors)
             .Should()
             .Be(ErrorNumber.NoError);

        track.Encoding.Should().Be(FloppyEncoding.Mfm);
        sectors.Select(static s => s.IdSector).Should().Equal(1, 2, 3, 4, 5, 6, 7, 8, 9);
    }

    [Test]
    public void EncodingsPceDoesNotHaveAreRefused()
    {
        PSI image = Create(out _);

        image.WriteFloppyTrack(new FloppyTrackInfo
              {
                  Track    = 0,
                  Encoding = FloppyEncoding.CommodoreGcr
              }, [Sector(0, 0, 0, 1, 0, 256)], Data(256, 0))
             .Should()
             .BeTrue();

        image.Close().Should().BeFalse();
        image.ErrorMessage.Should().NotBeNullOrEmpty();
    }

    [Test]
    public void ReadsAlternatesAndCompressedSectors()
    {
        string path = Path.Combine(_directory, "handmade.psi");

        File.WriteAllBytes(path,
                           [
                               .. PriTests.Chunk("PSI ", [0, 0, 2, 0]),

                               // Sector 1, 256 bytes of 0xF6
                               .. PriTests.Chunk("SECT", [0, 3, 1, 1, 1, 0, 1, 0xF6]),

                               // Sector 2 and another reading of it with a data CRC error
                               .. PriTests.Chunk("SECT", [0, 3, 1, 2, 0, 4, 0, 0]),
                               .. PriTests.Chunk("DATA", [1, 2, 3, 4]),
                               .. PriTests.Chunk("SECT", [0, 3, 1, 2, 0, 4, 6, 0]),
                               .. PriTests.Chunk("DATA", [1, 2, 3, 5]),

                               // Sector 3, FM at 250 kbit/s, with its ID on another cylinder
                               .. PriTests.Chunk("SECT", [0, 3, 1, 3, 0, 128, 1, 0]),
                               .. PriTests.Chunk("IBMF", [7, 1, 3, 0, 0, 1]), .. PriTests.Chunk("END ", [])
                           ]);

        PSI image = Open(path);

        image.GetFloppyTrackLayout(1, 3, 0, out FloppyTrackInfo track, out FloppySectorInfo[] sectors)
             .Should()
             .Be(ErrorNumber.NoError);

        track.Encoding.Should().Be(FloppyEncoding.Mfm);
        sectors.Should().HaveCount(4);
        sectors.Select(static s => s.IdSector).Should().Equal(1, 2, 2, 3);
        sectors[2].TwinIndex.Should().Be(1);
        sectors[2].Flags.Should().HaveFlag(FloppySectorFlags.DataCrcError);
        sectors[3].IdCylinder.Should().Be(7);
        sectors[3].Encoding.Should().Be(FloppyEncoding.Fm);

        image.ReadFloppySector(1, 3, 0, 0, out byte[] data, out _).Should().Be(ErrorNumber.NoError);
        data.Should().HaveCount(256).And.AllBeEquivalentTo((byte)0xF6);
        image.ReadFloppySector(1, 3, 0, 2, out data, out _).Should().Be(ErrorNumber.NoError);
        data.Should().Equal(1, 2, 3, 5);
    }

    [Test]
    public void BlankDiskRoundTrips()
    {
        PSI image = Create(out string path);
        image.Close().Should().BeTrue(image.ErrorMessage);

        image = Open(path);
        image.Info.Sectors.Should().Be(0);
        image.FloppyTracks.Should().BeEmpty();
    }

    [Test]
    public void IdentifyIsStrict()
    {
        string path = Path.Combine(_directory, "other.psi");

        File.WriteAllBytes(path, [.. PriTests.Chunk("PFDC", [0, 4, 0, 0]), .. PriTests.Chunk("END ", [])]);
        ZZZNoFilter filter = new();
        filter.Open(path);
        new PSI().Identify(filter).Should().BeFalse();

        File.WriteAllBytes(path, [.. PriTests.Chunk("PSI ", [0, 1, 2, 0]), .. PriTests.Chunk("END ", [])]);
        filter = new ZZZNoFilter();
        filter.Open(path);
        new PSI().Identify(filter).Should().BeFalse();
    }
}