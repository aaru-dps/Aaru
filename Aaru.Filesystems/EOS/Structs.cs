// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Structs.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Coleco Adam Elementary Operating System filesystem plugin.
//
// --[ Description ] ----------------------------------------------------------
//
//     Structures of the Coleco Adam EOS filesystem.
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
//     MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the GNU
//     Lesser General Public License for more details.
//
//     You should have received a copy of the GNU Lesser General Public
//     License along with this library; if not, see <http://www.gnu.org/licenses/>.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/


namespace Aaru.Filesystems;

public sealed partial class EOS
{
#region Nested type: DirectoryEntry

    /// <summary>A file record of the directory, 26 bytes, little endian</summary>
    struct DirectoryEntry
    {
        /// <summary>Bytes 0-11: name, the file type of user files last, ended by 03h</summary>
        public byte[] Name;
        /// <summary>Byte 12: attributes</summary>
        public EntryAttributes Attributes;
        /// <summary>Bytes 13-16: first block of the file</summary>
        public uint StartBlock;
        /// <summary>Bytes 17-18: blocks allocated to the file</summary>
        public ushort AllocatedBlocks;
        /// <summary>Bytes 19-20: blocks used, the last one partially</summary>
        public ushort UsedBlocks;
        /// <summary>Bytes 21-22: bytes used of the last block, up to 1024</summary>
        public ushort LastCount;
        /// <summary>Byte 23: year of creation</summary>
        public byte Year;
        /// <summary>Byte 24: month of creation</summary>
        public byte Month;
        /// <summary>Byte 25: day of creation</summary>
        public byte Day;
    }

#endregion

#region Nested type: VolumeRecord

    /// <summary>The volume record, first 26 bytes of the directory, little endian</summary>
    struct VolumeRecord
    {
        /// <summary>Bytes 0-11: volume name, ended by 03h</summary>
        public byte[] Name;
        /// <summary>Byte 12: directory size in blocks (bits 0-6), delete protected volume (bit 7)</summary>
        public byte DirectorySize;
        /// <summary>Bytes 13-16: <see cref="EOS.DIRECTORY_CHECK" /></summary>
        public uint DirectoryCheck;
        /// <summary>Bytes 17-20: blocks in the volume</summary>
        public uint VolumeSize;
        /// <summary>Bytes 21-22: reserved</summary>
        public ushort Reserved;
        /// <summary>Byte 23: year of creation</summary>
        public byte Year;
        /// <summary>Byte 24: month of creation</summary>
        public byte Month;
        /// <summary>Byte 25: day of creation</summary>
        public byte Day;
    }

#endregion
}