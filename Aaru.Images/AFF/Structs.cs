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
//     Contains structures for Advanced Forensic Format (AFF) images.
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

public sealed partial class Aff
{
    /// <summary>Where a segment's data is</summary>
    readonly struct Segment
    {
        /// <summary>Index of the AFF file holding the segment</summary>
        public readonly int File;
        /// <summary>Offset of the segment data in the file</summary>
        public readonly long DataOffset;
        /// <summary>Length of the segment data</summary>
        public readonly uint DataLength;
        /// <summary>Segment argument, holds flags for pages and the value for some metadata</summary>
        public readonly uint Argument;

        public Segment(int file, long dataOffset, uint dataLength, uint argument)
        {
            File       = file;
            DataOffset = dataOffset;
            DataLength = dataLength;
            Argument   = argument;
        }
    }
}