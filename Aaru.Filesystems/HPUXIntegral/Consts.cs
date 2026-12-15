// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Consts.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : HP-UX Integral PC filesystem plugin.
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

namespace Aaru.Filesystems;

/// <inheritdoc />
public sealed partial class HPUXIntegral
{
    /// <summary>Filesystem type</summary>
    const string FS_TYPE = "hpux_integral";

    /// <summary>Bytes in a block</summary>
    const uint BLOCK_SIZE = 1024;
    /// <summary>Offset in bytes of the superblock, block 1</summary>
    const uint SUPERBLOCK_OFFSET = 1024;
    /// <summary>Size in bytes of the superblock</summary>
    const uint SUPERBLOCK_SIZE = 1024;
    /// <summary>Block where the inode list starts</summary>
    const uint FIRST_INODE_BLOCK = 2;

    /// <summary>Entries of the free block list kept in the superblock and in each block of the chain</summary>
    const uint NICFREE = 100;

    /// <summary>System V magic, at 0x3F8 of a System V superblock, never in this one</summary>
    const uint SYSV_MAGIC = 0xFD187E20;
    /// <summary>Offset of the System V magic in a superblock</summary>
    const int SYSV_MAGIC_OFFSET = 0x3F8;

    /// <summary>Inode number of the root directory</summary>
    const uint ROOT_INODE = 2;
    /// <summary>Bytes in an inode</summary>
    const uint INODE_SIZE = 64;
    /// <summary>Inodes in a block</summary>
    const uint INODES_PER_BLOCK = BLOCK_SIZE / INODE_SIZE;
    /// <summary>Offset in an inode of its block addresses</summary>
    const uint INODE_ADDRESSES_OFFSET = 0x0C;
    /// <summary>Block addresses in an inode, of 3 bytes each</summary>
    const int ADDRESSES = 13;
    /// <summary>Direct block addresses in an inode</summary>
    const int DIRECT_ADDRESSES = 10;
    /// <summary>Address of the single indirect block in an inode</summary>
    const int SINGLE_INDIRECT = 10;
    /// <summary>Block addresses in an indirect block, of 4 bytes each</summary>
    const uint ADDRESSES_PER_BLOCK = BLOCK_SIZE / 4;

    /// <summary>Bytes in a directory entry</summary>
    const int DIRENT_SIZE = 16;
    /// <summary>Maximum length of a name</summary>
    const ushort MAX_NAME_LENGTH = 14;

    /// <summary>Identifier at the start of the volume header, where LIF has 0x8000</summary>
    const ushort VOLUME_HEADER_ID = 0x3000;
    /// <summary>Bytes in a sector of the volume header and directory</summary>
    const uint LIF_SECTOR_SIZE = 256;
    /// <summary>Bytes in an entry of the volume directory</summary>
    const int LIF_ENTRY_SIZE = 32;
    /// <summary>Volume directory file type of the file system</summary>
    const ushort LIF_TYPE_HPUX = 0xE942;
    /// <summary>Volume directory file type that ends the directory</summary>
    const ushort LIF_TYPE_END = 0xFFFF;
}