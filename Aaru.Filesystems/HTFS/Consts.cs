// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Consts.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : SCO High Throughput File System plugin.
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
public sealed partial class HTFS
{
    /// <summary>Superblock identifier of HTFS with 32-bit inodes, <c>Fs32MAGIC</c></summary>
    const uint HTFS32_MAGIC = 0xA060492A;
    /// <summary>Filesystem type</summary>
    const string FS_TYPE = "HTFS";

    /// <summary>Offset in bytes of the superblock</summary>
    const uint SUPERBLOCK_OFFSET = 512;
    /// <summary>Size in bytes of the superblock</summary>
    const uint SUPERBLOCK_SIZE = 512;

    /// <summary><c>s_type</c> of volumes with 512 byte blocks</summary>
    const uint TYPE_512 = 1;
    /// <summary><c>s_type</c> of volumes with 1024 byte blocks</summary>
    const uint TYPE_1024 = 2;

    /// <summary><c>s_time</c> plus <c>s_state</c> equals this when the volume is clean</summary>
    const uint STATE_OKAY = 0x7C269D38;
    /// <summary><c>s_state</c> when the root directory is bad</summary>
    const uint STATE_BAD = 0xCB096F43;
    /// <summary><c>s_state</c> when a bad block corrupted the volume</summary>
    const uint STATE_BAD_BLOCK = 0xBADBC14B;

    /// <summary>Inode number of the root directory</summary>
    const uint ROOT_INODE = 2;
    /// <summary>Bytes in an inode</summary>
    const uint INODE_SIZE = 128;
    /// <summary>Offset in an inode of its block addresses</summary>
    const uint INODE_ADDRESSES_OFFSET = 0x14;
    /// <summary>Block addresses in an inode</summary>
    const int ADDRESSES = 13;
    /// <summary>Direct block addresses in an inode</summary>
    const int DIRECT_ADDRESSES = 10;
    /// <summary>Address of the single indirect block in an inode</summary>
    const int SINGLE_INDIRECT = 10;
    /// <summary>Address of the double indirect block in an inode</summary>
    const int DOUBLE_INDIRECT = 11;
    /// <summary>Address of the triple indirect block in an inode</summary>
    const int TRIPLE_INDIRECT = 12;

    /// <summary>Mask of the block number in a block address, the upper bits hold a pending change</summary>
    const uint ADDRESS_MASK = 0x3FFFFFFF;
    /// <summary>Shift of the pending change type in a block address</summary>
    const int ADDRESS_TYPE_SHIFT = 30;
    /// <summary>Pending change type of a block being removed, read as a hole</summary>
    const uint ADDRESS_TYPE_REMOVED = 2;
    /// <summary>Uninitialized block address, read as a hole</summary>
    const uint ADDRESS_UNINITIALIZED = 0x80000000;

    /// <summary>Symbolic links shorter than this keep their target in the block addresses of the inode</summary>
    const uint FAST_SYMLINK_SIZE = 53;

    /// <summary>Inode flag of the intent log file</summary>
    const uint INODE_FLAG_LOGFILE = 0x0001;

    /// <summary>Bytes in the fixed part of a directory entry</summary>
    const int DIRENT_HEADER_SIZE = 9;
    /// <summary>Directory entry version of an entry that is not versioned</summary>
    const ushort UNVERSIONED = 0xFFFF;
    /// <summary>Set in the mode of a directory that keeps old versions of its files, hiding them</summary>
    const ushort VERSIONING_BIT = 0x800;
    /// <summary>Maximum length of a name</summary>
    const ushort MAX_NAME_LENGTH = 255;
}