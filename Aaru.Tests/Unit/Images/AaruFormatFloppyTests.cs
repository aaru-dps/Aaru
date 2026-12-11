// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : AaruFormatFloppyTests.cs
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
using Aaru.Core;
using Aaru.Filters;
using Aaru.Images;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Images;

/// <summary>The floppy track layout through the AaruFormat plugin: the protected track of the design (§9.3)</summary>
[TestFixture]
[Category("Unit")]
public class AaruFormatFloppyTests
{
    [OneTimeSetUp]
    public void InitTest() => PluginBase.Init();

    [SetUp]
    public void SetUp() => _directory = Directory.CreateTempSubdirectory("aaru-floppy-").FullName;

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, true);

    string _directory;

    /// <summary>DOS 360K, with a formatted cylinder 40 in the overflow area</summary>
    static readonly FloppyMapping[] Dos360 =
    [
        new()
        {
            FirstLba        = 0,
            Region          = FloppyMappingRegion.User,
            FirstCylinder   = 0,
            LastCylinder    = 39,
            FirstHead       = 0,
            LastHead        = 1,
            SectorsPerTrack = 9,
            FirstSectorId   = 1,
            SectorSize      = 512,
            SizeCode        = 2
        },
        new()
        {
            FirstLba        = 0,
            Region          = FloppyMappingRegion.Overflow,
            FirstCylinder   = 40,
            LastCylinder    = 40,
            FirstHead       = 0,
            LastHead        = 1,
            SectorsPerTrack = 9,
            FirstSectorId   = 1,
            SectorSize      = 512,
            SizeCode        = 2
        }
    ];

    static byte[] Pattern(int length, byte seed) =>
        Enumerable.Range(0, length).Select(i => (byte)(seed + i * 7)).ToArray();

    static FloppySectorInfo Sector(ushort cylinder, byte head, ushort id, byte sizeCode, FloppySectorFlags flags,
                                   SectorStatus status) => new()
    {
        IdCylinder = cylinder,
        IdHead     = head,
        IdSector   = id,
        IdSizeCode = sizeCode,
        Flags      = flags,
        Status     = status
    };

    /// <summary>Track 5 of head 0, in the order the controller found its sectors, and their data</summary>
    static (FloppySectorInfo[] sectors, byte[] data, byte[][] contents) ProtectedTrack()
    {
        List<(FloppySectorInfo info, byte seed)> slots = [];

        for(ushort id = 1; id <= 5; id++) slots.Add((Sector(5, 0, id, 2, 0, SectorStatus.Dumped), (byte)id));

        slots.Add((Sector(5, 0, 5, 2, FloppySectorFlags.DataCrcError, SectorStatus.Errored), 0x55));
        slots.Add((Sector(5, 0, 6, 2, 0, SectorStatus.Dumped), 6));
        slots.Add((Sector(5, 0, 7, 2, 0, SectorStatus.Dumped), 7));
        slots.Add((Sector(5, 0, 0xF7, 6, FloppySectorFlags.DataCrcError, SectorStatus.Errored), 0xF7));
        slots.Add((Sector(5, 0, 8, 2, FloppySectorFlags.DeletedMark, SectorStatus.Dumped), 8));
        slots.Add((Sector(5, 0, 9, 2, FloppySectorFlags.NoDataField, SectorStatus.NotDumped), 9));

        slots.Add((Sector(0, 0, 0, 2, FloppySectorFlags.NoIdField | FloppySectorFlags.IdMismatch, SectorStatus.Dumped),
                   0x99));

        var sectors  = new FloppySectorInfo[slots.Count];
        var contents = new byte[slots.Count][];
        var data     = new List<byte>();

        for(int i = 0; i < slots.Count; i++)
        {
            sectors[i] = slots[i].info;

            if((slots[i].info.Flags & FloppySectorFlags.NoDataField) != 0) continue;

            contents[i]        = Pattern(512, slots[i].seed);
            sectors[i].Offset = (uint)data.Count;
            sectors[i].Length = 512;
            data.AddRange(contents[i]);
        }

        return (sectors, data.ToArray(), contents);
    }

    string WriteImage()
    {
        string path  = Path.Combine(_directory, "floppy.aif");
        var    image = new AaruFormat();

        image.Create(path, MediaType.DOS_525_DS_DD_9, new Dictionary<string, string>(), 720, 0, 0, 512)
             .Should()
             .BeTrue(image.ErrorMessage);

        FloppyMapping[] overlapping = [Dos360[0], Dos360[0]];
        image.SetFloppyMappings(overlapping).Should().BeFalse("two mappings cover the same sectors");
        image.SetFloppyMappings(Dos360).Should().BeTrue(image.ErrorMessage);

        (FloppySectorInfo[] sectors, byte[] data, _) = ProtectedTrack();

        var track = new FloppyTrackInfo
        {
            Head         = 0,
            Track        = 5,
            Encoding     = FloppyEncoding.Mfm,
            Flags        = FloppyTrackFlags.Complete,
            DataRateKbps = 250,
            Rpm          = 300
        };

        image.WriteFloppyTrack(track, sectors, data).Should().BeTrue(image.ErrorMessage);

        image.WriteFloppySectorTag(0, 5, 0, 0, SectorTagType.FloppyAddressMark, [0xA1, 0xA1, 0xA1, 0xFE, 5, 0, 1, 2])
             .Should()
             .BeTrue(image.ErrorMessage);

        image.Close().Should().BeTrue(image.ErrorMessage);

        return path;
    }

    static AaruFormat OpenImage(string path)
    {
        var filter = new ZZZNoFilter();
        filter.Open(path).Should().Be(ErrorNumber.NoError);

        var image = new AaruFormat();
        image.Open(filter).Should().Be(ErrorNumber.NoError);

        return image;
    }

    [Test]
    public void ProtectedTrackRoundTrips()
    {
        AaruFormat image = OpenImage(WriteImage());

        (_, byte[] data, byte[][] contents) = ProtectedTrack();

        image.Info.Sectors.Should().Be(720);
        image.FloppyMappings.Should().Equal(Dos360);
        image.FloppyTracks.Should().ContainSingle(t => t.Head == 0 && t.Track == 5);

        image.GetFloppyTrackLayout(0, 5, 0, out FloppyTrackInfo info, out FloppySectorInfo[] slots)
             .Should()
             .Be(ErrorNumber.NoError);

        info.Encoding.Should().Be(FloppyEncoding.Mfm);
        info.DataRateKbps.Should().Be(250);
        slots.Should().HaveCount(12);

        // Addresses of §9.3: sectors 1 to 8 from LBA 90, the second sector 5 its twin, the sector 0xF7 and the one
        // with no ID after the 18 sectors of the overflow mapping, and the ID with no data field none
        ulong[] addresses = [90, 91, 92, 93, 94, 94, 95, 96, 720 + 18, 97, 0, 720 + 19];
        uint[]  twins     = [0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0];

        for(int i = 0; i < slots.Length; i++)
        {
            if(i == 10)
            {
                slots[i].AddressKind.Should().Be(FloppyAddressKind.None);

                continue;
            }

            slots[i].SectorAddress.Should().Be(addresses[i], "slot {0}", i);
            slots[i].TwinIndex.Should().Be(twins[i], "slot {0}", i);
        }

        image.ReadSector(94, false, out byte[] first, out _).Should().Be(ErrorNumber.NoError);
        first.Should().Equal(contents[4]);

        image.ReadSectorTwin(94, false, 1, out byte[] errored, out SectorStatus status).Should().Be(ErrorNumber.NoError);
        errored.Should().Equal(contents[5]);
        status.Should().Be(SectorStatus.Errored);

        image.FindFloppySector(0, 5, 0, 9, 0, out uint slot).Should().Be(ErrorNumber.NoError);
        slot.Should().Be(10);
        image.ReadFloppySector(0, 5, 0, slot, out _, out FloppySectorInfo idOnly).Should().Be(ErrorNumber.NoData);
        idOnly.IdSector.Should().Be(9);

        image.ReadFloppyTrack(0, 5, 0, out byte[] trackData, out FloppySectorInfo[] trackSectors)
             .Should()
             .Be(ErrorNumber.NoError);

        trackSectors.Should().HaveCount(12);
        trackData.Should().Equal(data);

        image.ReadFloppySectorTag(0, 5, 0, 0, SectorTagType.FloppyAddressMark, out byte[] mark)
             .Should()
             .Be(ErrorNumber.NoError);

        mark.Should().Equal(0xA1, 0xA1, 0xA1, 0xFE, 5, 0, 1, 2);

        image.FloppyAddressToSlot(720 + 18, false, 0, out uint head, out ushort cylinder, out _, out uint protection)
             .Should()
             .Be(ErrorNumber.NoError);

        (head, cylinder, protection).Should().Be((0u, (ushort)5, 8u));

        image.Close();
    }
}
