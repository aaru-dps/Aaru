// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Consts.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : NetWare 286 file system plugin.
//
// --[ Description ] ----------------------------------------------------------
//
//     The on-disk structures were reverse engineered from VREPAIR and the kernel
//     of NetWare 2.2.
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
public sealed partial class NWFS286
{
    const string FS_TYPE = "nwfs286";

    /// <summary>Size of a sector</summary>
    const uint SECTOR_SIZE = 512;

    /// <summary>Size of a block</summary>
    const int BLOCK_SIZE = 4096;

    /// <summary>Sectors in a block</summary>
    const uint SECTORS_PER_BLOCK = BLOCK_SIZE / SECTOR_SIZE;

    /// <summary>NetWare sector 0 is the start of the partition with these bits cleared</summary>
    const ulong BASE_ALIGNMENT_MASK = 0xF;

    /// <summary>NetWare sector of the hot fix header</summary>
    const uint REDIRECT_SECTOR = 14;

    /// <summary>NetWare sector of the control sector</summary>
    const uint CONTROL_SECTOR = 15;

    /// <summary>NetWare sector of the first part of the volume information table</summary>
    const uint VIT_SECTOR = 16;

    /// <summary>NetWare sector of the second part of the volume information table, new format only</summary>
    const uint VIT_SECOND_SECTOR = 22;

    /// <summary>Sectors in each part of the volume information table</summary>
    const uint VIT_PART_SECTORS = 2;

    /// <summary>Parts of the volume information table in the new format</summary>
    const int VIT_NEW_PARTS = 3;

    /// <summary>Second word of the new volume information table, the first is 0</summary>
    const ushort VIT_NEW_SIGNATURE = 0xFADE;

    /// <summary>Most volumes a disk can have</summary>
    const int MAX_VOLUMES = 16;

    /// <summary>Length of a volume name in the volume information table</summary>
    const int VOLUME_NAME_LENGTH = 16;

    /// <summary>Largest volume, in blocks</summary>
    const int MAX_VOLUME_BLOCKS = 0xFFF0;

    /// <summary>Physical block where the first volume starts</summary>
    const uint FIRST_VOLUME_BLOCK = 4;

    /// <summary>FAT entries in a block</summary>
    const int FAT_ENTRIES_PER_BLOCK = BLOCK_SIZE / 4;

    /// <summary>Offset of the drive stamp in the control sector</summary>
    const int DRIVE_STAMP_OFFSET = 0x1FA;

    /// <summary>First word of the drive stamp</summary>
    const ushort DRIVE_STAMP1 = 0x1234;

    /// <summary>Second word of the drive stamp</summary>
    const ushort DRIVE_STAMP2 = 0xABCD;

    /// <summary>"REDIRECT", signature of the hot fix header</summary>
    const ulong REDIRECT_SIGNATURE = 0x5443455249444552;

    /// <summary>Most redirection entries, the two 4 KiB table blocks hold 2048 halves each</summary>
    const int MAX_REDIRECTIONS = 2048;

    /// <summary>Marks the end of a FAT chain and the first block of an empty file</summary>
    const ushort END_OF_CHAIN = 0xFFFF;

    /// <summary>Marks a bad block in the FAT</summary>
    const ushort BAD_BLOCK = 0xFFFE;

    /// <summary>Size of a directory entry</summary>
    const int ENTRY_SIZE = 32;

    /// <summary>Entry number of the root directory</summary>
    const uint ROOT_ENTRY = 1;

    /// <summary>Word that starts a free directory entry</summary>
    const ushort FREE_ENTRY = 0xE5E5;

    /// <summary>Word that starts a deleted directory entry that can still be salvaged</summary>
    const ushort SALVAGEABLE_ENTRY = 0xE6E6;

    /// <summary>Word that starts the entry of a Macintosh resource fork</summary>
    const ushort RESOURCE_FORK_ENTRY = 0xE7E7;

    /// <summary>Word that starts a trustee entry</summary>
    const ushort TRUSTEE_ENTRY = 0xFFFF;

    /// <summary>Word at offset 0x1C of the entry of a directory</summary>
    const ushort DIRECTORY_SIGNATURE = 0xD1D1;

    /// <summary>Length of a name in a directory entry</summary>
    const int NAME_LENGTH = 14;

    /// <summary>Trustees in a trustee entry</summary>
    const int TRUSTEES_PER_ENTRY = 5;

    /// <summary>Name of the file in the root of each volume with the extended information of every entry</summary>
    const string DIRSTAMP_NAME = "DIRSTAMP.SYS";

    /// <summary>Size of a record of DIRSTAMP.SYS</summary>
    const int DIRSTAMP_RECORD_SIZE = 64;

    /// <summary>Size of the Macintosh Finder information</summary>
    const int FINDER_INFO_SIZE = 32;

    /// <summary>Size of the ProDOS information</summary>
    const int PRODOS_INFO_SIZE = 6;

    /// <summary>Size of the Macintosh name, NUL-terminated when shorter</summary>
    const int MAC_NAME_LENGTH = 32;

    /// <summary>Longest name a file can have</summary>
    const ushort MAX_NAME_LENGTH = MAC_NAME_LENGTH;
}