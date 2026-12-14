// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Constants.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disc image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Contains constants for Applesauce WOZ and MOOF bitstream images.
//
// --[ License ] --------------------------------------------------------------
//
//     Permission is hereby granted, free of charge, to any person obtaining a
//     copy of this software and associated documentation files (the
//     "Software"), to deal in the Software without restriction, including
//     without limitation the rights to use, copy, modify, merge, publish,
//     distribute, sublicense, and/or sell copies of the Software, and to
//     permit persons to whom the Software is furnished to do so, subject to
//     the following conditions:
//
//     The above copyright notice and this permission notice shall be included
//     in all copies or substantial portions of the Software.
//
//     THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS
//     OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF
//     MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT.
//     IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY
//     CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT,
//     TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE
//     SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/

namespace Aaru.Images;

public abstract partial class ApplesauceBitstreamImage
{
    /// <summary>Bytes of the file header: signature, high bit test, line test and CRC</summary>
    const int HEADER_SIZE = 12;
    /// <summary>Bytes of a chunk header: identifier and size</summary>
    const int CHUNK_HEADER_SIZE = 8;
    /// <summary>Bytes of the INFO chunk's data</summary>
    const int INFO_SIZE = 60;
    /// <summary>Entries of a track map: 160 quarter tracks, or 80 tracks of two sides</summary>
    const int MAP_ENTRIES = 160;
    /// <summary>Track map entry of a position with no track</summary>
    const byte NO_TRACK = 0xFF;
    /// <summary>Blocks track data is stored in, aligned to the start of the file</summary>
    const int BLOCK_SIZE = 512;
    /// <summary>Block the track data of version 2 and MOOF images starts at</summary>
    const int FIRST_TRACK_BLOCK = 3;
    /// <summary>Bytes of a track entry of version 2 and MOOF images</summary>
    const int TRK_SIZE = 8;
    /// <summary>Bytes of a track of version 1 images</summary>
    const int WOZ1_TRACK_SIZE = 6656;
    /// <summary>Bytes of the cells of a track of version 1 images</summary>
    const int WOZ1_BITS_SIZE = 6646;
    /// <summary>Version 1 splice point of a track without one</summary>
    const ushort WOZ1_NO_SPLICE = 0xFFFF;
    /// <summary>Duration of a tick of the optimal bit timing and of the flux tracks, in picoseconds</summary>
    const ulong TICK_PICOSECONDS = 125_000;
    /// <summary>Optimal bit timing of 5.25" disks, 4 µs</summary>
    const byte TIMING_525 = 32;
    /// <summary>Optimal bit timing of 3.5" GCR disks, 2 µs</summary>
    const byte TIMING_35 = 16;
    /// <summary>Optimal bit timing of 3.5" MFM disks, 1 µs</summary>
    const byte TIMING_MFM = 8;
    /// <summary>Bytes of a WTRK entry before its commands</summary>
    const int WTRK_HEADER_SIZE = 8;
    /// <summary>Bytes of a WCMD write command</summary>
    const int WCMD_SIZE = 12;
    /// <summary>Most bytes the creator field holds</summary>
    const int CREATOR_SIZE = 32;

    /// <summary>What follows the signature: high bit test, then LF CR LF</summary>
    static readonly byte[] _headerTail = [0xFF, 0x0A, 0x0D, 0x0A];
    static readonly byte[] _infoId = "INFO"u8.ToArray();
    static readonly byte[] _tmapId = "TMAP"u8.ToArray();
    static readonly byte[] _trksId = "TRKS"u8.ToArray();
    static readonly byte[] _fluxId = "FLUX"u8.ToArray();
    static readonly byte[] _writId = "WRIT"u8.ToArray();
    static readonly byte[] _metaId = "META"u8.ToArray();
}