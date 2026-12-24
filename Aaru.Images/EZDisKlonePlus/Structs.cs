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
//     Contains structures for EZ-DisKlone Plus floppy disk files.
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

public sealed partial class EzDisKlonePlus
{
#region Nested type: DiskType

    /// <summary>Geometry of a disk type</summary>
    /// <param name="Cylinders">Cylinders of the diskette</param>
    /// <param name="Heads">Heads of the diskette</param>
    /// <param name="SectorsPerTrack">Sectors in each track</param>
    readonly record struct DiskType(ushort Cylinders, byte Heads, ushort SectorsPerTrack);

#endregion

#region Nested type: Header

    /// <summary>File header</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    readonly struct Header
    {
        /// <summary>Magic, <see cref="MAGIC" /></summary>
        public readonly uint magic;
        /// <summary>Always 0, the disk type is written as a single byte</summary>
        public readonly byte reserved;
        /// <summary>Disk type, index in <see cref="_diskTypes" /></summary>
        public readonly byte diskType;
        /// <summary>Description the user gave, NUL-terminated</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 73)]
        public readonly byte[] description;
        /// <summary>Version of the format, <see cref="FORMAT_VERSION" /></summary>
        public readonly byte version;
        /// <summary>Cylinders stored in the file, from the first one</summary>
        public readonly byte cylinders;
        /// <summary>Always 0</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 45)]
        public readonly byte[] reserved2;
        /// <summary>High byte of the CRC-16 of the first 126 bytes of the header</summary>
        public readonly byte checksumHigh;
        /// <summary>Low 3 bits of the CRC-16 of the first 126 bytes of the header</summary>
        public readonly byte checksumLow;
    }

#endregion

#region Nested type: TrackHeader

    /// <summary>Header of each track</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    readonly struct TrackHeader
    {
        /// <summary>How the track is stored</summary>
        public readonly TrackStorage storage;
        /// <summary>CRC-16 of the bytes of the track in the file, compressed if it is</summary>
        public readonly ushort crc;
        /// <summary>Bytes of the track in the file</summary>
        public readonly ushort length;
    }

#endregion
}