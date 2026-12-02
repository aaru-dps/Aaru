// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : VideoNowColorDecoderTests.cs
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
using System.Collections.Generic;
using Aaru.Decoders.CD;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Decoders;

/// <summary>VideoNow Color and XP streams, from synthetic frames</summary>
[TestFixture]
[Category("Unit")]
public class VideoNowColorDecoderTests
{
    static readonly byte[] _sync = [0x81, 0xE3, 0xE3, 0xC7, 0xC7, 0x81, 0x81, 0xE3, 0xC7];

    /// <summary>Builds a frame: header with its sync runs, pixel data, and an audio byte every 9 video bytes</summary>
    static byte[] Frame(bool xp, byte[] pixels, byte audio)
    {
        List<byte> video = [];

        // Color: 24 syncs and 16 groups of header, XP: twice 12 syncs and 16 groups of header
        for(var block = 0; block < (xp ? 2 : 1); block++)
        {
            for(var i = 0; i < (xp ? 12 : 24); i++) video.AddRange(_sync);
            for(var i = 0; i < 16 * 9; i++) video.Add(0xFF);
        }

        video.AddRange(pixels);

        List<byte> stream = [];

        for(var group = 0; group < video.Count / 9; group++)
        {
            stream.AddRange(video.GetRange(group * 9, 9));
            stream.Add(audio);
        }

        return stream.ToArray();
    }

    static byte[] Pixels()
    {
        var pixels = new byte[17280];

        // First row: upper half row at 0, lower half row at 108
        pixels[0]   = 0x21;
        pixels[1]   = 0x65;
        pixels[2]   = 0xA9;
        pixels[108] = 0x43;
        pixels[109] = 0x87;
        pixels[110] = 0xCB;

        return pixels;
    }

    static (int r, int g, int b) Rgb(byte[] frame, int pixel)
    {
        ushort value = BinaryPrimitives.ReadUInt16LittleEndian(frame.AsSpan(pixel * 2));

        return (value >> 10 & 0x1F, value >> 5 & 0x1F, value & 0x1F);
    }

    static int Expand(int value) => value << 1 | value >> 3;

    [TestCase(false, 1960)]
    [TestCase(true,  1976)]
    public void DecodesFramePixelsAndAudio(bool xp, int samples)
    {
        byte[] frame = Frame(xp, Pixels(), 0x90);
        frame.Should().HaveCount(samples * 10);

        var decoder = new VideoNowColorDecoder();
        decoder.Process(frame);

        List<(byte[] pixels, byte[] audio)> frames = decoder.TakeFrames();

        frames.Should().HaveCount(1);
        decoder.Variant.Should().Be(xp ? VideoNowColorVariant.Xp : VideoNowColorVariant.Color);
        decoder.SamplesPerFrame.Should().Be(samples);
        frames[0].audio.Should().HaveCount(samples).And.AllBeEquivalentTo((byte)0x90);
        frames[0].pixels.Should().HaveCount(144 * 80 * 2);

        Rgb(frames[0].pixels, 0).Should().Be((Expand(0x1), Expand(0x3), Expand(0x4)));
        Rgb(frames[0].pixels, 1).Should().Be((Expand(0x7), Expand(0x2), Expand(0x5)));
        Rgb(frames[0].pixels, 2).Should().Be((Expand(0x6), Expand(0x8), Expand(0xB)));
        Rgb(frames[0].pixels, 3).Should().Be((Expand(0xC), Expand(0x9), Expand(0xA)));
        Rgb(frames[0].pixels, 4).Should().Be((0, 0, 0));
    }

    [Test]
    public void FindsFramesAfterLeadingDataAndAcrossCalls()
    {
        List<byte> stream = [];
        stream.AddRange(new byte[1234]);
        stream.AddRange(Frame(false, Pixels(), 1));
        stream.AddRange(Frame(false, new byte[17280], 2));

        byte[] data    = stream.ToArray();
        var    decoder = new VideoNowColorDecoder();

        for(var offset = 0; offset < data.Length; offset += 777)
            decoder.Process(data.AsSpan(offset, Math.Min(777, data.Length - offset)));

        List<(byte[] pixels, byte[] audio)> frames = decoder.TakeFrames();

        frames.Should().HaveCount(2);
        frames[0].audio[0].Should().Be(1);
        frames[1].audio[0].Should().Be(2);
        decoder.Resyncs.Should().Be(0);
    }

    [Test]
    public void ResynchronisesAfterMissingData()
    {
        byte[]     first  = Frame(true, Pixels(), 1);
        List<byte> stream = [];

        // A frame cut short, then whole ones
        stream.AddRange(first.AsSpan(0, 5000).ToArray());
        stream.AddRange(Frame(true, Pixels(), 2));
        stream.AddRange(Frame(true, Pixels(), 3));

        var decoder = new VideoNowColorDecoder();
        decoder.Process(stream.ToArray());

        List<(byte[] pixels, byte[] audio)> frames = decoder.TakeFrames();

        decoder.Resyncs.Should().BeGreaterThan(0);
        frames[^1].audio[0].Should().Be(3);
        frames[^2].audio[0].Should().Be(2);
    }

    [Test]
    public void IdentifiesVariants()
    {
        VideoNowColorDecoder.Identify(Frame(false, Pixels(), 0x80)).Should().Be(VideoNowColorVariant.Color);
        VideoNowColorDecoder.Identify(Frame(true,  Pixels(), 0x80)).Should().Be(VideoNowColorVariant.Xp);

        var audio = new byte[40000];
        new Random(3).NextBytes(audio);
        VideoNowColorDecoder.Identify(audio).Should().Be(VideoNowColorVariant.None);
    }
}