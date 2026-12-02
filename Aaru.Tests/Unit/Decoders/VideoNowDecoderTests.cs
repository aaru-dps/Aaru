// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : VideoNowDecoderTests.cs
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
using Aaru.Decoders.CD;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Decoders;

/// <summary>Black and white VideoNow streams, from synthetic groups</summary>
[TestFixture]
[Category("Unit")]
public class VideoNowDecoderTests
{
    /// <summary>Adds groups with a marker, video bytes and audio</summary>
    static void Groups(List<byte> stream, byte marker, int count, byte audio = 0x90, byte video = 0)
    {
        for(var i = 0; i < count; i++) stream.AddRange([video, video, marker, audio]);
    }

    /// <summary>Adds a picture whose bytes are given by a function of their position</summary>
    static void Picture(List<byte> stream, Func<int, byte> value, int groups = 1600)
    {
        for(var i = 0; i < groups; i++) stream.AddRange([value(i * 2), value(i * 2 + 1), 0x5A, 0x81]);
    }

    static void Frame(List<byte> stream, Func<int, byte> value, int headerGroups = 670, byte header = 0xC3,
                      byte footer = 0xB4)
    {
        Groups(stream, header, headerGroups);
        Picture(stream, value);
        Groups(stream, footer, 670);
    }

    [Test]
    public void DecodesPictureWithLeftPixelInHighNibble()
    {
        List<byte> stream = [];
        Frame(stream, static i => (byte)(i % 40 == 0 ? 0xF1 : 0x23));

        var decoder = new VideoNowDecoder();
        decoder.Process(stream.ToArray());

        List<(long sample, byte[] pixels)> pictures = decoder.TakePictures();

        pictures.Should().HaveCount(1);
        byte[] pixels = pictures[0].pixels;
        pixels.Should().HaveCount(80 * 80);
        pixels[0].Should().Be(0xF);
        pixels[1].Should().Be(0x1);
        pixels[2].Should().Be(0x2);
        pixels[3].Should().Be(0x3);
        pixels[80].Should().Be(0xF, "each line takes 40 bytes");

        // Completed when the footer starts, after header and picture
        pictures[0].sample.Should().Be(670 + 1600 + 1);
        decoder.Pictures.Should().Be(1);
    }

    [Test]
    public void TakesAudioFromEveryGroupAndSilencesPadding()
    {
        List<byte> stream = [];
        Groups(stream, 0x00, 3, 0x12);
        Groups(stream, 0xE1, 2, 0x34);
        Picture(stream, static _ => 0, 2);

        var decoder = new VideoNowDecoder();
        decoder.Process(stream.ToArray());

        decoder.TakeAudio().Should().Equal(0x80, 0x80, 0x80, 0x34, 0x34, 0x81, 0x81);
        decoder.TakeAudio().Should().BeEmpty();
    }

    [Test]
    public void AcceptsShortHeadersAndFramesSplitAcrossCalls()
    {
        List<byte> stream = [];
        Frame(stream, static _ => 0x11, 125, 0xE1, 0xD2);
        Frame(stream, static _ => 0x22);
        Frame(stream, static _ => 0x33, 670, 0xA5, 0x96);

        byte[] data    = stream.ToArray();
        var    decoder = new VideoNowDecoder();

        // Odd sized pieces split groups and frames
        for(var offset = 0; offset < data.Length; offset += 1001)
            decoder.Process(data.AsSpan(offset, Math.Min(1001, data.Length - offset)));

        List<(long sample, byte[] pixels)> pictures = decoder.TakePictures();

        pictures.Should().HaveCount(3);
        pictures[0].pixels[0].Should().Be(1);
        pictures[1].pixels[0].Should().Be(2);
        pictures[2].pixels[0].Should().Be(3);
        decoder.TakeAudio().Should().HaveCount(data.Length / 4);
    }

    [Test]
    public void IgnoresIncompletePictures()
    {
        List<byte> stream = [];

        // Picture without a header, as at the start of a track
        Picture(stream, static _ => 0x44, 900);
        Groups(stream, 0xB4, 670);

        // Picture with a group missing, and one with a group too many
        Groups(stream, 0xC3, 670);
        Picture(stream, static _ => 0x55, 1599);
        Groups(stream, 0xB4, 670);
        Groups(stream, 0xC3, 670);
        Picture(stream, static _ => 0x66, 1601);
        Groups(stream, 0xB4, 670);

        var decoder = new VideoNowDecoder();
        decoder.Process(stream.ToArray());

        decoder.TakePictures().Should().BeEmpty();
    }

    [Test]
    public void IdentifiesStreams()
    {
        List<byte> stream = [];
        Groups(stream, 0x5A, 500);
        Frame(stream, static _ => 0x77);

        VideoNowDecoder.Identify(stream.ToArray()).Should().BeTrue();

        // Ordinary audio, even with 0x5A bytes in it
        var audio = new byte[11760 * 2];
        new Random(5).NextBytes(audio);
        for(var i = 2; i < 4000; i += 4) audio[i] = 0x5A;

        VideoNowDecoder.Identify(audio).Should().BeFalse();
    }

    [Test]
    public void BuildsGreyPalette()
    {
        var palette = new byte[256 * 3];
        VideoNowDecoder.GetPalette(palette);

        palette[0].Should().Be(0);
        palette[15 * 3].Should().Be(255);
        palette[8 * 3 + 1].Should().Be(136);
        VideoNowDecoder.FRAMES_PER_SECOND.Should().Be(15);
    }
}