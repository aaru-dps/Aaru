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
//     Contains structures for XPACK compressed diskette images.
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

namespace Aaru.Images;

public sealed partial class Xpack
{
#region Nested type: BlockHeader

    /// <summary>Header of each block</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    readonly struct BlockHeader
    {
        /// <summary>Size of the block in the file</summary>
        public readonly ushort compressedLength;
        /// <summary>Size of the block once decompressed, the same as the compressed one if stored, 0 at the end</summary>
        public readonly ushort uncompressedLength;
        /// <summary>16-bit sum of the bytes of the block in the file, not checked in the terminating block</summary>
        public readonly ushort checksum;
    }

#endregion

#region Nested type: Header

    /// <summary>File header</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    readonly struct Header
    {
        /// <summary>Magic, <see cref="MAGIC" /></summary>
        public readonly ushort magic;
        /// <summary>File type, <see cref="DISKETTE_IMAGE" /></summary>
        public readonly byte type;
        /// <summary>Always 4, not checked by XPACK</summary>
        public readonly byte unknown;
        /// <summary>Total sectors in the diskette</summary>
        public readonly ushort sectors;
    }

#endregion
}