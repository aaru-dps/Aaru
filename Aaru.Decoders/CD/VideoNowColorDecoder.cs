// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : VideoNowColorDecoder.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Device structures decoders.
//
// --[ Description ] ----------------------------------------------------------
//
//     Decodes the video and audio stored in VideoNow Color, Jr and XP discs.
//
// --[ License ] --------------------------------------------------------------
//
//     This library is free software; you can redistribute it and/or modify
//     it under the terms of the GNU Lesser General Public License as
//     published by the Free Software Foundation; either version 2.1 of the
//     License, or (at your option) any later version.
//
//     This library is distributed in the hope that it will be useful, but
//     WITHOUT ANY WARRANTY; without even the implied warranty of
//     MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the GNU
//     Lesser General Public License for more details.
//
//     You should have received a copy of the GNU Lesser General Public
//     License along with this library; if not, see <http://www.gnu.org/licenses/>.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/

using System;
using System.Collections.Generic;

namespace Aaru.Decoders.CD;

/// <summary>Kinds of colour VideoNow streams</summary>
public enum VideoNowColorVariant
{
    /// <summary>Not a colour VideoNow stream</summary>
    None,
    /// <summary>VideoNow Color, Jr or FX</summary>
    Color,
    /// <summary>VideoNow XP</summary>
    Xp
}

/// <summary>Decodes the video and audio of VideoNow Color, Jr and XP discs</summary>
/// <remarks>
///     The disc is read as Compact Disc audio, but the bytes form groups of 10: 9 video bytes and an unsigned 8-bit
///     mono audio sample. A frame starts with a sync word in the video bytes of consecutive groups, repeated 24 times
///     on Color discs and 12 times on XP ones, followed by a header and the picture: 144x80 pixels of 4-bit red, green
///     and blue. The discs are played at twice the speed, so the audio is at 35280 Hz, and frames last 1960 samples on
///     Color discs, 18 per second, and 1976 samples on XP ones. Linear playback in disc order is decoded, the XP
///     branching tables are not used. Based on the description of the format published by the vxp project.
/// </remarks>
public sealed class VideoNowColorDecoder
{
    /// <summary>Picture width in pixels</summary>
    public const int WIDTH = 144;
    /// <summary>Picture height in pixels</summary>
    public const int HEIGHT = 80;
    /// <summary>Audio samples per second</summary>
    public const int SAMPLE_RATE = 35280;
    /// <summary>Audio samples in a Color frame</summary>
    public const int COLOR_SAMPLES_PER_FRAME = 1960;
    /// <summary>Audio samples in an XP frame</summary>
    public const int XP_SAMPLES_PER_FRAME = 1976;

    const int GROUP_SIZE       = 10;
    const int VIDEO_PER_GROUP  = 9;
    const int COLOR_SYNCS      = 24;
    const int XP_SYNCS         = 12;
    const int COLOR_HEADER     = 360;
    const int XP_HEADER        = 504;
    const int PIXEL_BYTES      = WIDTH * HEIGHT * 3 / 2;
    const int HALF_ROW_BYTES   = WIDTH * 3 / 4;
    const int ROW_BYTES        = HALF_ROW_BYTES * 2;
    const int SEARCH_KEEP      = COLOR_SYNCS * GROUP_SIZE;
    const int MAX_PENDING      = XP_SAMPLES_PER_FRAME * GROUP_SIZE * 2;

    static readonly byte[] _sync = [0x81, 0xE3, 0xE3, 0xC7, 0xC7, 0x81, 0x81, 0xE3, 0xC7];

    readonly List<(byte[] pixels, byte[] audio)> _frames = [];
    byte[]                                       _buffer = new byte[MAX_PENDING];
    int                                          _length;
    bool                                         _synced;

    /// <summary>Kind of stream found, from the first frame</summary>
    public VideoNowColorVariant Variant { get; private set; }

    /// <summary>Frames decoded so far</summary>
    public long Pictures { get; private set; }

    /// <summary>Times the stream lost the frame alignment and it had to be searched again</summary>
    public int Resyncs { get; private set; }

    /// <summary>Audio samples in each frame of the stream found</summary>
    public int SamplesPerFrame => Variant == VideoNowColorVariant.Xp ? XP_SAMPLES_PER_FRAME : COLOR_SAMPLES_PER_FRAME;

    /// <summary>Checks if some audio sector data holds a colour VideoNow stream</summary>
    /// <param name="data">Audio sector data, at least as long as a frame</param>
    /// <returns>Kind of stream found</returns>
    public static VideoNowColorVariant Identify(ReadOnlySpan<byte> data)
    {
        int position = FindFrame(data);

        return position < 0 ? VideoNowColorVariant.None : VariantAt(data, position);
    }

    /// <summary>Forgets any partial frame, as when a new track starts</summary>
    public void Reset()
    {
        _length = 0;
        _synced = false;
    }

    /// <summary>Processes the next bytes of the disc</summary>
    /// <param name="data">Audio sector data, in order</param>
    public void Process(ReadOnlySpan<byte> data)
    {
        if(_length + data.Length > _buffer.Length) Array.Resize(ref _buffer, _length + data.Length);

        data.CopyTo(_buffer.AsSpan(_length));
        _length += data.Length;

        var consumed = 0;

        while(true)
        {
            ReadOnlySpan<byte> pending = _buffer.AsSpan(consumed, _length - consumed);

            if(!_synced)
            {
                int start = FindFrame(pending);

                if(start < 0)
                {
                    // Keep only what could hold the start of a sync run
                    consumed = Math.Max(consumed, _length - SEARCH_KEEP);

                    break;
                }

                consumed += start;
                _synced  =  true;

                if(Variant == VideoNowColorVariant.None) Variant = VariantAt(pending, start);

                continue;
            }

            if(pending.Length < SEARCH_KEEP) break;

            VideoNowColorVariant variant = VariantAt(pending, 0);

            if(variant == VideoNowColorVariant.None)
            {
                // Alignment lost, look for the next frame
                Resyncs++;
                _synced = false;
                consumed++;

                continue;
            }

            int frameSize = (variant == VideoNowColorVariant.Xp ? XP_SAMPLES_PER_FRAME : COLOR_SAMPLES_PER_FRAME) *
                            GROUP_SIZE;

            if(pending.Length < frameSize) break;

            // A frame cut short shows the next one starting inside it, the cut frame is left out
            int headerSize = (variant == VideoNowColorVariant.Xp ? XP_HEADER : COLOR_HEADER) / VIDEO_PER_GROUP *
                             GROUP_SIZE;

            int next = FindFrame(pending[headerSize..frameSize]);

            if(next >= 0)
            {
                Resyncs++;
                consumed += headerSize + next;

                continue;
            }

            DecodeFrame(pending[..frameSize], variant);
            consumed += frameSize;
        }

        // Move what is left to the start of the buffer
        _buffer.AsSpan(consumed, _length - consumed).CopyTo(_buffer);
        _length -= consumed;
    }

    /// <summary>Takes the frames decoded so far</summary>
    /// <returns>Each frame as little-endian RGB555 pixels, top line first, and its unsigned 8-bit audio</returns>
    public List<(byte[] pixels, byte[] audio)> TakeFrames()
    {
        List<(byte[] pixels, byte[] audio)> frames = [.._frames];
        _frames.Clear();

        return frames;
    }

    /// <summary>Finds the first position where a frame starts</summary>
    static int FindFrame(ReadOnlySpan<byte> data)
    {
        for(var position = 0; position + SEARCH_KEEP <= data.Length; position++)
        {
            if(data[position] == _sync[0] && VariantAt(data, position) != VideoNowColorVariant.None) return position;
        }

        return -1;
    }

    /// <summary>Tells the kind of frame starting at a position by counting its sync words, 10 bytes apart</summary>
    /// <remarks>Needs <see cref="SEARCH_KEEP" /> bytes from the position to tell Color frames from XP ones.</remarks>
    static VideoNowColorVariant VariantAt(ReadOnlySpan<byte> data, int position)
    {
        // The middle of a sync run is not the start of a frame
        if(position >= GROUP_SIZE && data.Slice(position - GROUP_SIZE, VIDEO_PER_GROUP).SequenceEqual(_sync))
            return VideoNowColorVariant.None;

        var syncs = 0;

        while(syncs < COLOR_SYNCS                                       &&
              position + syncs * GROUP_SIZE + VIDEO_PER_GROUP <= data.Length &&
              data.Slice(position + syncs * GROUP_SIZE, VIDEO_PER_GROUP).SequenceEqual(_sync))
        {
            syncs++;
        }

        return syncs switch
               {
                   COLOR_SYNCS => VideoNowColorVariant.Color,
                   XP_SYNCS    => VideoNowColorVariant.Xp,
                   _           => VideoNowColorVariant.None
               };
    }

    void DecodeFrame(ReadOnlySpan<byte> frame, VideoNowColorVariant variant)
    {
        int groups = frame.Length / GROUP_SIZE;
        var video  = new byte[groups * VIDEO_PER_GROUP];
        var audio  = new byte[groups];

        for(var group = 0; group < groups; group++)
        {
            frame.Slice(group * GROUP_SIZE, VIDEO_PER_GROUP).CopyTo(video.AsSpan(group * VIDEO_PER_GROUP));
            audio[group] = frame[group * GROUP_SIZE + VIDEO_PER_GROUP];
        }

        int                header = variant == VideoNowColorVariant.Xp ? XP_HEADER : COLOR_HEADER;
        ReadOnlySpan<byte> data   = video.AsSpan(header, PIXEL_BYTES);
        var                pixels = new byte[WIDTH * HEIGHT * 2];
        var                output = 0;

        for(var y = 0; y < HEIGHT; y++)
        {
            ReadOnlySpan<byte> upper = data.Slice(y * ROW_BYTES,                  HALF_ROW_BYTES);
            ReadOnlySpan<byte> lower = data.Slice(y * ROW_BYTES + HALF_ROW_BYTES, HALF_ROW_BYTES);

            // Each 3 bytes of both half rows hold 4 pixels of 3 components
            for(var i = 0; i < HALF_ROW_BYTES; i += 3)
            {
                byte a0 = upper[i], a1 = upper[i + 1], a2 = upper[i + 2];
                byte b0 = lower[i], b1 = lower[i + 1], b2 = lower[i + 2];

                Pixel(pixels, ref output, Low(a0),  Low(b0),  High(b0));
                Pixel(pixels, ref output, Low(b1),  High(a0), Low(a1));
                Pixel(pixels, ref output, High(a1), High(b1), Low(b2));
                Pixel(pixels, ref output, High(b2), Low(a2),  High(a2));
            }
        }

        _frames.Add((pixels, audio));
        Pictures++;
    }

    static int Low(byte value) => value & 0x0F;

    static int High(byte value) => value >> 4;

    /// <summary>Stores a pixel of 4-bit components as little-endian RGB555</summary>
    static void Pixel(byte[] pixels, ref int output, int red, int green, int blue)
    {
        int color = (Expand(red) << 10) | (Expand(green) << 5) | Expand(blue);
        pixels[output++] = (byte)color;
        pixels[output++] = (byte)(color >> 8);
    }

    static int Expand(int value) => (value << 1) | (value >> 3);
}