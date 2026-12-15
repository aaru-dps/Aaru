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
//     Contains structures for bbc-fdc Raw Flux Images.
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

namespace Aaru.Images;

public sealed partial class Rfi
{
#region Nested type: Capture

    /// <summary>A track block of the image: one capture of a track, starting at an index pulse</summary>
    sealed class Capture
    {
        /// <summary>Which capture of its track it is, in the order they are in the image</summary>
        public uint CaptureIndex;
        /// <summary>Length of the block's encoded samples, in bytes</summary>
        public uint DataLength;
        /// <summary>Offset of the block's encoded samples in the image</summary>
        public long DataOffset;
        /// <summary>Times of the index pulses from the start of the capture, in samples</summary>
        public ulong[] IndexPositions;
        /// <summary>Duration of a sample, in picoseconds</summary>
        public ulong Resolution;
        /// <summary>The samples are run-length encoded</summary>
        public bool Rle;
        /// <summary>Rotation speed the block says, in revolutions per minute, 0 if it does not say</summary>
        public double Rpm;
        /// <summary>Length of the capture, in samples</summary>
        public ulong Samples;
        /// <summary>Side the block says</summary>
        public byte Side;
        /// <summary>Track the block says</summary>
        public ushort Track;
    }

#endregion
}