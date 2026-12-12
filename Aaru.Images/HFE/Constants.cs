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
//     Contains constants for HxC Floppy Emulator (HFE) images.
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

using System;
using Aaru.Localization;


namespace Aaru.Images;

public sealed partial class HFE
{
    const int BLOCK_SIZE = 512;
    /// <summary>Bytes of one side in each block of a track</summary>
    const int SIDE_CHUNK = 256;
    /// <summary>Format revision of version 1</summary>
    const byte REVISION_1 = 0;
    /// <summary>
    ///     Most bytes of one side of a track: the track length is 16 bits and counts both sides, and HxC's writer
    ///     limits each side to this
    /// </summary>
    const int MAX_SIDE_LENGTH = 0x7FFF;
    /// <summary>Cell time in picoseconds for a bit rate of 1 kbit/s: cells run at twice the bit rate</summary>
    const ulong PICOSECONDS_PER_KBPS_CELL = 500_000_000;

    static readonly byte[] _signature = "HXCPICFE"u8.ToArray();
}