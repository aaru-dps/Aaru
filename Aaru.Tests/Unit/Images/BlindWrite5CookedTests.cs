// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : BlindWrite5CookedTests.cs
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
using System.Buffers.Binary;
using System.IO;
using System.Text;
using Aaru.Checksums;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;
using Aaru.Core;
using Aaru.Filters;
using Aaru.Images;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Images;

/// <summary>
///     BlindWrite 7 can store a CD data track as an ISO with only user data, starting at LBA 0 while the track starts at
///     LBA -150 (issue #448). The descriptor is built here following the layout the plugin reads.
/// </summary>
[TestFixture]
[Category("Unit")]
public class BlindWrite5CookedTests
{
    [OneTimeSetUp]
    public void InitTest() => PluginBase.Init();

    [SetUp]
    public void SetUp() => _directory = Directory.CreateTempSubdirectory("aaru-bw-cooked-").FullName;

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, true);

    const int    SECTORS   = 20;
    const string DATA_FILE = "disc.iso";

    string _directory;
    byte[] _userData;

    static byte[] Descriptor()
    {
        var ms = new MemoryStream();
        var bw = new BinaryWriter(ms);

        // Header, all optional blocks are empty
        var header = new byte[260];
        "BWT5 STREAM SIGN"u8.CopyTo(header);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(48), 0x0008); // CD-ROM profile
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(50), 1);      // Sessions
        bw.Write(header);

        // Data files
        byte[] filename = Encoding.Unicode.GetBytes(DATA_FILE);
        bw.Write(1u); // Data file count
        bw.Write(0u); // Data path length

        var dataFile = new byte[52];
        BinaryPrimitives.WriteUInt32LittleEndian(dataFile.AsSpan(4), SECTORS * 2048); // Length
        BinaryPrimitives.WriteInt32LittleEndian(dataFile.AsSpan(40), 0);              // Start LBA
        BinaryPrimitives.WriteInt32LittleEndian(dataFile.AsSpan(44), SECTORS);        // Sectors
        BinaryPrimitives.WriteUInt32LittleEndian(dataFile.AsSpan(48), (uint)filename.Length);
        bw.Write(dataFile);
        bw.Write(filename);
        bw.Write(0u);

        // Session
        bw.Write((ushort)1);   // Sequence
        bw.Write((byte)1);     // Entries
        bw.Write((byte)0);     // Unknown
        bw.Write(-150);        // Start
        bw.Write(SECTORS);     // End
        bw.Write((ushort)1);   // First track
        bw.Write((ushort)1);   // Last track

        // Track, includes the pregap
        var track = new byte[72];
        track[0]  = 2; // Mode 1
        track[10] = 4; // Control
        track[11] = 1; // ADR
        track[12] = 1; // Point
        track[15] = 2; // P-MSF 00:02:00
        BinaryPrimitives.WriteUInt32LittleEndian(track.AsSpan(22), 150);
        BinaryPrimitives.WriteInt32LittleEndian(track.AsSpan(42), -150);
        BinaryPrimitives.WriteInt32LittleEndian(track.AsSpan(46), SECTORS + 150);
        BinaryPrimitives.WriteUInt32LittleEndian(track.AsSpan(58), 1);
        bw.Write(track);

        bw.Write(0u); // Unused
        bw.Write("BWT5 STREAM FOOT"u8);

        return ms.ToArray();
    }

    BlindWrite5 Open()
    {
        string descriptor = Path.Combine(_directory, "disc.b6t");
        File.WriteAllBytes(descriptor, Descriptor());

        _userData = new byte[SECTORS * 2048];

        for(var i = 0; i < _userData.Length; i++) _userData[i] = (byte)((i / 2048 * 7) + (i % 251));

        File.WriteAllBytes(Path.Combine(_directory, DATA_FILE), _userData);

        var filter = new ZZZNoFilter();
        filter.Open(descriptor).Should().Be(ErrorNumber.NoError);

        var image = new BlindWrite5();
        image.Identify(filter).Should().BeTrue();
        image.Open(filter).Should().Be(ErrorNumber.NoError);

        return image;
    }

    [Test]
    public void OpensWithCookedDataFile()
    {
        BlindWrite5 image = Open();

        image.Info.Sectors.Should().Be(SECTORS);
        image.Info.SectorSize.Should().Be(2048);
        image.Tracks.Should().HaveCount(1);

        Track track = image.Tracks[0];
        track.Type.Should().Be(TrackType.CdMode1);
        track.StartSector.Should().Be(0);
        track.EndSector.Should().Be(SECTORS - 1);
        track.Pregap.Should().Be(150);
        track.FileOffset.Should().Be(0);
    }

    [Test]
    public void ReadsUserData()
    {
        BlindWrite5 image = Open();

        image.ReadSectors(0, false, SECTORS, out byte[] buffer, out _).Should().Be(ErrorNumber.NoError);
        buffer.Should().Equal(_userData);

        image.ReadSector(5, false, out buffer, out _).Should().Be(ErrorNumber.NoError);
        buffer.Should().Equal(_userData[(5 * 2048)..(6 * 2048)]);
    }

    [Test]
    public void RebuildsLongSectors()
    {
        BlindWrite5 image = Open();

        for(uint i = 0; i < SECTORS; i++)
        {
            image.ReadSectorLong(i, false, out byte[] sector, out _).Should().Be(ErrorNumber.NoError);

            sector.Should().HaveCount(2352);
            sector[16..2064].Should().Equal(_userData[(int)(i * 2048)..(int)((i + 1) * 2048)]);

            // MSF of LBA i, with the 150 sectors of the pregap, in BCD, then mode 1
            uint msf = i + 150;
            sector[12].Should().Be((byte)(msf / 75 / 60 / 10 << 4 | msf / 75 / 60 % 10));
            sector[13].Should().Be((byte)(msf / 75 % 60 / 10 << 4 | msf / 75 % 60 % 10));
            sector[14].Should().Be((byte)(msf % 75 / 10 << 4 | msf % 75 % 10));
            sector[15].Should().Be(1);

            CdChecksums.CheckCdSector(sector).Should().BeTrue();
        }

        image.ReadSectorsLong(0, false, SECTORS, out byte[] all, out _).Should().Be(ErrorNumber.NoError);
        image.ReadSectorLong(SECTORS - 1, false, out byte[] last, out _).Should().Be(ErrorNumber.NoError);
        all[^2352..].Should().Equal(last);
    }

    [Test]
    public void ReadsGeneratedTags()
    {
        BlindWrite5 image = Open();

        image.ReadSectorsLong(3, false, 2, out byte[] sectors, out _).Should().Be(ErrorNumber.NoError);

        image.ReadSectorsTag(3, false, 2, SectorTagType.CdSectorSync, out byte[] sync)
             .Should()
             .Be(ErrorNumber.NoError);

        sync.Should().Equal([.. sectors[..12], .. sectors[2352..2364]]);

        image.ReadSectorsTag(3, false, 2, SectorTagType.CdSectorHeader, out byte[] header)
             .Should()
             .Be(ErrorNumber.NoError);

        header.Should().Equal([.. sectors[12..16], .. sectors[2364..2368]]);

        image.ReadSectorsTag(3, false, 2, SectorTagType.CdSectorEdc, out byte[] edc).Should().Be(ErrorNumber.NoError);

        edc.Should().Equal([.. sectors[2064..2068], .. sectors[(2352 + 2064)..(2352 + 2068)]]);

        image.ReadSectorTag(3, false, SectorTagType.CdSectorSubchannel, out _).Should().Be(ErrorNumber.NotSupported);
    }
}