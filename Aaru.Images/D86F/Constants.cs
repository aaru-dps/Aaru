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
//     Contains constants for 86Box floppy images (86F).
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

using System.Diagnostics.CodeAnalysis;

namespace Aaru.Images;

[SuppressMessage("ReSharper", "UnusedType.Global")]
public sealed partial class D86F
{
    /// <summary>Version 2.11, the last before the whole cell count and RPM speed-up flag</summary>
    const ushort VERSION_2_11 = 0x020B;
    /// <summary>Version 2.12, the current one</summary>
    const ushort VERSION_2_12 = 0x020C;
    /// <summary>Size of the header</summary>
    const int HEADER_SIZE = 8;
    /// <summary>Entries of the track table of a double-sided disk; a single-sided one has half</summary>
    const int TABLE_ENTRIES = 512;
    /// <summary>Most words a track's cells take in 86Box</summary>
    const int MAX_WORDS = 53048;
    /// <summary>Most extra cells a track adds to, or takes from, its nominal length</summary>
    const int MAX_EXTRA_CELLS = 32768;
    /// <summary>Variable bit rate: the track has a table of clock changes after its cells</summary>
    const int RATE_VARIABLE = 7;
    /// <summary>Most clock changes 86Box reads from a track</summary>
    const int MAX_CLOCK_EVENTS = 4096;
    /// <summary>Clock multipliers are 16.16 fixed point</summary>
    const double CLOCK_ONE = 65536.0;
    /// <summary>Picoseconds in a second</summary>
    const double PICOSECONDS_PER_SECOND = 1e12;
    /// <summary>Tracks of a disk written as a 48 tpi one, each twice</summary>
    const int MAX_THICK_TRACKS = 43;

    /// <summary>"86BF"</summary>
    static readonly byte[] _signature = "86BF"u8.ToArray();
}