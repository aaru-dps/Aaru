// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : AviWriter.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Core algorithms.
//
// --[ Description ] ----------------------------------------------------------
//
//     Writes AVI files with palettized RLE8 video and PCM audio.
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
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;

namespace Aaru.Core.Graphics;

/// <summary>Video formats an <see cref="AviWriter" /> can write</summary>
public enum AviVideoFormat
{
    /// <summary>8-bit palettized Microsoft RLE, with delta frames and palette changes</summary>
    Rle8,
    /// <summary>Uncompressed 16-bit RGB with 5 bits per component, every frame a keyframe</summary>
    Rgb555
}

/// <summary>Writes an AVI file with 8-bit palettized Microsoft RLE or uncompressed RGB555 video and PCM audio</summary>
/// <remarks>
///     Frames that only change some lines are written as delta frames, that only contain those lines. A keyframe is
///     written at the start, periodically, and after every palette change. The stream must be seekable, as the headers
///     are completed when the file is closed. A display aspect ratio, if given, is stored as OpenDML video properties.
/// </remarks>
public sealed class AviWriter : IDisposable
{
    const int  PALETTE_COLORS        = 256;
    const int  AVIF_HASINDEX         = 0x10;
    const int  AVIF_ISINTERLEAVED    = 0x100;
    const int  AVIIF_KEYFRAME        = 0x10;
    const int  AVISF_VIDEO_PALCHANGES = 0x10000;
    const int  BI_RGB                = 0;
    const int  BI_RLE8               = 1;
    const int  WAVE_FORMAT_PCM       = 1;
    const int  STREAM_HEADER_SIZE    = 56;
    const int  MAIN_HEADER_SIZE      = 56;
    const int  BITMAP_HEADER_SIZE    = 40;
    const int  WAVE_FORMAT_SIZE      = 18;
    const int  INDEX_ENTRY_SIZE      = 16;
    const int  VIDEO_PROPERTIES_SIZE = 68;
    const byte RLE_ESCAPE            = 0;
    const byte RLE_END_OF_LINE       = 0;
    const byte RLE_END_OF_BITMAP     = 1;
    const int  RLE_MAX_RUN           = 255;
    const int  RLE_MIN_ABSOLUTE      = 3;

    readonly int                                     _audioBits;
    readonly int                                     _audioBlockAlign;
    readonly int                                     _audioChannels;
    readonly AviVideoFormat                          _format;
    readonly int                                     _frameRate;
    readonly int                                     _frameScale;
    readonly int                                     _height;
    readonly byte[]                                  _palette = new byte[PALETTE_COLORS * 3];
    readonly List<(uint id, uint flags, uint offset, uint size)> _index = [];
    readonly int                                     _keyframeInterval;
    readonly byte[]                                  _previous;
    readonly byte[]                                  _rle;
    readonly int                                     _sampleRate;
    readonly Stream                                  _stream;
    readonly int                                     _width;
    long                                             _audioLengthPosition;
    long                                             _audioSamples;
    long                                             _framesSinceKeyframe;
    bool                                             _closed;
    uint                                             _maxAudioChunk;
    uint                                             _maxVideoChunk;
    long                                             _mainHeaderPosition;
    long                                             _moviPosition;
    long                                             _videoBufferPosition;
    long                                             _audioBufferPosition;
    long                                             _videoLengthPosition;

    /// <summary>Starts writing an AVI file</summary>
    /// <param name="stream">Seekable output stream</param>
    /// <param name="format">Video format</param>
    /// <param name="width">Frame width in pixels</param>
    /// <param name="height">Frame height in pixels</param>
    /// <param name="frameRate">Frames per <paramref name="frameScale" /> seconds</param>
    /// <param name="frameScale">Seconds the frame rate is given for, so frames per second is rate / scale</param>
    /// <param name="sampleRate">Audio samples per second</param>
    /// <param name="audioChannels">Audio channels</param>
    /// <param name="audioBits">Bits per audio sample, 8 (unsigned) or 16 (signed little-endian)</param>
    /// <param name="palette">Initial palette, 256 colours as red, green and blue bytes, ignored for RGB555</param>
    /// <param name="keyframeInterval">Maximum frames between keyframes</param>
    /// <param name="aspectWidth">Horizontal part of the display aspect ratio, 0 for square pixels</param>
    /// <param name="aspectHeight">Vertical part of the display aspect ratio, 0 for square pixels</param>
    public AviWriter(Stream stream, AviVideoFormat format, int width, int height, int frameRate, int frameScale,
                     int sampleRate, int audioChannels, int audioBits, ReadOnlySpan<byte> palette, int keyframeInterval,
                     int aspectWidth = 0, int aspectHeight = 0)
    {
        _stream           = stream;
        _format           = format;
        _frameRate        = frameRate;
        _frameScale       = frameScale;
        _width            = width;
        _height           = height;
        _sampleRate       = sampleRate;
        _audioChannels    = audioChannels;
        _audioBits        = audioBits;
        _audioBlockAlign  = audioChannels * audioBits / 8;
        _keyframeInterval = keyframeInterval;
        _previous         = new byte[width * height];

        if(format == AviVideoFormat.Rle8) palette.CopyTo(_palette);

        // RLE worst case is two bytes per pixel plus the line ends, RGB555 rows are padded to 4 bytes
        _rle = format == AviVideoFormat.Rle8
                   ? new byte[height * (width * 2 + 2) + 2]
                   : new byte[height * RowStride];

        WriteHeaders(aspectWidth, aspectHeight);
    }

    /// <summary>Frames written so far</summary>
    public long Frames { get; private set; }

    /// <inheritdoc />
    public void Dispose() => Close();

    /// <summary>Bytes in a row of an RGB555 frame</summary>
    int RowStride => (_width * 2 + 3) & ~3;

    /// <summary>Writes a video frame and the audio that plays with it</summary>
    /// <param name="pixels">
    ///     Top line first, one byte per pixel indexing the palette for RLE8, or a little-endian 16-bit RGB555 value per
    ///     pixel for RGB555
    /// </param>
    /// <param name="palette">New palette as red, green and blue bytes, or empty if it did not change</param>
    /// <param name="audio">Audio samples in the format given when creating the file</param>
    public void WriteFrame(ReadOnlySpan<byte> pixels, ReadOnlySpan<byte> palette, ReadOnlySpan<byte> audio)
    {
        if(_format == AviVideoFormat.Rgb555)
        {
            // Bottom line first, every frame complete
            int stride = RowStride;

            for(var y = 0; y < _height; y++)
                pixels.Slice(y * _width * 2, _width * 2).CopyTo(_rle.AsSpan((_height - 1 - y) * stride));

            WriteChunk("00db"u8, _rle, AVIIF_KEYFRAME);
            _maxVideoChunk = Math.Max(_maxVideoChunk, (uint)_rle.Length);
            Frames++;
            WriteAudio(audio);

            return;
        }

        bool keyframe = Frames == 0 || !palette.IsEmpty || _framesSinceKeyframe >= _keyframeInterval;

        if(!palette.IsEmpty)
        {
            palette[..(PALETTE_COLORS * 3)].CopyTo(_palette);
            WritePaletteChange();
        }

        int length = EncodeFrame(pixels, keyframe);

        WriteChunk("00dc"u8, _rle.AsSpan(0, length), keyframe ? AVIIF_KEYFRAME : 0);
        _maxVideoChunk = Math.Max(_maxVideoChunk, (uint)length);

        // Seeking lands on the keyframe, after the palette changes that preceded it, so the palette is repeated after
        // every keyframe for the frames that follow
        if(keyframe) WritePaletteChange();

        pixels.CopyTo(_previous);
        Frames++;
        _framesSinceKeyframe = keyframe ? 1 : _framesSinceKeyframe + 1;
        WriteAudio(audio);
    }

    void WriteAudio(ReadOnlySpan<byte> audio)
    {
        if(audio.IsEmpty) return;

        WriteChunk("01wb"u8, audio, AVIIF_KEYFRAME);
        _audioSamples  += audio.Length / _audioBlockAlign;
        _maxAudioChunk =  Math.Max(_maxAudioChunk, (uint)audio.Length);
    }

    /// <summary>Writes a palette change chunk with the whole current palette</summary>
    void WritePaletteChange()
    {
        var change = new byte[4 + PALETTE_COLORS * 4];

        // First entry 0, 0 entries meaning all 256, no flags
        for(var i = 0; i < PALETTE_COLORS; i++)
        {
            change[4 + i * 4]     = _palette[i * 3];
            change[4 + i * 4 + 1] = _palette[i * 3 + 1];
            change[4 + i * 4 + 2] = _palette[i * 3 + 2];
        }

        WriteChunk("00pc"u8, change, 0);
    }

    /// <summary>Writes the index and completes the headers</summary>
    public void Close()
    {
        if(_closed) return;

        _closed = true;

        long moviEnd = _stream.Position;

        var index = new byte[_index.Count * INDEX_ENTRY_SIZE];

        for(var i = 0; i < _index.Count; i++)
        {
            Span<byte> entry = index.AsSpan(i * INDEX_ENTRY_SIZE);
            BinaryPrimitives.WriteUInt32LittleEndian(entry,       _index[i].id);
            BinaryPrimitives.WriteUInt32LittleEndian(entry[4..],  _index[i].flags);
            BinaryPrimitives.WriteUInt32LittleEndian(entry[8..],  _index[i].offset);
            BinaryPrimitives.WriteUInt32LittleEndian(entry[12..], _index[i].size);
        }

        _stream.Write("idx1"u8);
        WriteUInt32((uint)index.Length);
        _stream.Write(index);

        long end = _stream.Position;

        // RIFF size, movi list size, totals and buffer sizes
        PatchUInt32(4,                         (uint)(end - 8));
        PatchUInt32(_moviPosition - 4,         (uint)(moviEnd - _moviPosition));
        PatchUInt32(_mainHeaderPosition + 16,  (uint)Frames);
        PatchUInt32(_mainHeaderPosition + 28,  Math.Max(_maxVideoChunk, _maxAudioChunk) + 8);
        PatchUInt32(_videoLengthPosition,      (uint)Frames);
        PatchUInt32(_videoBufferPosition,      _maxVideoChunk);
        PatchUInt32(_audioLengthPosition,      (uint)_audioSamples);
        PatchUInt32(_audioBufferPosition,      _maxAudioChunk);

        _stream.Position = end;
        _stream.Flush();
    }

    void WriteHeaders(int aspectWidth, int aspectHeight)
    {
        bool rle             = _format == AviVideoFormat.Rle8;
        long framesPerSecond = Math.Max(1, (_frameRate + _frameScale - 1) / _frameScale);
        long frameBytes      = rle ? _width * _height : _height * RowStride;

        _stream.Write("RIFF"u8);
        WriteUInt32(0);
        _stream.Write("AVI "u8);

        long hdrl = BeginList("hdrl"u8);

        // Main header
        _stream.Write("avih"u8);
        WriteUInt32(MAIN_HEADER_SIZE);
        _mainHeaderPosition = _stream.Position;
        WriteUInt32((uint)(1000000L * _frameScale / _frameRate));           // Microseconds per frame
        WriteUInt32((uint)(_sampleRate * _audioBlockAlign + frameBytes * framesPerSecond));
        WriteUInt32(0);                                                    // Padding granularity
        WriteUInt32(AVIF_HASINDEX | AVIF_ISINTERLEAVED);
        WriteUInt32(0);                                                    // Total frames
        WriteUInt32(0);                                                    // Initial frames
        WriteUInt32(2);                                                    // Streams
        WriteUInt32(0);                                                    // Suggested buffer size
        WriteUInt32((uint)_width);
        WriteUInt32((uint)_height);
        WriteUInt32(0);
        WriteUInt32(0);
        WriteUInt32(0);
        WriteUInt32(0);

        // Video stream
        long strl = BeginList("strl"u8);

        _stream.Write("strh"u8);
        WriteUInt32(STREAM_HEADER_SIZE);
        _stream.Write("vids"u8);
        _stream.Write(rle ? "mrle"u8 : "DIB "u8);
        WriteUInt32(rle ? AVISF_VIDEO_PALCHANGES : 0u);
        WriteUInt32(0); // Priority and language
        WriteUInt32(0); // Initial frames
        WriteUInt32((uint)_frameScale);
        WriteUInt32((uint)_frameRate);
        WriteUInt32(0); // Start
        _videoLengthPosition = _stream.Position;
        WriteUInt32(0);
        _videoBufferPosition = _stream.Position;
        WriteUInt32(0);
        WriteUInt32(uint.MaxValue); // Quality
        WriteUInt32(0);             // Sample size
        WriteUInt16(0);
        WriteUInt16(0);
        WriteUInt16((ushort)_width);
        WriteUInt16((ushort)_height);

        _stream.Write("strf"u8);
        WriteUInt32((uint)(BITMAP_HEADER_SIZE + (rle ? PALETTE_COLORS * 4 : 0)));
        WriteUInt32(BITMAP_HEADER_SIZE);
        WriteUInt32((uint)_width);
        WriteUInt32((uint)_height);       // Positive height, lines are stored bottom to top
        WriteUInt16(1);                   // Planes
        WriteUInt16((ushort)(rle ? 8 : 16)); // Bits per pixel
        WriteUInt32((uint)(rle ? BI_RLE8 : BI_RGB));
        WriteUInt32((uint)frameBytes);
        WriteUInt32(0);
        WriteUInt32(0);
        WriteUInt32(rle ? PALETTE_COLORS : 0u);
        WriteUInt32(0);

        if(rle)
        {
            var quads = new byte[PALETTE_COLORS * 4];

            for(var i = 0; i < PALETTE_COLORS; i++)
            {
                quads[i * 4]     = _palette[i * 3 + 2];
                quads[i * 4 + 1] = _palette[i * 3 + 1];
                quads[i * 4 + 2] = _palette[i * 3];
            }

            _stream.Write(quads);
        }

        if(aspectWidth > 0 && aspectHeight > 0)
            WriteVideoProperties((int)framesPerSecond, aspectWidth, aspectHeight);

        EndList(strl);

        // Audio stream
        strl = BeginList("strl"u8);

        _stream.Write("strh"u8);
        WriteUInt32(STREAM_HEADER_SIZE);
        _stream.Write("auds"u8);
        WriteUInt32(0); // Handler
        WriteUInt32(0); // Flags
        WriteUInt32(0); // Priority and language
        WriteUInt32(0); // Initial frames
        WriteUInt32((uint)_audioBlockAlign);
        WriteUInt32((uint)(_sampleRate * _audioBlockAlign));
        WriteUInt32(0); // Start
        _audioLengthPosition = _stream.Position;
        WriteUInt32(0);
        _audioBufferPosition = _stream.Position;
        WriteUInt32(0);
        WriteUInt32(uint.MaxValue); // Quality
        WriteUInt32((uint)_audioBlockAlign);
        WriteUInt32(0);
        WriteUInt32(0);

        _stream.Write("strf"u8);
        WriteUInt32(WAVE_FORMAT_SIZE);
        WriteUInt16(WAVE_FORMAT_PCM);
        WriteUInt16((ushort)_audioChannels);
        WriteUInt32((uint)_sampleRate);
        WriteUInt32((uint)(_sampleRate * _audioBlockAlign));
        WriteUInt16((ushort)_audioBlockAlign);
        WriteUInt16((ushort)_audioBits);
        WriteUInt16(0); // Extra size
        EndList(strl);

        EndList(hdrl);

        BeginList("movi"u8);

        // Index offsets are relative to the movi fourcc
        _moviPosition = _stream.Position - 4;
    }

    /// <summary>Writes the OpenDML video properties, that hold the display aspect ratio</summary>
    void WriteVideoProperties(int framesPerSecond, int aspectWidth, int aspectHeight)
    {
        _stream.Write("vprp"u8);
        WriteUInt32(VIDEO_PROPERTIES_SIZE);
        WriteUInt32(0); // Video format token, unknown
        WriteUInt32(0); // Video standard, unknown
        WriteUInt32((uint)framesPerSecond);
        WriteUInt32((uint)_width);
        WriteUInt32((uint)_height);
        WriteUInt32((uint)((aspectWidth << 16) | aspectHeight));
        WriteUInt32((uint)_width);
        WriteUInt32((uint)_height);
        WriteUInt32(1); // One field per frame

        // Field description: compressed and valid sizes, offsets
        WriteUInt32((uint)_height);
        WriteUInt32((uint)_width);
        WriteUInt32((uint)_height);
        WriteUInt32((uint)_width);
        WriteUInt32(0);
        WriteUInt32(0);
        WriteUInt32(0);
        WriteUInt32(0);
    }

    /// <summary>Encodes a frame as Microsoft RLE8, lines bottom to top</summary>
    /// <returns>Encoded length</returns>
    int EncodeFrame(ReadOnlySpan<byte> pixels, bool keyframe)
    {
        var position = 0;

        // Where the encoding ends, after the last line that changed, before its end of line
        var end = 0;

        for(int y = _height - 1; y >= 0; y--)
        {
            ReadOnlySpan<byte> line = pixels.Slice(y * _width, _width);

            if(keyframe || !line.SequenceEqual(_previous.AsSpan(y * _width, _width)))
            {
                position = EncodeLine(line, position);
                end      = position;
            }

            _rle[position++] = RLE_ESCAPE;
            _rle[position++] = RLE_END_OF_LINE;
        }

        // Lines after the last changed one are left as they were
        _rle[end]     = RLE_ESCAPE;
        _rle[end + 1] = RLE_END_OF_BITMAP;

        return end + 2;
    }

    int EncodeLine(ReadOnlySpan<byte> line, int position)
    {
        var x = 0;

        while(x < line.Length)
        {
            int run = RunLength(line, x, RLE_MAX_RUN);

            if(run >= RLE_MIN_ABSOLUTE)
            {
                _rle[position++] =  (byte)run;
                _rle[position++] =  line[x];
                x                += run;

                continue;
            }

            // Gather pixels until a run worth encoding starts
            int start = x;

            while(x < line.Length && x - start < RLE_MAX_RUN && RunLength(line, x, RLE_MIN_ABSOLUTE) < RLE_MIN_ABSOLUTE)
                x++;

            int literal = x - start;

            if(literal < RLE_MIN_ABSOLUTE)
            {
                for(int i = start; i < x; i++)
                {
                    _rle[position++] = 1;
                    _rle[position++] = line[i];
                }

                continue;
            }

            _rle[position++] = RLE_ESCAPE;
            _rle[position++] = (byte)literal;
            line.Slice(start, literal).CopyTo(_rle.AsSpan(position));
            position += literal;

            // Absolute runs are padded to a word
            if((literal & 1) != 0) _rle[position++] = 0;
        }

        return position;
    }

    static int RunLength(ReadOnlySpan<byte> line, int x, int max)
    {
        var run = 1;

        while(x + run < line.Length && run < max && line[x + run] == line[x]) run++;

        return run;
    }

    void WriteChunk(ReadOnlySpan<byte> id, ReadOnlySpan<byte> data, int flags)
    {
        _index.Add((BinaryPrimitives.ReadUInt32LittleEndian(id), (uint)flags,
                    (uint)(_stream.Position - _moviPosition), (uint)data.Length));

        _stream.Write(id);
        WriteUInt32((uint)data.Length);
        _stream.Write(data);

        if((data.Length & 1) != 0) _stream.WriteByte(0);
    }

    long BeginList(ReadOnlySpan<byte> type)
    {
        _stream.Write("LIST"u8);
        WriteUInt32(0);
        long start = _stream.Position;
        _stream.Write(type);

        return start;
    }

    void EndList(long start)
    {
        long end = _stream.Position;
        PatchUInt32(start - 4, (uint)(end - start));
        _stream.Position = end;
    }

    void PatchUInt32(long position, uint value)
    {
        _stream.Position = position;
        WriteUInt32(value);
    }

    void WriteUInt32(uint value)
    {
        Span<byte> buffer = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(buffer, value);
        _stream.Write(buffer);
    }

    void WriteUInt16(ushort value)
    {
        Span<byte> buffer = stackalloc byte[2];
        BinaryPrimitives.WriteUInt16LittleEndian(buffer, value);
        _stream.Write(buffer);
    }
}