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
//     Manages SPS Interchangeable Preservation Format (IPF) images.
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
public sealed partial class IPF
{
    /// <summary>Bytes of a block descriptor</summary>
    const int BLOCK_DESCRIPTOR_SIZE = 32;
    /// <summary>Bytes of the record of an INFO chunk</summary>
    const int INFO_RECORD_SIZE = 84;
    /// <summary>Bytes of the record of an IMGE chunk</summary>
    const int IMGE_RECORD_SIZE = 68;
    /// <summary>Offset of the data key in the record of an IMGE chunk</summary>
    const int IMGE_KEY_OFFSET = 52;
    /// <summary>INFO encoder of the original CAPS encoder</summary>
    const uint ENCODER_CAPS = 1;
    /// <summary>INFO encoder of the SPS encoder</summary>
    const uint ENCODER_SPS = 2;
    /// <summary>The only encoder revision there is</summary>
    const uint ENCODER_REVISION = 1;
    /// <summary>Signal type of 2 µs cells</summary>
    const uint SIGNAL_2US = 1;
    /// <summary>Nominal cell of the 2 µs signal type, in picoseconds</summary>
    const ulong NOMINAL_CELL_TIME = 2_000_000;
    /// <summary>Density map value of the nominal cell</summary>
    const int NOMINAL_DENSITY = 1000;
    /// <summary>Gaps shorter than this many cells count as none</summary>
    const uint MINIMUM_GAP = 8;
    /// <summary>IMGE track flag of tracks with weak bits</summary>
    const uint TRACK_FLAG_WEAK = 0x01;
}