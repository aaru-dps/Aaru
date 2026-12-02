// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : VideoNowDecoder.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Device structures decoders.
//
// --[ Description ] ----------------------------------------------------------
//
//     Decodes the video and audio stored in black and white VideoNow discs.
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

/// <summary>Decodes the video and audio of black and white VideoNow discs</summary>
/// <remarks>
///     The disc is read as Compact Disc audio, but each 16-bit stereo sample is a group of 4 bytes: 2 video bytes, a
///     marker, and an unsigned 8-bit mono audio sample at 44100 Hz. A frame is a header, whose groups are marked E1, C3
///     or A5, followed by 1600 groups marked 5A that hold the picture, and a footer marked D2, B4 or 96. The picture is
///     80x80 pixels of 16 grey levels, 2 pixels per byte with the left one in the high nibble, top line first. Frames
///     nominally take 2940 groups, so 15 per second, but the headers can be shorter. Groups marked 0 are padding.
///     Based on the descriptions of the format published by the PVDTools and vxp projects.
/// </remarks>
public sealed class VideoNowDecoder
{
    /// <summary>Picture width in pixels</summary>
    public const int WIDTH = 80;
    /// <summary>Picture height in pixels</summary>
    public const int HEIGHT = 80;
    /// <summary>Grey levels</summary>
    public const int GREYS = 16;
    /// <summary>Audio samples per second</summary>
    public const int SAMPLE_RATE = 44100;
    /// <summary>Audio samples, or groups, in a nominal frame</summary>
    public const int SAMPLES_PER_FRAME = 2940;
    /// <summary>Nominal frames per second</summary>
    public const int FRAMES_PER_SECOND = SAMPLE_RATE / SAMPLES_PER_FRAME;

    const int  GROUP_SIZE     = 4;
    const int  MARKER_OFFSET  = 2;
    const int  AUDIO_OFFSET   = 3;
    const int  PICTURE_GROUPS = 1600;
    const byte PICTURE_MARKER = 0x5A;
    const byte SILENCE        = 0x80;

    readonly List<byte>                                _audio   = [];
    readonly List<(long sample, byte[] pixels)>        _frames  = [];
    readonly byte[]                                    _group   = new byte[GROUP_SIZE];
    readonly byte[]                                    _picture = new byte[PICTURE_GROUPS * 2];
    int                                                _groupFill;
    bool                                               _headerSeen;
    int                                                _pictureGroups;
    long                                               _samples;

    /// <summary>Complete pictures found so far</summary>
    public long Pictures { get; private set; }

    /// <summary>Gets the grey palette, as red, green and blue bytes</summary>
    /// <param name="palette">Receives at least <see cref="GREYS" /> x 3 bytes</param>
    public static void GetPalette(Span<byte> palette)
    {
        for(var i = 0; i < GREYS; i++)
        {
            var grey = (byte)(i * 17);
            palette[i * 3]     = grey;
            palette[i * 3 + 1] = grey;
            palette[i * 3 + 2] = grey;
        }
    }

    /// <summary>Checks if some audio sector data holds a black and white VideoNow stream</summary>
    /// <remarks>It does if a complete picture is found, Compact Disc audio never has such a run of markers.</remarks>
    /// <param name="data">Audio sector data, at least 5 sectors to hold a whole frame</param>
    /// <returns><c>true</c> if a VideoNow picture was found</returns>
    public static bool Identify(ReadOnlySpan<byte> data)
    {
        var decoder = new VideoNowDecoder();
        decoder.Process(data);

        return decoder.Pictures > 0;
    }

    /// <summary>Processes the next bytes of the disc</summary>
    /// <param name="data">Audio sector data, in order, as many bytes as wanted each time</param>
    public void Process(ReadOnlySpan<byte> data)
    {
        foreach(byte value in data)
        {
            _group[_groupFill++] = value;

            if(_groupFill < GROUP_SIZE) continue;

            _groupFill = 0;
            ProcessGroup();
        }
    }

    /// <summary>Takes the audio decoded so far</summary>
    /// <returns>Unsigned 8-bit mono samples</returns>
    public byte[] TakeAudio()
    {
        byte[] audio = _audio.ToArray();
        _audio.Clear();

        return audio;
    }

    /// <summary>Takes the pictures completed so far</summary>
    /// <returns>
    ///     Each picture, as <see cref="WIDTH" /> x <see cref="HEIGHT" /> grey levels top line first, with the number of
    ///     audio samples decoded when it was completed
    /// </returns>
    public List<(long sample, byte[] pixels)> TakePictures()
    {
        List<(long sample, byte[] pixels)> frames = [.._frames];
        _frames.Clear();

        return frames;
    }

    void ProcessGroup()
    {
        byte marker = _group[MARKER_OFFSET];

        _audio.Add(marker == 0 ? SILENCE : _group[AUDIO_OFFSET]);
        _samples++;

        if(marker == PICTURE_MARKER)
        {
            // A picture only counts if it comes right after a header
            if(!_headerSeen) return;

            if(_pictureGroups < PICTURE_GROUPS)
            {
                _picture[_pictureGroups * 2]     = _group[0];
                _picture[_pictureGroups * 2 + 1] = _group[1];
            }

            _pictureGroups++;

            return;
        }

        // The picture ends, it is only valid with exactly its size
        if(_pictureGroups == PICTURE_GROUPS) CompletePicture();

        _pictureGroups = 0;
        _headerSeen    = marker is 0xE1 or 0xC3 or 0xA5;
    }

    void CompletePicture()
    {
        var pixels = new byte[WIDTH * HEIGHT];

        for(var i = 0; i < _picture.Length; i++)
        {
            pixels[i * 2]     = (byte)(_picture[i] >> 4);
            pixels[i * 2 + 1] = (byte)(_picture[i] & 0x0F);
        }

        _frames.Add((_samples, pixels));
        Pictures++;
    }
}