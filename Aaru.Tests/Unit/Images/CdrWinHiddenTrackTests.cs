// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : CdrWinHiddenTrackTests.cs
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

/// <summary>Hidden tracks before track 1 (HTOA) stored as the INDEX 00 of track 1 in CDRWin cuesheets</summary>
[TestFixture]
[Category("Unit")]
public class CdrWinHiddenTrackTests
{
    [OneTimeSetUp]
    public void InitTest() => PluginBase.Init();

    [SetUp]
    public void SetUp() => _directory = Directory.CreateTempSubdirectory("aaru-cdrwin-htoa-").FullName;

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, true);

    const ulong HIDDEN_SECTORS = 300;
    const ulong SECTORS        = 1000;
    string      _directory;

    static Track AudioTrack(uint sequence, ulong start, ulong end) => new()
    {
        Sequence          = sequence,
        Session           = 1,
        StartSector       = start,
        EndSector         = end,
        Type              = TrackType.Audio,
        BytesPerSector    = 2352,
        RawBytesPerSector = 2352,
        SubchannelType    = TrackSubchannelType.None,
        Pregap            = sequence == 0 ? 150UL : 0,
        Indexes = sequence == 0
                      ? new Dictionary<ushort, int>
                      {
                          [0] = -150,
                          [1] = (int)start
                      }
                      : new Dictionary<ushort, int>
                      {
                          [1] = (int)start
                      }
    };

    /// <summary>Sector contents unique to each LBA</summary>
    static byte[] Pattern(ulong lba)
    {
        var sector = new byte[2352];
        Array.Fill(sector, (byte)(lba % 251));
        BitConverter.GetBytes((uint)lba).CopyTo(sector, 0);

        return sector;
    }

    static byte[] Patterns(ulong start, ulong end)
    {
        var data = new byte[(end - start + 1) * 2352];

        for(ulong lba = start; lba <= end; lba++) Pattern(lba).CopyTo(data, (long)((lba - start) * 2352));

        return data;
    }

    static void WriteTrack(CdrWin image, Track track)
    {
        var count  = (uint)(track.EndSector - track.StartSector + 1);
        var status = new SectorStatus[count];
        Array.Fill(status, SectorStatus.Dumped);

        image.WriteSectorsLong(Patterns(track.StartSector, track.EndSector), track.StartSector, false, count, status)
             .Should()
             .BeTrue(image.ErrorMessage);
    }

    static CdrWin OpenImage(string path)
    {
        var filter = new ZZZNoFilter();
        filter.Open(path).Should().Be(ErrorNumber.NoError);

        var image = new CdrWin();
        image.Open(filter).Should().Be(ErrorNumber.NoError);

        return image;
    }

    /// <summary>Writes an audio CD whose first track has a hidden track before it</summary>
    string WriteHiddenAudio(out List<Track> tracks)
    {
        string path = Path.Combine(_directory, "htoa.cue");
        var    image = new CdrWin();

        image.Create(path, MediaType.CDDA, new Dictionary<string, string>(), SECTORS, 0, 0, 2352)
             .Should()
             .BeTrue(image.ErrorMessage);

        tracks = [AudioTrack(0, 0, HIDDEN_SECTORS - 1), AudioTrack(1, HIDDEN_SECTORS, SECTORS - 1)];

        image.SetTracks(tracks).Should().BeTrue(image.ErrorMessage);

        foreach(Track track in tracks) WriteTrack(image, track);

        image.Close().Should().BeTrue(image.ErrorMessage);

        return path;
    }

    static void ShouldHaveHiddenAudioLayout(CdrWin image)
    {
        List<Track> tracks = image.Tracks;

        tracks.Select(static t => t.Sequence).Should().Equal(0u, 1u);

        tracks[0].StartSector.Should().Be(0);
        tracks[0].EndSector.Should().Be(HIDDEN_SECTORS - 1);
        tracks[0].Type.Should().Be(TrackType.Audio);
        tracks[0].Pregap.Should().Be(150);
        tracks[0].Indexes[0].Should().Be(-150);
        tracks[0].Indexes[1].Should().Be(0);

        tracks[1].StartSector.Should().Be(HIDDEN_SECTORS);
        tracks[1].EndSector.Should().Be(SECTORS - 1);
        tracks[1].Pregap.Should().Be(0);
        tracks[1].Indexes.Should().NotContainKey(0);
        tracks[1].Indexes[1].Should().Be((int)HIDDEN_SECTORS);

        image.Sessions[0].StartTrack.Should().Be(0);
        image.Info.Sectors.Should().Be(SECTORS);
    }

    [Test]
    public void HiddenTrackIsWrittenAsFirstTrackIndex0()
    {
        string path = WriteHiddenAudio(out List<Track> tracks);

        string[] cue = File.ReadAllLines(path).Select(static l => l.Trim()).ToArray();

        cue.Should().NotContain(static l => l.StartsWith("TRACK 00", StringComparison.Ordinal));

        int track1 = Array.IndexOf(cue, "TRACK 01 AUDIO");
        track1.Should().BeGreaterThan(-1);
        cue[track1 + 1].Should().Be("INDEX 00 00:00:00");
        cue[track1 + 2].Should().Be("INDEX 01 00:04:00");

        new FileInfo(Path.Combine(_directory, "htoa.bin")).Length.Should().Be((long)(SECTORS * 2352));

        // The caller's tracks must not be modified
        tracks[1].StartSector.Should().Be(HIDDEN_SECTORS);
        tracks[1].Pregap.Should().Be(0);
        tracks[1].Indexes.Should().NotContainKey(0);
    }

    [Test]
    public void HiddenTrackRoundTrips()
    {
        CdrWin image = OpenImage(WriteHiddenAudio(out _));

        ShouldHaveHiddenAudioLayout(image);

        ulong[] lbas = [0, 5, HIDDEN_SECTORS - 1, HIDDEN_SECTORS, SECTORS - 1];

        foreach(ulong lba in lbas)
        {
            image.ReadSectorLong(lba, false, out byte[] sector, out _).Should().Be(ErrorNumber.NoError);
            sector.Should().Equal(Pattern(lba));
        }

        image.ReadSectorLong(5, 0, out byte[] hidden, out _).Should().Be(ErrorNumber.NoError);
        hidden.Should().Equal(Pattern(5));

        image.ReadSectorLong(0, 1, out byte[] first, out _).Should().Be(ErrorNumber.NoError);
        first.Should().Equal(Pattern(HIDDEN_SECTORS));

        image.ReadSector(10, 1, out byte[] cooked, out _).Should().Be(ErrorNumber.NoError);
        cooked.Should().Equal(Pattern(HIDDEN_SECTORS + 10));

        image.ReadSectorsLong(HIDDEN_SECTORS - 2, 4, 0, out _, out _).Should().NotBe(ErrorNumber.NoError);

        image.ReadSectorTag(0, 0, SectorTagType.CdTrackFlags, out byte[] flags).Should().Be(ErrorNumber.NoError);
        flags.Should().NotBeNull();
    }

    [Test]
    public void ForeignHiddenTrackCuesheetIsRead()
    {
        // Layout written by EAC, redumper, DiscImageCreator or CUETools: file starts at LBA 0
        File.WriteAllBytes(Path.Combine(_directory, "foreign.bin"), Patterns(0, SECTORS - 1));

        File.WriteAllText(Path.Combine(_directory, "foreign.cue"),
                          "FILE \"foreign.bin\" BINARY\n"  +
                          "  TRACK 01 AUDIO\n"             +
                          "    INDEX 00 00:00:00\n"        +
                          "    INDEX 01 00:04:00\n"        +
                          "  TRACK 02 AUDIO\n"             +
                          "    INDEX 00 00:08:00\n"        +
                          "    INDEX 01 00:10:00\n");

        CdrWin      image  = OpenImage(Path.Combine(_directory, "foreign.cue"));
        List<Track> tracks = image.Tracks;

        tracks.Select(static t => t.Sequence).Should().Equal(0u, 1u, 2u);
        tracks[0].StartSector.Should().Be(0);
        tracks[0].EndSector.Should().Be(HIDDEN_SECTORS - 1);
        tracks[1].StartSector.Should().Be(HIDDEN_SECTORS);
        tracks[1].EndSector.Should().Be(599);
        tracks[2].StartSector.Should().Be(600);
        tracks[2].Indexes[1].Should().Be(750);
        tracks[2].EndSector.Should().Be(SECTORS - 1);

        image.ReadSectorLong(0, 1, out byte[] first, out _).Should().Be(ErrorNumber.NoError);
        first.Should().Equal(Pattern(HIDDEN_SECTORS));

        image.ReadSectorLong(700, false, out byte[] sector, out _).Should().Be(ErrorNumber.NoError);
        sector.Should().Equal(Pattern(700));
    }

    [Test]
    public void HiddenDataTrackBeforeDataTrackIsWritten()
    {
        string path  = Path.Combine(_directory, "data.cue");
        var    image = new CdrWin();

        image.Create(path, MediaType.CDROM, new Dictionary<string, string>(), SECTORS, 0, 0, 2352)
             .Should()
             .BeTrue(image.ErrorMessage);

        // As the dumper creates it
        var hidden = new Track
        {
            Sequence          = 0,
            Session           = 1,
            StartSector       = 0,
            EndSector         = HIDDEN_SECTORS - 1,
            Type              = TrackType.Data,
            BytesPerSector    = 2352,
            RawBytesPerSector = 2352
        };

        var first = new Track
        {
            Sequence          = 1,
            Session           = 1,
            StartSector       = HIDDEN_SECTORS,
            EndSector         = SECTORS - 1,
            Type              = TrackType.CdMode1,
            BytesPerSector    = 2048,
            RawBytesPerSector = 2352,
            Indexes = new Dictionary<ushort, int>
            {
                [1] = (int)HIDDEN_SECTORS
            }
        };

        image.SetTracks([hidden, first]).Should().BeTrue(image.ErrorMessage);
        image.Close().Should().BeTrue(image.ErrorMessage);

        string[] cue    = File.ReadAllLines(path).Select(static l => l.Trim()).ToArray();
        int      track1 = Array.IndexOf(cue, "TRACK 01 MODE1/2352");
        track1.Should().BeGreaterThan(-1);
        cue[track1 + 1].Should().Be("INDEX 00 00:00:00");
        cue[track1 + 2].Should().Be("INDEX 01 00:04:00");
    }

    [Test]
    public void HiddenTrackOfDifferentTypeIsRefused()
    {
        var image = new CdrWin();

        image.Create(Path.Combine(_directory, "mixed.cue"),
                     MediaType.CDROM,
                     new Dictionary<string, string>(),
                     SECTORS,
                     0,
                     0,
                     2352)
             .Should()
             .BeTrue(image.ErrorMessage);

        Track hidden = AudioTrack(0, 0, HIDDEN_SECTORS - 1);
        hidden.Type = TrackType.Data;

        image.SetTracks([hidden, AudioTrack(1, HIDDEN_SECTORS, SECTORS - 1)]).Should().BeFalse();
        image.ErrorMessage.Should().NotBeNullOrEmpty();
    }

    [Test]
    public void CuesheetWithoutHiddenTrackIsUnchanged()
    {
        File.WriteAllBytes(Path.Combine(_directory, "plain.bin"), Patterns(0, SECTORS - 1));

        File.WriteAllText(Path.Combine(_directory, "plain.cue"),
                          "FILE \"plain.bin\" BINARY\n  TRACK 01 AUDIO\n    INDEX 01 00:00:00\n");

        CdrWin      image  = OpenImage(Path.Combine(_directory, "plain.cue"));
        List<Track> tracks = image.Tracks;

        tracks.Should().ContainSingle();
        tracks[0].Sequence.Should().Be(1);
        tracks[0].StartSector.Should().Be(0);
        tracks[0].Pregap.Should().Be(150);
        tracks[0].Indexes[0].Should().Be(-150);
        tracks[0].Indexes[1].Should().Be(0);
        image.Sessions[0].StartTrack.Should().Be(1);

        image.ReadSectorLong(10, 1, out byte[] sector, out _).Should().Be(ErrorNumber.NoError);
        sector.Should().Equal(Pattern(10));
    }
}