// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Structs.cs
// Author(s)      : Ricardo Escobar <348416+REscobar@users.noreply.github.com>
//
// Component      : Disc image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Contains structures for Cso and Zso compressed disc images.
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

public partial class Cso
{
#region Nested type: CsoHeader

    /// <summary>
    /// Cso/Zso file header, 24 bytes, all fields little-endian
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct CsoHeader
    {
        /// <summary>Offset 0x00, "CISO" (0x4F534943 LE) or "ZISO" (0x4F53495A LE)</summary>
        public uint Magic;

        /// <summary>Offset 0x04, this header size, always 24 (0x18)</summary>
        public uint HeaderSize;

        /// <summary>Offset 0x08, uncompressed disc size in bytes</summary>
        public ulong TotalBytes;

        /// <summary>Offset 0x16, size of each uncompressed block, must be a factor of
        /// <see cref="ISO_LOGICAL_SECTOR_SIZE"/> (2048)</summary>
        public uint BlockSize;

        /// <summary>Offset 0x20, format version, must be 1</summary>
        public byte Version;

        /// <summary>Offset 0x21, compressed block address shift</summary>
        public byte Align;

        /// <summary>Offset 0x22, reserved</summary>
        public ushort Reserved;
    }
#endregion
}