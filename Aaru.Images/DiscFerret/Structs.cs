// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Structs.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Contains structures for DiscFerret flux images.
//
// --[ License ] --------------------------------------------------------------
//
//     This library is free software; you can redistribute it and/or modify
//     it under the terms of the GNU Lesser General Public License as
//     published by the Free Software Foundation; either version 2.1 of the
//     License, or (at your option) any later version.
//
//     This library is distributed in the hope that it will be useful, but
//     WITHOUT ANY WARRANTY; without even the implied warranty of
//     MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU
//     Lesser General Public License for more details.
//
//     You should have received a copy of the GNU Lesser General Public
//     License along with this library; if not, see <http://www.gnu.org/licenses/>.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/

using System.Runtime.InteropServices;
using Aaru.CommonTypes.Attributes;

namespace Aaru.Images;

public sealed partial class DiscFerret
{
#region Nested type: BlockHeader

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    [SwapEndian]
    partial struct BlockHeader
    {
        public ushort cylinder;
        public ushort head;
        public ushort sector;
        public uint   length;
    }

#endregion

#region Nested type: Capture

    /// <summary>A block of the image: one capture of a track</summary>
    sealed class Capture
    {
        /// <summary>Which capture of its track it is, in the order they are in the image</summary>
        public uint CaptureIndex;
        /// <summary>Cylinder the block says</summary>
        public ushort Cylinder;
        /// <summary>Offset of the block's samples in the image</summary>
        public long DataOffset;
        /// <summary>Length of the block's samples, in bytes</summary>
        public uint DataLength;
        /// <summary>Head the block says</summary>
        public ushort Head;
        /// <summary>
        ///     Times of the index pulses from the start of the capture, in ticks: those stored and those the capture
        ///     starts and ends at
        /// </summary>
        public ulong[] IndexPositions;
        /// <summary>Times of the index pulses stored in the block, in ticks from the start of the capture</summary>
        public ulong[] StoredIndexPositions;
        /// <summary>Sector the block says, only meaningful for hard-sectored disks</summary>
        public ushort Sector;
        /// <summary>Length of the capture, in ticks</summary>
        public ulong Ticks;
    }

#endregion
}