// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Structs.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disc image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Contains structures for MAME floppy images (MFI).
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
using System.Runtime.InteropServices;

namespace Aaru.Images;

[SuppressMessage("ReSharper", "UnusedType.Global")]
public sealed partial class MFI
{
#region Nested type: Header

    /// <summary>File header; every number is 32-bit little-endian</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct Header
    {
        /// <summary>"MAMEFLOPPYIMAGE" or "MESSFLOPPYIMAGE", NUL terminated</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)]
        public byte[] signature;
        /// <summary>Cylinders; the top two bits are the resolution (0 whole, 1 half, 2 quarter tracks)</summary>
        public uint cylinders;
        public uint heads;
        public FormFactor formFactor;
        /// <summary>Variant: density, sides and sectoring, four ASCII characters ("DSDD", "SD10"…)</summary>
        public uint variant;
    }

#endregion

#region Nested type: Entry

    /// <summary>Entry of the track table, one per cylinder step and head, heads inside cylinders</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct Entry
    {
        /// <summary>Offset of the compressed track from the start of the file</summary>
        public uint offset;
        /// <summary>Bytes of the compressed track, 0 for an unformatted track</summary>
        public uint compressedSize;
        /// <summary>Bytes of the track uncompressed, 0 for an unformatted track</summary>
        public uint uncompressedSize;
        /// <summary>Angular position where a write of the track starts, from the index</summary>
        public uint writeSplice;
    }

#endregion

#region Nested type: Track

    /// <summary>A track: the angular positions of its flux reversals, increasing, from the index</summary>
    struct Track
    {
        public uint[] Positions;
        /// <summary>Holes besides the index of a hard-sectored track, 0 if soft-sectored</summary>
        public uint Sectors;
        /// <summary>Picoseconds a tick lasts, from the rotation speed</summary>
        public ulong Resolution;
    }

#endregion
}