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
//     Contains structures for HxC Floppy Emulator (HFE) images.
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
using Aaru.CommonTypes.Structs;

namespace Aaru.Images;

[SuppressMessage("ReSharper", "UnusedType.Global")]
public sealed partial class HFE
{
#region Nested type: Header

    /// <summary>File header, at the start of the first block. The rest of that block is 0xFF.</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct Header
    {
        /// <summary>"HXCPICFE", or "HXCHFEV3" for version 3</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)]
        public byte[] signature;
        /// <summary>0 for versions 1 and 3, 1 for version 2</summary>
        public byte formatRevision;
        public byte numberOfTracks;
        public byte numberOfSides;
        public HfeEncoding trackEncoding;
        /// <summary>Bit rate in kbit/s; cells are recorded at twice this rate</summary>
        public ushort bitRate;
        /// <summary>Rotation speed, 0 if not given</summary>
        public ushort rpm;
        public HfeInterfaceMode interfaceMode;
        /// <summary>Unused; HxC writes 1</summary>
        public byte writeProtected;
        /// <summary>Block of the track list</summary>
        public ushort trackListOffset;
        /// <summary>0 if the disk is write protected</summary>
        public byte writeAllowed;
        /// <summary>0xFF for single step, 0 for double step</summary>
        public byte singleStep;
        /// <summary>0 if side 0 of track 0 uses <see cref="track0Side0Encoding" /></summary>
        public byte track0Side0AltEncoding;
        public HfeEncoding track0Side0Encoding;
        /// <summary>0 if side 1 of track 0 uses <see cref="track0Side1Encoding" /></summary>
        public byte track0Side1AltEncoding;
        public HfeEncoding track0Side1Encoding;
    }

#endregion

#region Nested type: TrackEntry

    /// <summary>Entry of the track list</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct TrackEntry
    {
        /// <summary>First block of the track</summary>
        public ushort offset;
        /// <summary>Bytes of the track, both sides together</summary>
        public ushort length;
    }

#endregion

#region Nested type: Track

    /// <summary>A bitstream held in memory, cells most significant bit first</summary>
    struct Track
    {
        public BitstreamInfo Info;
        public byte[]        Bits;
        /// <summary>Weak mask, one bit per cell, <c>null</c> if the track has no weak cells</summary>
        public byte[] Weak;
        /// <summary>Cells at which index pulses fall, <c>null</c> for one at the first cell</summary>
        public uint[] Index;
        /// <summary>Cell time runs, <c>null</c> if the cell time does not change along the track</summary>
        public BitstreamCellRun[] Runs;
        /// <summary>How the bitstream was made, kept to restore the header of an image it was imported from</summary>
        public string Provenance;
    }

#endregion
}