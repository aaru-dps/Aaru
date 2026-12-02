// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : CdrWinCdTextTests.cs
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
using System.Text;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;
using Aaru.Core;
using Aaru.Filters;
using Aaru.Images;
using Aaru.Tests.Unit.Decoders;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Images;

/// <summary>CD-Text in CDRWin cuesheets</summary>
[TestFixture]
[Category("Unit")]
public class CdrWinCdTextTests
{
    [OneTimeSetUp]
    public void InitTest() => PluginBase.Init();

    [SetUp]
    public void SetUp() => _directory = Directory.CreateTempSubdirectory("aaru-cdrwin-cdtext-").FullName;

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, true);

    string _directory;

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
        Pregap            = 0,
        Indexes = new Dictionary<ushort, int>
        {
            [1] = (int)start
        }
    };

    static byte[] CdText()
    {
        byte         sequence = 0;
        List<byte[]> packs    = [];

        packs.AddRange(CdTextTests.TextPacks(0x80,
                                             0,
                                             ref sequence,
                                             Encoding.Latin1,
                                             false,
                                             "The \"album\"",
                                             "First",
                                             "Second"));

        packs.AddRange(CdTextTests.TextPacks(0x81, 0, ref sequence, Encoding.Latin1, false, "Band", "Singer", "\t"));
        packs.AddRange(CdTextTests.SizeInfoPacks(0, ref sequence, 0x00, 1, 2, 0x09));

        return packs.SelectMany(static p => p).ToArray();
    }

    [Test]
    public void CdTextIsWrittenToCueSheetAndReadBack()
    {
        string path  = Path.Combine(_directory, "cdtext.cue");
        var    image = new CdrWin();

        image.Create(path, MediaType.CDDA, new Dictionary<string, string>(), 200, 0, 0, 2352)
             .Should()
             .BeTrue(image.ErrorMessage);

        List<Track> tracks = [AudioTrack(1, 0, 99), AudioTrack(2, 100, 199)];
        image.SetTracks(tracks).Should().BeTrue(image.ErrorMessage);

        foreach(Track track in tracks)
        {
            var status = new SectorStatus[100];
            Array.Fill(status, SectorStatus.Dumped);

            image.WriteSectorsLong(new byte[100 * 2352], track.StartSector, false, 100, status)
                 .Should()
                 .BeTrue(image.ErrorMessage);
        }

        byte[] cdText = CdText();
        image.WriteMediaTag(cdText, MediaTagType.CD_TEXT).Should().BeTrue(image.ErrorMessage);
        image.Close().Should().BeTrue(image.ErrorMessage);

        string[] cue = File.ReadAllLines(path).Select(static l => l.Trim()).ToArray();

        cue.Should().Contain("CDTEXTFILE \"cdtext_cdtext.bin\"");
        cue.Should().Contain("TITLE \"The 'album'\"");
        cue.Should().Contain("PERFORMER \"Band\"");

        int track1 = Array.IndexOf(cue, "TRACK 01 AUDIO");
        int track2 = Array.IndexOf(cue, "TRACK 02 AUDIO");
        track1.Should().BeGreaterThan(-1);
        track2.Should().BeGreaterThan(track1);

        cue[track1..track2].Should().Contain("TITLE \"First\"").And.Contain("PERFORMER \"Singer\"");
        cue[track2..].Should().Contain("TITLE \"Second\"").And.Contain("PERFORMER \"Singer\"");

        var filter = new ZZZNoFilter();
        filter.Open(path).Should().Be(ErrorNumber.NoError);

        var read = new CdrWin();
        read.Open(filter).Should().Be(ErrorNumber.NoError);

        read.Info.ReadableMediaTags.Should().Contain(MediaTagType.CD_TEXT);
        read.ReadMediaTag(MediaTagType.CD_TEXT, out byte[] readCdText).Should().Be(ErrorNumber.NoError);
        readCdText.Should().Equal(cdText);
    }
}