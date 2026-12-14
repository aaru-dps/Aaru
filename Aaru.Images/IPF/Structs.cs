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
using System.Runtime.InteropServices;
using Aaru.CommonTypes.Attributes;
using Aaru.CommonTypes.Structs;

namespace Aaru.Images;

[SuppressMessage("ReSharper", "UnusedType.Global")]
[SuppressMessage("ReSharper", "NotAccessedField.Local")]
public sealed partial class IPF
{
#region Nested type: BlockDescriptor

    /// <summary>Describes a block of a track, usually a sector: its data area and the gap after it</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    [SwapEndian]
    partial struct BlockDescriptor
    {
        /// <summary>Cells of the data area</summary>
        public uint dataCells;
        /// <summary>Cells of the gap after the block</summary>
        public uint gapCells;
        /// <summary>CAPS encoder: bytes of the data area, rounded up. SPS encoder: offset of the gap streams</summary>
        public uint gapOffset;
        /// <summary>CAPS encoder: bytes of the gap, rounded up. SPS encoder: cell type, 1 for 2 µs</summary>
        public uint cellType;
        public BlockEncoder encoder;
        /// <summary>SPS encoder only, 0 for CAPS</summary>
        public BlockFlags flags;
        /// <summary>Gap byte (low 8 bits) of blocks without gap streams</summary>
        public uint gapValue;
        /// <summary>Offset of the data stream</summary>
        public uint dataOffset;
    }

#endregion

#region Nested type: ImageRecord

    /// <summary>Record of an IMGE chunk: one track</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    [SwapEndian]
    partial struct ImageRecord
    {
        public uint        cylinder;
        public uint        head;
        public DensityType density;
        /// <summary>1 for 2 µs cells</summary>
        public uint signalType;
        /// <summary>Bytes of the track, the blocks rounded up one by one</summary>
        public uint trackBytes;
        /// <summary>Start bit divided by 8</summary>
        public uint startByte;
        /// <summary>Cell, from the index, where the first block starts</summary>
        public uint startBit;
        /// <summary>Data cells of all the blocks</summary>
        public uint dataBits;
        /// <summary>Gap cells of all the blocks</summary>
        public uint gapBits;
        /// <summary>Data and gap cells</summary>
        public uint trackBits;
        public uint blockCount;
        /// <summary>Must be 0</summary>
        public uint encoderProcess;
        public uint trackFlags;
        /// <summary>Key of the DATA chunk of the track</summary>
        public uint dataKey;
        public uint reserved1;
        public uint reserved2;
        public uint reserved3;
    }

#endregion

#region Nested type: InfoRecord

    /// <summary>Record of the INFO chunk: what the image is</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    [SwapEndian]
    partial struct InfoRecord
    {
        /// <summary>1 for floppy disks</summary>
        public uint mediaType;
        /// <summary>1 for the CAPS encoder, 2 for the SPS encoder</summary>
        public uint encoderType;
        public uint encoderRevision;
        /// <summary>Release number of the SPS database</summary>
        public uint release;
        public uint releaseRevision;
        /// <summary>CRC-32 of the CT RAW file the image was made from, 0 if none</summary>
        public uint origin;
        public uint minCylinder;
        public uint maxCylinder;
        public uint minHead;
        public uint maxHead;
        /// <summary>Decimal yyyymmdd</summary>
        public uint creationDate;
        /// <summary>Decimal hhmmssmmm</summary>
        public uint     creationTime;
        public Platform platform1;
        public Platform platform2;
        public Platform platform3;
        public Platform platform4;
        /// <summary>Number of the disk in a release of several</summary>
        public uint diskNumber;
        /// <summary>Who made the image</summary>
        public uint creatorId;
        public uint reserved1;
        public uint reserved2;
        public uint reserved3;
    }

#endregion

#region Nested type: Track

    /// <summary>A generated track</summary>
    struct Track
    {
        public BitstreamInfo Info;
        /// <summary>Cells, most significant bit first, the index at cell 0</summary>
        public byte[] Bits;
        /// <summary>Weak mask, null if the track has no weak cells</summary>
        public byte[] Weak;
        /// <summary>Cell time runs, null if the cells are all nominal</summary>
        public BitstreamCellRun[] Runs;
        public string Provenance;
    }

#endregion

#region Nested type: GapSample

    /// <summary>A sample element of a gap stream, with the length element before it if any</summary>
    struct GapSample
    {
        /// <summary>Data bits the sample fills, -1 if it has no length element</summary>
        public long LengthBits;
        /// <summary>Data bits of the pattern</summary>
        public int PatternBits;
        /// <summary>The pattern, left-aligned</summary>
        public byte[] Pattern;
    }

#endregion
}