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
//     Contains structures for Applesauce WOZ and MOOF bitstream images.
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

using Aaru.CommonTypes.Structs;

namespace Aaru.Images;

public abstract partial class ApplesauceBitstreamImage
{
#region Nested type: Track

    /// <summary>A bitstream held in memory, cells most significant bit first</summary>
    struct Track
    {
        /// <summary>Description of the bitstream, at its home position</summary>
        public BitstreamInfo Info;
        /// <summary>The cells</summary>
        public byte[] Bits;
        /// <summary>Whether the first cell is at the index</summary>
        public bool Indexed;
        /// <summary>How the bitstream was made: where it came from and what the image said about it</summary>
        public string Provenance;
    }

#endregion

#region Nested type: StoredFlux

    /// <summary>A flux track held in memory: one revolution, looped</summary>
    struct StoredFlux
    {
        /// <summary>Flux transitions, a tick of 125 ns each, 255 adding to the next byte</summary>
        public byte[] Data;
        /// <summary>Quarter tracks or sides the track was mapped to in the image it was read from, or null</summary>
        public int[] Positions;
    }

#endregion

#region Nested type: InfoChunk

    /// <summary>What the INFO chunk says, the fields of both formats</summary>
    struct InfoChunk
    {
        public byte   Version;
        public byte   DiskType;
        public bool   WriteProtected;
        public bool   Synchronized;
        public bool   Cleaned;
        public string Creator;
        public byte   Sides;
        public byte   BootSectorFormat;
        public byte   OptimalBitTiming;
        public ushort CompatibleHardware;
        public ushort RequiredRam;
        public ushort LargestTrack;
        public ushort FluxBlock;
        public ushort LargestFluxTrack;
    }

#endregion
}