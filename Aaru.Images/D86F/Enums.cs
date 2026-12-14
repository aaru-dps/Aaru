// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Enums.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disc image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Contains enumerations for 86Box floppy images (86F).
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
using System.Diagnostics.CodeAnalysis;

namespace Aaru.Images;

[SuppressMessage("ReSharper", "UnusedType.Global")]
public sealed partial class D86F
{
#region Nested type: DiskFlags

    /// <summary>Flags of the disk, in the header</summary>
    [Flags]
    enum DiskFlags : ushort
    {
        None = 0,
        /// <summary>
        ///     Each track has surface cells after its cells: 1 for a weak cell (cell 1) or a hole (cell 0)
        /// </summary>
        SurfaceData = 0x0001,
        /// <summary>
        ///     Bits 1 and 2: the hole, 0 double density, 1 high density, 2 extra density, 3 extra density at 2 Mbps
        /// </summary>
        HoleMask = 0x0006,
        /// <summary>Two sides</summary>
        TwoSides = 0x0008,
        /// <summary>Write protected</summary>
        WriteProtect = 0x0010,
        /// <summary>
        ///     Bits 5 and 6: the rotation is 0%, 1%, 1.5% or 2% slower (or faster, with <see cref="SpeedUp" />)
        /// </summary>
        RpmMask = 0x0060,
        /// <summary>
        ///     Each track gives a count of cells, added to its nominal length or, with <see cref="SpeedUp" /> and no
        ///     RPM change, its whole length
        /// </summary>
        ExtraBitCells = 0x0080,
        /// <summary>Zoned disk (Apple, Commodore), which 86Box does not load</summary>
        Zoned = 0x0100,
        /// <summary>Bits 9 and 10: the zones</summary>
        ZoneMask = 0x0600,
        /// <summary>Cells and surface cells stored as little-endian words, each pair of bytes swapped</summary>
        ReverseEndianness = 0x0800,
        /// <summary>
        ///     Version 2.12: the RPM change is a speed-up; with no RPM change, the cell count is the whole track
        /// </summary>
        SpeedUp = 0x1000,
        /// <summary>Tracks take whole bytes rather than whole words</summary>
        ByteArray = 0x2000
    }

#endregion

#region Nested type: TrackEncoding

    /// <summary>Encoding of a track, bits 3 and 4 of its flags</summary>
    enum TrackEncoding : byte
    {
        Fm   = 0,
        Mfm  = 1,
        M2fm = 2,
        Gcr  = 3
    }

#endregion
}