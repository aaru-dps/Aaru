// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : AviWriterTests.cs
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
using System.IO;
using System.Text;
using Aaru.Core.Graphics;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Graphics;

/// <summary>AVI files with RLE8 video and PCM audio</summary>
[TestFixture]
[Category("Unit")]
public class AviWriterTests
{
    const int WIDTH  = 30;
    const int HEIGHT = 20;
    const int AUDIO  = 2352;

    static List<(string id, int offset, int size)> Chunks(byte[] avi, int start, int end)
    {
        List<(string id, int offset, int size)> chunks = [];

        while(start + 8 <= end)
        {
            string id   = Encoding.ASCII.GetString(avi, start, 4);
            var    size = (int)BinaryPrimitives.ReadUInt32LittleEndian(avi.AsSpan(start + 4));
            chunks.Add((id, start, size));
            start += 8 + size + (size & 1);
        }

        return chunks;
    }

    /// <summary>Decodes Microsoft RLE8 over a previous frame, lines bottom to top</summary>
    static void DecodeRle8(ReadOnlySpan<byte> rle, byte[] frame)
    {
        int line = HEIGHT - 1;
        var x    = 0;
        var i    = 0;

        while(i < rle.Length)
        {
            byte count = rle[i++];
            byte value = rle[i++];

            if(count > 0)
            {
                for(var j = 0; j < count; j++) frame[line * WIDTH + x++] = value;

                continue;
            }

            switch(value)
            {
                case 0:
                    line--;
                    x = 0;

                    continue;
                case 1:
                    return;
                case 2:
                    throw new InvalidDataException("Delta escapes are not written");
            }

            for(var j = 0; j < value; j++) frame[line * WIDTH + x++] = rle[i++];

            if((value & 1) != 0) i++;
        }

        throw new InvalidDataException("Missing end of bitmap");
    }

    static byte[] Frame(int seed)
    {
        var random = new Random(seed);
        var frame  = new byte[WIDTH * HEIGHT];

        // Runs, single pixels and noise
        for(var i = 0; i < frame.Length; i++) frame[i] = (byte)(i % WIDTH < 10 ? 7 : random.Next(4));

        return frame;
    }

    [Test]
    public void WritesValidAvi()
    {
        var    palette = new byte[256 * 3];
        byte[] first   = Frame(1);
        byte[] third   = (byte[])first.Clone();
        Array.Fill(third, (byte)200, 5 * WIDTH, WIDTH);
        var newPalette = new byte[256 * 3];
        newPalette[3] = 0x80;

        var stream = new MemoryStream();

        var writer = new AviWriter(stream, AviVideoFormat.Rle8, WIDTH, HEIGHT, 75, 1, 44100, 2, 16, palette, 150);
        writer.WriteFrame(first, [],         new byte[AUDIO]);
        writer.WriteFrame(first, [],         new byte[AUDIO]);
        writer.WriteFrame(third, newPalette, new byte[AUDIO]);
        writer.Close();

        byte[] avi = stream.ToArray();

        Encoding.ASCII.GetString(avi, 0, 4).Should().Be("RIFF");
        Encoding.ASCII.GetString(avi, 8, 4).Should().Be("AVI ");
        BinaryPrimitives.ReadUInt32LittleEndian(avi.AsSpan(4)).Should().Be((uint)(avi.Length - 8));

        List<(string id, int offset, int size)> top = Chunks(avi, 12, avi.Length);
        top.ConvertAll(static c => c.id).Should().Equal("LIST", "LIST", "idx1");

        (string _, int moviOffset, int moviSize) = top[1];
        Encoding.ASCII.GetString(avi, moviOffset + 8, 4).Should().Be("movi");

        List<(string id, int offset, int size)> movi = Chunks(avi, moviOffset + 12, moviOffset + 8 + moviSize);

        // Palette after the first keyframe, then the change before and after the third frame, that is a keyframe
        movi.ConvertAll(static c => c.id)
            .Should()
            .Equal("00dc", "00pc", "01wb", "00dc", "01wb", "00pc", "00dc", "00pc", "01wb");

        movi[5].size.Should().Be(4 + 256 * 4);
        avi[movi[5].offset + 8 + 4 + 4].Should().Be(0x80);

        // Unchanged frame is only an end of bitmap
        movi[3].size.Should().Be(2);

        var decoded = new byte[WIDTH * HEIGHT];
        DecodeRle8(avi.AsSpan(movi[0].offset + 8, movi[0].size), decoded);
        decoded.Should().Equal(first);

        DecodeRle8(avi.AsSpan(movi[3].offset + 8, movi[3].size), decoded);
        decoded.Should().Equal(first);

        DecodeRle8(avi.AsSpan(movi[6].offset + 8, movi[6].size), decoded);
        decoded.Should().Equal(third);

        // Index has one entry per chunk, offsets relative to the movi fourcc
        (string _, int indexOffset, int indexSize) = top[2];
        indexSize.Should().Be(movi.Count * 16);

        for(var i = 0; i < movi.Count; i++)
        {
            int entry = indexOffset + 8 + i * 16;
            Encoding.ASCII.GetString(avi, entry, 4).Should().Be(movi[i].id);
            BinaryPrimitives.ReadUInt32LittleEndian(avi.AsSpan(entry + 8))
                            .Should()
                            .Be((uint)(movi[i].offset - (moviOffset + 8)));
        }

        // Frame count in the main header and the audio length in samples
        int avih = Array.IndexOf(avi, (byte)'a', 12);
        Encoding.ASCII.GetString(avi, avih, 4).Should().Be("avih");
        BinaryPrimitives.ReadUInt32LittleEndian(avi.AsSpan(avih + 8 + 16)).Should().Be(3);
        writer.Frames.Should().Be(3);
    }

    [Test]
    public void DeltaFrameOnlyHoldsChangedLines()
    {
        var    palette = new byte[256 * 3];
        byte[] first   = Frame(2);
        byte[] second  = (byte[])first.Clone();
        second[HEIGHT / 2 * WIDTH] ^= 0xFF;

        var stream = new MemoryStream();

        using(var writer = new AviWriter(stream, AviVideoFormat.Rle8, WIDTH, HEIGHT, 75, 1, 44100, 2, 16, palette, 150))
        {
            writer.WriteFrame(first,  [], []);
            writer.WriteFrame(second, [], []);
        }

        byte[]                                  avi  = stream.ToArray();
        List<(string id, int offset, int size)> top  = Chunks(avi, 12, avi.Length);
        List<(string id, int offset, int size)> movi = Chunks(avi, top[1].offset + 12, top[1].offset + 8 + top[1].size);

        movi[2].id.Should().Be("00dc");
        movi[2].size.Should().BeLessThan(movi[0].size / 2);

        var decoded = (byte[])first.Clone();
        DecodeRle8(avi.AsSpan(movi[2].offset + 8, movi[2].size), decoded);
        decoded.Should().Equal(second);
    }

    [Test]
    public void WritesEightBitMonoAudioAndAspect()
    {
        var palette = new byte[256 * 3];
        var frame   = new byte[WIDTH * HEIGHT];
        var stream  = new MemoryStream();

        using(var writer =
                  new AviWriter(stream, AviVideoFormat.Rle8, WIDTH, HEIGHT, 15, 1, 44100, 1, 8, palette, 150, 4, 3))
        {
            writer.WriteFrame(frame, [], new byte[2940]);
            writer.WriteFrame(frame, [], new byte[2940]);
        }

        byte[] avi = stream.ToArray();

        int vprp = avi.AsSpan().IndexOf("vprp"u8);
        vprp.Should().BePositive();
        BinaryPrimitives.ReadUInt32LittleEndian(avi.AsSpan(vprp + 4)).Should().Be(68);
        BinaryPrimitives.ReadUInt32LittleEndian(avi.AsSpan(vprp + 8 + 20)).Should().Be(4u << 16 | 3);

        int auds = avi.AsSpan().IndexOf("auds"u8);

        // Scale (block align), rate (bytes per second) and length in samples
        BinaryPrimitives.ReadUInt32LittleEndian(avi.AsSpan(auds + 20)).Should().Be(1);
        BinaryPrimitives.ReadUInt32LittleEndian(avi.AsSpan(auds + 24)).Should().Be(44100);
        BinaryPrimitives.ReadUInt32LittleEndian(avi.AsSpan(auds + 32)).Should().Be(5880);

        int format = avi.AsSpan(auds).IndexOf("strf"u8) + auds + 8;
        BinaryPrimitives.ReadUInt16LittleEndian(avi.AsSpan(format + 2)).Should().Be(1);
        BinaryPrimitives.ReadUInt16LittleEndian(avi.AsSpan(format + 12)).Should().Be(1);
        BinaryPrimitives.ReadUInt16LittleEndian(avi.AsSpan(format + 14)).Should().Be(8);
    }

    [Test]
    public void WritesRgb555FramesBottomUpWithRationalRate()
    {
        const int width  = 6;
        const int height = 3;
        var       frame  = new byte[width * height * 2];

        // Pixel value = its index, little-endian
        for(var p = 0; p < width * height; p++)
            BinaryPrimitives.WriteUInt16LittleEndian(frame.AsSpan(p * 2), (ushort)p);

        var stream = new MemoryStream();

        using(var writer = new AviWriter(stream, AviVideoFormat.Rgb555, width, height, 35280, 1976, 35280, 1, 8, [],
                                         150))
            writer.WriteFrame(frame, [], new byte[1976]);

        byte[] avi = stream.ToArray();

        int vids = avi.AsSpan().IndexOf("vids"u8);
        Encoding.ASCII.GetString(avi, vids + 4, 4).Should().Be("DIB ");
        BinaryPrimitives.ReadUInt32LittleEndian(avi.AsSpan(vids + 20)).Should().Be(1976);
        BinaryPrimitives.ReadUInt32LittleEndian(avi.AsSpan(vids + 24)).Should().Be(35280);

        // Bitmap header: 16 bits per pixel, uncompressed, rows of 12 bytes padded to 12
        int format = avi.AsSpan(vids).IndexOf("strf"u8) + vids + 8;
        BinaryPrimitives.ReadUInt16LittleEndian(avi.AsSpan(format + 14)).Should().Be(16);
        BinaryPrimitives.ReadUInt32LittleEndian(avi.AsSpan(format + 16)).Should().Be(0);

        int chunk = avi.AsSpan().IndexOf("00db"u8);
        BinaryPrimitives.ReadUInt32LittleEndian(avi.AsSpan(chunk + 4)).Should().Be(width * height * 2);

        // First stored row is the bottom one
        BinaryPrimitives.ReadUInt16LittleEndian(avi.AsSpan(chunk + 8)).Should().Be((ushort)(2 * width));
        BinaryPrimitives.ReadUInt16LittleEndian(avi.AsSpan(chunk + 8 + 2 * width * 2)).Should().Be(0);
    }
}