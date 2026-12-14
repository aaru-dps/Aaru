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
//     Contains constants for MAME floppy images (MFI).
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
public sealed partial class MFI
{
    /// <summary>Angular units of a turn: a position is in 1/200,000,000 of a revolution</summary>
    const uint TURN = 200_000_000;
    /// <summary>Angular units of the end of the turn read before its index, a sixteenth of it</summary>
    const uint LEAD_IN = TURN / 16;
    /// <summary>Angular units of the start of the turn read again after its end, an eighth of it</summary>
    const uint OVERRUN = TURN / 8;
    /// <summary>Bits 0 to 27 of a track word: the position, delta from the previous word</summary>
    const uint TIME_MASK = 0x0FFFFFFF;
    /// <summary>Bits 28 to 31 of a track word: what happens at that position</summary>
    const int TYPE_SHIFT = 28;
    /// <summary>The top two bits of the cylinder count give the resolution: whole, half or quarter tracks</summary>
    const int RESOLUTION_SHIFT = 30;
    const uint CYLINDER_MASK = 0x3FFFFFFF;
    /// <summary>Most cylinders MAME accepts</summary>
    const uint MAX_CYLINDERS = 84;
    /// <summary>Most heads MAME accepts</summary>
    const uint MAX_HEADS = 2;
    /// <summary>Size of the header</summary>
    const int HEADER_SIZE = 32;
    /// <summary>Size of an entry of the track table</summary>
    const int ENTRY_SIZE = 16;
    /// <summary>Picoseconds of a turn at 1 rpm: a minute</summary>
    const ulong PICOSECONDS_PER_MINUTE = 60_000_000_000_000;

    /// <summary>"MAMEFLOPPYIMAGE" and its NUL, the current signature, tracks of flux reversals</summary>
    static readonly byte[] _signature = "MAMEFLOPPYIMAGE\0"u8.ToArray();

    /// <summary>"MESSFLOPPYIMAGE" and its NUL, the old signature, tracks of cell levels</summary>
    static readonly byte[] _oldSignature = "MESSFLOPPYIMAGE\0"u8.ToArray();
}