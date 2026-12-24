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
//     Contains structures for 86Box floppy images (86F).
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
public sealed partial class D86F
{
#region Nested type: Header

    /// <summary>File header, little-endian</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct Header
    {
        /// <summary>"86BF"</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)]
        public byte[] signature;
        /// <summary>Major version in the high byte, minor in the low one</summary>
        public ushort version;
        public DiskFlags flags;
    }

#endregion

#region Nested type: Track

    /// <summary>A bitstream held in memory, cells most significant bit first</summary>
    struct Track
    {
        public BitstreamInfo Info;
        public byte[]        Bits;
        /// <summary>Surface cells: 1 for a weak cell or a hole; null if the disk has none or none is set</summary>
        public byte[] Weak;
        /// <summary>Cell of the index</summary>
        public uint Index;
        /// <summary>Cell time runs of a variable bit rate track, null if it has none</summary>
        public BitstreamCellRun[] CellTimes;
        /// <summary>How the bitstream was made, kept to write the image back as it was</summary>
        public string Provenance;
    }

#endregion

#region Nested type: Stored

    /// <summary>A side of a track as the file stores it, before 48 tpi disks are told apart</summary>
    struct Stored
    {
        /// <summary>Offset of the side in the file</summary>
        public uint               Offset;
        /// <summary>
        ///     Bytes of cells the file has room for before the next side, fewer than 86Box reads if another tool
        ///     wrote it
        /// </summary>
        public int                Room;
        public ushort             Flags;
        public int?               Extra;
        public uint               Index;
        public uint               BitLength;
        public byte[]             Bits;
        public byte[]             Surface;
        public uint               BaseRate;
        public BitstreamCellRun[] CellTimes;
    }

#endregion
}