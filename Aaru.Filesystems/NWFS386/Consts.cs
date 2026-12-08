// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Consts.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : NetWare 386 file system plugin.
//
// --[ Description ] ----------------------------------------------------------
//
//     The on-disk structures follow the NetWare file system reference written
//     by Jeff V. Merkey (Copyright © 1997-2022 Jeff V. Merkey, LGPL 2.1+).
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
public sealed partial class NWFS386
{
    const string FS_TYPE = "nwfs386";

    /// <summary>Size of a sector, the unit of the partition structures</summary>
    const uint SECTOR_SIZE = 512;

    /// <summary>Size of a volume block, clusters are made of 1 to 16 of them</summary>
    const uint BLOCK_SIZE = 4096;

    /// <summary>Sectors in a volume block</summary>
    const uint SECTORS_PER_BLOCK = BLOCK_SIZE / SECTOR_SIZE;

    /// <summary>"HOTFIX00", signature of the hotfix sector</summary>
    const ulong HOTFIX_SIGNATURE = 0x3030584946544F48;

    /// <summary>"MIRROR00", signature of the mirror sector</summary>
    const ulong MIRROR_SIGNATURE = 0x3030524F5252494D;

    /// <summary>Entries in the hotfix table of the hotfix sector</summary>
    const int HOTFIX_TABLE_ENTRIES = 30;

    /// <summary>Redirection entries in a hotfix table block</summary>
    const uint HOTFIX_ENTRIES_PER_BLOCK = BLOCK_SIZE / 4;

    /// <summary>Most volume segments in a volume table</summary>
    const int MAX_VOLUME_ENTRIES = 8;

    /// <summary>Offset of the first entry in the volume table</summary>
    const int VOLUME_ENTRIES_OFFSET = 32;

    /// <summary>Size of a volume table entry</summary>
    const int VOLUME_ENTRY_SIZE = 60;

    /// <summary>Marks the end of a cluster chain, or a chain with no clusters</summary>
    const uint END_OF_CHAIN = 0xFFFFFFFF;

    /// <summary>Set in a chain link that points to a suballocated block instead of a cluster</summary>
    const uint SUBALLOCATED = 0x80000000;

    /// <summary>Size of the units suballocated blocks are measured in</summary>
    const uint SUBALLOC_UNIT = 512;

    /// <summary>Bin heads in each suballocation record</summary>
    const int BINS_PER_SUBALLOC_RECORD = 28;

    /// <summary>Size of a record in the directory and in the extended directory</summary>
    const int RECORD_SIZE = 128;

    /// <summary>Record type of a free directory record</summary>
    const int FREE_NODE = -1;

    /// <summary>Record type of a trustee record</summary>
    const int TRUSTEE_NODE = -2;

    /// <summary>Record type of a root directory record</summary>
    const int ROOT_NODE = -3;

    /// <summary>Record type of a user restriction record</summary>
    const int RESTRICTION_NODE = -4;

    /// <summary>Record type of a suballocation record</summary>
    const int SUBALLOC_NODE = -5;

    /// <summary>Directory number of the root directory</summary>
    const uint ROOT_DIRECTORY = 0;

    /// <summary>"jan.", signature of an extended attribute in the extended directory</summary>
    const uint EA_SIGNATURE = 0x2E6E616A;

    /// <summary>"JAN.", signature of the list of extended attributes of a file in the extended directory</summary>
    const uint EA_LIST_SIGNATURE = 0x2E4E414A;

    /// <summary>Signature of the rest of a long name in the extended directory</summary>
    const uint LONG_NAME_SIGNATURE = 0xABA12190;

    /// <summary>"UNIX", signature of the rest of an NFS name in the extended directory</summary>
    const uint NFS_NAME_SIGNATURE = 0x554E4958;

    /// <summary>Offset of the number of extended attributes in the list of extended attributes of a file</summary>
    const int EA_LIST_COUNT_OFFSET = 36;

    /// <summary>Offset of the number of free slots in the list of extended attributes of a file</summary>
    const int EA_LIST_FREE_OFFSET = 40;

    /// <summary>Offset of the first slot in the list of extended attributes of a file</summary>
    const int EA_LIST_SLOTS_OFFSET = 56;

    /// <summary>Size of a slot in the list of extended attributes of a file</summary>
    const int EA_LIST_SLOT_SIZE = 32;

    /// <summary>Offset of the name in an extended attribute record</summary>
    const int EA_NAME_OFFSET = 28;

    /// <summary>Offset of the name in a long name extension record</summary>
    const int LONG_NAME_EXTENSION_OFFSET = 16;

    /// <summary>Offset of the name length in an NFS name extension record</summary>
    const int NFS_NAME_EXTENSION_OFFSET = 16;

    /// <summary>Bytes of the name kept in a DOS record</summary>
    const int DOS_NAME_LENGTH = 12;

    /// <summary>Bytes of the name kept in a Macintosh record</summary>
    const int MAC_NAME_LENGTH = 32;

    /// <summary>Bytes of the name kept in an NFS record</summary>
    const int NFS_NAME_LENGTH = 40;

    /// <summary>Bytes of the name kept in a long record</summary>
    const int LONG_NAME_LENGTH = 80;

    /// <summary>Escapes an augmented character in Macintosh and long names</summary>
    const byte AUGMENTED_ESCAPE = 0xFF;

    /// <summary>How an asterisk is stored in long names</summary>
    const byte AUGMENTED_ASTERISK = 0xAA;

    /// <summary>How a period is stored in long names</summary>
    const byte AUGMENTED_PERIOD = 0xAE;

    /// <summary>How a question mark is stored in long names</summary>
    const byte AUGMENTED_QUESTION_MARK = 0xBF;

    /// <summary>Size of the header of a compressed data stream</summary>
    const int COMPRESSED_HEADER_SIZE = 32;

    /// <summary>Major version of the compressed data stream format</summary>
    const byte COMPRESSION_MAJOR_VERSION = 1;

    /// <summary>Minor version of the compressed data stream format</summary>
    const byte COMPRESSION_MINOR_VERSION = 1;

    /// <summary>Compressed data streams are written in blocks of this size, each ending with a checksum</summary>
    const int COMPRESSED_BLOCK_SIZE = 4096;

    /// <summary>Match length symbol followed by the length of a long match</summary>
    const int LONG_MATCH_ESCAPE = 0xFE;

    /// <summary>Bits of the length of a long match</summary>
    const int LONG_MATCH_BITS = 13;

    /// <summary>Bits of a match distance stored as is, below the symbol of the distance</summary>
    const int DISTANCE_LOW_BITS = 5;

    /// <summary>Longest name a file can have</summary>
    const ushort MAX_NAME_LENGTH = 255;

    /// <summary>Mask of the file type in an NFS mode</summary>
    const uint S_IFMT = 0xF000;

    /// <summary>File type of a symbolic link in an NFS mode</summary>
    const uint S_IFLNK = 0xA000;

    /// <summary>Value of <c>LinkedFlag</c> in the NFS record of a symbolic link</summary>
    const byte NFS_LINK_SYMBOLIC = 2;

    /// <summary>Size of the Macintosh Finder information</summary>
    const int FINDER_INFO_SIZE = 32;

    /// <summary>Size of the ProDOS information</summary>
    const int PRODOS_INFO_SIZE = 6;

    /// <summary>Extended attribute with the NetWare attributes of a file, a little-endian 32-bit word</summary>
    const string XATTR_NETWARE_ATTRIBUTES = "com.novell.netware.attributes";

    /// <summary>Extended attribute with the object ID of the owner, a little-endian 32-bit word</summary>
    const string XATTR_NETWARE_OWNER = "com.novell.netware.owner";

    /// <summary>
    ///     Extended attribute with the trustees of a file, pairs of a little-endian 32-bit object ID and a
    ///     little-endian 16-bit rights mask
    /// </summary>
    const string XATTR_NETWARE_TRUSTEES = "com.novell.netware.trustees";

    /// <summary>Extended attribute with the inherited rights mask, a little-endian 16-bit word</summary>
    const string XATTR_NETWARE_INHERITED_RIGHTS = "com.novell.netware.inherited_rights";

    /// <summary>Extended attribute with the ProDOS information of the Macintosh name space</summary>
    const string XATTR_NETWARE_PRODOS_INFO = "com.novell.netware.prodos_info";
}