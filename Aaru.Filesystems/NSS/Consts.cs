// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Consts.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Novell Storage Services plugin.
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
public sealed partial class NSS
{
    /// <summary>Filesystem type</summary>
    const string FS_TYPE = "nss";

    /// <summary>Signature of a Media Manager partition stamp, after its first byte</summary>
    const string STAMP_SIGNATURE       = "Nw_PaRtItIoN";
    /// <summary>Media Manager partition type of an NSS partition, in the low byte of the stamp type</summary>
    const byte   STAMP_TYPE_NSS        = 0x69;
    /// <summary>Sectors of the private area of a Media Manager partition, the pool data area follows it</summary>
    const uint   STAMP_PRIVATE_SECTORS = 0x20;
    /// <summary>Sector of the private area that holds the ZLSS configuration information</summary>
    const uint   CONFIG_INFO_SECTOR    = 0x1D;
    /// <summary>Size of the sectors that Media Manager counts in</summary>
    const int    MM_SECTOR_SIZE        = 512;
    /// <summary>Most partition stamps followed in a chain</summary>
    const int    MAX_STAMPS            = 64;

    /// <summary>"HOTFIX00", signature of the hotfix sector of NetWare 6.0 NSS partitions</summary>
    const ulong HOTFIX_SIGNATURE = 0x3030584946544F48;
    /// <summary>"MIRROR00", signature of the mirror sector that follows the hotfix sector</summary>
    const ulong MIRROR_SIGNATURE = 0x3030524F5252494D;
    /// <summary>Offset of the sectors before the data area in the hotfix sector</summary>
    const int HOTFIX_SIZE_OFFSET = 0x18;

    /// <summary>Signature of the ZLSS configuration information</summary>
    const string CONFIG_INFO_SIGNATURE = "ZLSS_CONFIG_INFO";
    /// <summary>Second signature of the ZLSS configuration information, "SICZ"</summary>
    const uint   CONFIG_INFO_MAGIC     = 0x5A434953;

    /// <summary>Size of a pool block, the only one ZLSS uses</summary>
    const int BLOCK_SIZE  = 4096;
    /// <summary>Shift of <see cref="BLOCK_SIZE" /></summary>
    const int BLOCK_SHIFT = 12;

    /// <summary>Pool block of the superblock header of the first superblock group</summary>
    const ulong  SUPERBLOCK_BLOCK            = 1;
    /// <summary>Offset of the superblock header and of the checkpoint in their superblock group</summary>
    const ulong  SUPERBLOCK_OFFSET           = 1;
    /// <summary>Offset of the checkpoint in its superblock group</summary>
    const ulong  CHECKPOINT_OFFSET           = 2;
    /// <summary>Superblock groups</summary>
    const int    SUPERBLOCK_GROUPS           = 4;
    /// <summary>Superblock header signature, "SPB5"</summary>
    const uint   SUPERBLOCK_MAGIC            = 0x35425053;
    /// <summary>Superblock header signature of pools with 64-bit block numbers, "SB64"</summary>
    const uint SUPERBLOCK64_MAGIC = 0x34364253;
    /// <summary>Only major version of the superblock header of pools with 64-bit block numbers</summary>
    const ushort SUPERBLOCK64_VERSION = 4;
    /// <summary>Only major version of the superblock header</summary>
    const ushort SUPERBLOCK_VERSION          = 3;
    /// <summary>Checkpoint signature, "CKP7"</summary>
    const uint   CHECKPOINT_MAGIC            = 0x37504B43;
    /// <summary>Only major version of the checkpoint</summary>
    const ushort CHECKPOINT_VERSION          = 8;
    /// <summary>Bit of the checkpoint state set by the checkpoint written when the pool is deactivated</summary>
    const uint   CHECKPOINT_STATE_DEACTIVATE = 0x4000;
    /// <summary>Offset of the packed transaction log beast in the checkpoint</summary>
    const int    CHECKPOINT_PACKED_DATA      = 0x78;
    /// <summary>Signature of the transaction log information, "ZLOG"</summary>
    const uint   ZLOG_MAGIC                  = 0x474F4C5A;
    /// <summary>Offset of the log sequence number of the end of the log in the transaction log information</summary>
    const int    ZLOG_ACTIVE_LSN             = 0x18;
    /// <summary>Offset of the log sequence number of the oldest record needed in the transaction log information</summary>
    const int    ZLOG_HOME_LSN               = 0x20;

    /// <summary>Logged pool data block signature, "ZPLo"</summary>
    const uint LOGGED_POOL_DATA_MAGIC = 0x6F4C505A;
    /// <summary>Offset of the blocks in use in the logged pool data block</summary>
    const int  LOGGED_POOL_IN_USE     = 0x108;

    /// <summary>Volume data block signature, "ZVol"</summary>
    const uint VOLUME_DATA_MAGIC           = 0x6C6F565A;
    /// <summary>Logged volume data block signature, "ZVLo"</summary>
    const uint LOGGED_VOLUME_DATA_MAGIC    = 0x6F4C565A;
    /// <summary>Bytes of the volume data block covered by its checksum</summary>
    const int  VOLUME_DATA_CHECKSUM_LENGTH = 0x180;
    /// <summary>Offset of the volume name in the volume data block</summary>
    const int  VOLUME_DATA_NAME_OFFSET     = 0x180;
    /// <summary>Volume locator signature, "ZVL "</summary>
    const uint VOLUME_LOCATOR_MAGIC        = 0x204C565A;
    /// <summary>Enabled attribute of encrypted volumes</summary>
    const ulong VOLUME_ENCRYPTED = 0x80000000;
    /// <summary>State of a volume locator of a live volume</summary>
    const uint VOLUME_STATE_CREATED = 2;
    /// <summary>Size of a name of a pool or volume, UTF-16</summary>
    const int  VOLUME_NAME_SIZE            = 128;

    /// <summary>Beast tree leaf signature, "LEAF"</summary>
    const uint   LEAF_MAGIC        = 0x4641454C;
    /// <summary>Beast tree leaf signature in pools with 64-bit block numbers, "BtqZ"</summary>
    const uint LEAF64_MAGIC = 0x5A717442;
    /// <summary>Beast tree branch signature, "BRCH"</summary>
    const uint   BRANCH_MAGIC      = 0x48435242;
    /// <summary>Name tree node signature, "DirH"</summary>
    const uint   NAME_TREE_MAGIC   = 0x48726944;
    /// <summary>File map tree root signature, "PAMR"</summary>
    const uint   FMAP_ROOT_MAGIC   = 0x524D4150;
    /// <summary>File map tree branch signature, "PAMB"</summary>
    const uint   FMAP_BRANCH_MAGIC = 0x424D4150;
    /// <summary>File map tree leaf signature, "PAML"</summary>
    const uint   FMAP_LEAF_MAGIC   = 0x4C4D4150;
    /// <summary>Signature of a packed beast, "ND"</summary>
    const ushort BEAST_MAGIC       = 0x444E;

    /// <summary>Offset of the next leaf in a beast tree leaf, or of the next leaf in a name tree leaf</summary>
    const int  NODE_NEXT_LEAF       = 0x20;
    /// <summary>Offset of the records of a beast tree leaf</summary>
    const int  LEAF_RECORDS         = 0x28;
    /// <summary>Offset of the last word of the record offsets of a beast tree leaf, which grow down</summary>
    const int  LEAF_OFFSETS         = 0xFFE;
    /// <summary>Offset of the entries of a beast tree branch</summary>
    const int  BRANCH_ENTRIES       = 0x20;
    /// <summary>Size of an entry of a beast tree branch</summary>
    const int  BRANCH_ENTRY_SIZE    = 12;
    /// <summary>Offset of the leftmost child of a name tree branch</summary>
    const int  NAME_BRANCH_LEFTMOST = 0x24;
    /// <summary>Offset of the records of a beast tree leaf in pools with 64-bit block numbers</summary>
    const int LEAF64_RECORDS = 0x2C;
    /// <summary>Size of an entry of a beast tree branch in pools with 64-bit block numbers</summary>
    const int BRANCH64_ENTRY_SIZE = 16;
    /// <summary>Offset of the leftmost child of a name tree branch in pools with 64-bit block numbers</summary>
    const int NAME64_BRANCH_LEFTMOST = 0x28;
    /// <summary>Offset the record offsets of a name tree node are relative to in pools with 64-bit block numbers</summary>
    const int NAME64_RECORDS = 0x38;
    /// <summary>Offset of the start block of the first entry of a file map tree node in pools with 64-bit block numbers</summary>
    const int FMAP64_NODE_START = 0x20;
    /// <summary>Offset of the entries of a file map tree node in pools with 64-bit block numbers</summary>
    const int FMAP64_NODE_ENTRIES = 0x30;
    /// <summary>Size of the packed root of beast layouts 2 and 3 in pools with 64-bit block numbers</summary>
    const int PACKED_ROOT64_SIZE = 0x54;
    /// <summary>Size of the packed root of beast layout 1 in pools with 64-bit block numbers</summary>
    const int PACKED_ROOT64_V1_SIZE = 0x44;
    /// <summary>Offset the record offsets of a name tree node are relative to</summary>
    const int  NAME_RECORDS         = 0x30;
    /// <summary>Offset of the start block of the first entry of a file map tree node</summary>
    const int  FMAP_NODE_START      = 0x24;
    /// <summary>Offset of the entries of a file map tree node</summary>
    const int  FMAP_NODE_ENTRIES    = 0x2C;
    /// <summary>Most levels followed in a tree</summary>
    const int  MAX_TREE_DEPTH       = 16;
    /// <summary>Block number meaning no block</summary>
    const uint NO_BLOCK32 = 0x80000000;
    /// <summary>Block number meaning no block in pools with 64-bit block numbers</summary>
    const ulong NO_BLOCK64 = 0x8000000000000000;
    /// <summary>Block number meaning no block, as the driver keeps it for both kinds of pools</summary>
    const ulong NO_BLOCK = ulong.MaxValue;

    /// <summary>Size of the packed root of beast layouts 2 and 3</summary>
    const int PACKED_ROOT_SIZE      = 0x48;
    /// <summary>Size of the packed root of beast layout 1</summary>
    const int PACKED_ROOT_V1_SIZE   = 0x38;
    /// <summary>Size of the named part of a beast of layouts 1 and 2</summary>
    const int NAMED_SIZE            = 0x14;
    /// <summary>Size of the named part of a beast of layout 3</summary>
    const int NAMED_V3_SIZE         = 0x1C;
    /// <summary>Size of a parent entry of a beast</summary>
    const int PARENT_ENTRY_SIZE     = 0x14;
    /// <summary>Size of the deletion information that follows the parent entry of a deleted beast</summary>
    const int DELETED_ENTRY_SIZE    = 0x14;
    /// <summary>Size of the deletion information that follows the parent entry of a deleted beast of layout 1</summary>
    const int DELETED_ENTRY_V1_SIZE = 8;
    /// <summary>Size of the header of the authorization information of a beast</summary>
    const int AUTH_INFO_SIZE        = 0x2C;
    /// <summary>Authorization model of volumes with UNIX permissions instead of trustees</summary>
    const uint AUTH_MODEL_UNIX = 22;
    /// <summary>Size of the authorization information of a beast in volumes with the UNIX authorization model</summary>
    const int UNIX_AUTH_INFO_SIZE = 0x38;
    /// <summary>Size of a trustee or visibility entry</summary>
    const int AUTH_ENTRY_SIZE       = 0x14;
    /// <summary>Size of a trustee or visibility entry of beast layout 1</summary>
    const int AUTH_ENTRY_V1_SIZE    = 8;
    /// <summary>Size of the file part of a beast</summary>
    const int FILE_PART_SIZE        = 0x44;
    /// <summary>Size of the file part of a beast of layout 1</summary>
    const int FILE_PART_V1_SIZE     = 0x20;
    /// <summary>Size of the Macintosh information in the variable data of a beast</summary>
    const int MAC_INFO_SIZE         = 0x30;
    /// <summary>Size of the Finder information</summary>
    const int FINDER_INFO_SIZE      = 32;
    /// <summary>Size of the ProDOS information</summary>
    const int PRODOS_INFO_SIZE      = 6;

    /// <summary>Zid of the beast tree in the system beast block</summary>
    const ulong ZID_BEAST_TREE = 1;
    /// <summary>Zid of the name tree in the system beast block</summary>
    const ulong ZID_NAME_TREE  = 6;
    /// <summary>Zid of the root directory of a volume</summary>
    const ulong ZID_ROOT       = 0x7F;

    /// <summary>Offset of the zid of the primary beast in the class data of a hard link</summary>
    const int HARDLINK_PRIMARY_OFFSET = 4;
    /// <summary>Prefix of the targets of some symbolic links</summary>
    const string SYMLINK_PREFIX = "/../symlink/";
    /// <summary>Name of the data stream that holds the Macintosh resource fork</summary>
    const string RESOURCE_FORK_STREAM   = "MAC_RF";
    /// <summary>Prefix of the extended attributes that expose the other data streams</summary>
    const string STREAM_XATTR_PREFIX    = "com.novell.nss.stream.";
    /// <summary>Longest name in a directory, in UTF-16 code units</summary>
    const int    MAX_NAME_LENGTH        = 255;
    /// <summary>Suffix of the name of the internal volume of a pool</summary>
    const string INTERNAL_VOLUME_SUFFIX = "_IV_";
}