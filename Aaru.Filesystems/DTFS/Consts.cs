// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Consts.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : SCO DeskTop File System plugin.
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
public sealed partial class DTFS
{
    /// <summary>Superblock identifier</summary>
    const uint DTFS_MAGIC = 0xA071490A;
    /// <summary>Oldest superblock version</summary>
    const uint DTFS_VERSION_MIN = 1;
    /// <summary>Newest superblock version</summary>
    const uint DTFS_VERSION_MAX = 4;
    /// <summary>Filesystem type</summary>
    const string FS_TYPE = "DTFS";

    /// <summary>Block size, the filesystem always uses 512 byte blocks</summary>
    const int BLOCK_SIZE = 512;
    /// <summary>Block that holds the superblock</summary>
    const uint SUPERBLOCK_BLOCK = 1;
    /// <summary>Bytes of the superblock covered by its checksum</summary>
    const int SUPERBLOCK_CHECKSUM_LENGTH = 0x1FC;
    /// <summary>Data is mapped in pages of this size, and the compressor works on one page at a time</summary>
    const int PAGE_SIZE = 4096;
    /// <summary>Dnode number of the root directory, whose dnode is at <c>s_rootdtbn</c></summary>
    const uint ROOT_DTNO = 2;

    /// <summary>Bytes in a B-tree node or leaf; each tree block holds two copies of it</summary>
    const int TREE_NODE_SIZE = 256;
    /// <summary>Offset of the entries in a tree node or leaf</summary>
    const int TREE_ENTRIES_OFFSET = 0x20;
    /// <summary>Offset of the entry count in a tree node or leaf</summary>
    const int TREE_COUNT_OFFSET = 0x10;
    /// <summary>Elements in a tree node</summary>
    const int NODE_ELEMENTS = 28;
    /// <summary>Block descriptors in a tree leaf</summary>
    const int LEAF_DESCRIPTORS = 14;
    /// <summary>Elements in the tree root kept in a dnode</summary>
    const int ROOT_NODE_ELEMENTS = 24;
    /// <summary>Block descriptors in the tree root kept in a dnode</summary>
    const int ROOT_LEAF_DESCRIPTORS = 12;
    /// <summary>Maximum tree depth</summary>
    const int MAX_LEVELS = 8;
    /// <summary>Bytes in a tree node element</summary>
    const int ELEMENT_SIZE = 8;
    /// <summary>Bytes in a block descriptor</summary>
    const int DESCRIPTOR_SIZE = 16;
    /// <summary>Mask of the entry count in the dnode, the upper bits hold a pending operation</summary>
    const byte DNODE_END_MASK = 0x3F;

    /// <summary>Block descriptor flag: left over from an older version of the file, readers skip it</summary>
    const byte DESCRIPTOR_LEFTOVER = 0x08;

    /// <summary>Symbolic links up to this length keep their target in the dnode</summary>
    const int INLINE_SYMLINK_SIZE = 192;
    /// <summary>Offset in the dnode of the tree root, or of the target of a short symbolic link</summary>
    const int DNODE_DATA_OFFSET = 0x40;
    /// <summary>Offset in the dnode of the device number of a special file</summary>
    const int DNODE_RDEV_OFFSET = 0x48;

    /// <summary>Bytes in the fixed part of a directory entry</summary>
    const int DIRENT_HEADER_SIZE = 9;
    /// <summary>Directory entry version of an entry that is not versioned</summary>
    const ushort UNVERSIONED = 0xFFFF;
    /// <summary>Set in the mode of a directory that keeps old versions of its files, hiding them</summary>
    const uint VERSIONING_BIT = 0x800;
    /// <summary>Maximum length of a name</summary>
    const ushort MAX_NAME_LENGTH = 255;

    /// <summary>First free code of the LZW compressor, codes below are literal bytes</summary>
    const int LZW_FIRST_CODE = 0x101;
    /// <summary>The LZW compressor stops adding codes at this one</summary>
    const int LZW_MAX_CODES = 0x2000;
    /// <summary>Initial LZW code width</summary>
    const int LZW_INITIAL_BITS = 9;
    /// <summary>Maximum LZW code width</summary>
    const int LZW_MAX_BITS = 13;
}