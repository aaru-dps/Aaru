// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Structs.cs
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

using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;

namespace Aaru.Filesystems;

/// <inheritdoc />
[SuppressMessage("ReSharper", "NotAccessedField.Local")]
public sealed partial class DTFS
{
#region Nested type: SuperBlock

    /// <summary>Superblock, <c>struct sblock</c>, in block 1 of the volume</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct SuperBlock
    {
        /// <summary>0x000, <see cref="DTFS_MAGIC" /></summary>
        public readonly uint s_magic;
        /// <summary>0x004, version</summary>
        public readonly uint s_version;
        /// <summary>0x008, blocks in the volume, also the highest dnode number</summary>
        public readonly uint s_nblock;
        /// <summary>0x00C, free blocks</summary>
        public readonly uint s_nfree;
        /// <summary>0x010, block of the root directory dnode</summary>
        public readonly uint s_rootdtbn;
        /// <summary>0x014, first free block</summary>
        public readonly uint s_firstfree;
        /// <summary>0x018, free block allocation hint, 0 for first fit</summary>
        public readonly uint s_maxfreehint;
        /// <summary>0x01C, page size, 4096</summary>
        public readonly uint s_pgsize;
        /// <summary>0x020, first block of the block bitmap, set bits are free blocks</summary>
        public readonly uint s_bbmap;
        /// <summary>0x024, first block of the dnode bitmap, set bits are blocks holding a dnode</summary>
        public readonly uint s_dtbmap;
        /// <summary>0x028, first data block</summary>
        public readonly uint s_datab;
        /// <summary>0x02C, dnodes in use</summary>
        public readonly uint s_ndtno;
        /// <summary>0x030, last update, seconds</summary>
        public readonly int s_time;
        /// <summary>0x034, last update, microseconds</summary>
        public readonly int s_time_usec;
        /// <summary>0x038, filesystem creation counter</summary>
        public readonly ushort s_fcrcnt;
        /// <summary>0x03A, padding</summary>
        public readonly ushort s_pad;
        /// <summary>0x03C, padding</summary>
        public readonly uint s_pad2;
        /// <summary>0x040, filesystem name</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 6)]
        public readonly byte[] s_fname;
        /// <summary>0x046, filler</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 10)]
        public readonly byte[] s_fnfill;
        /// <summary>0x050, volume name</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 6)]
        public readonly byte[] s_vname;
        /// <summary>0x056, filler</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 10)]
        public readonly byte[] s_vnfill;
        /// <summary>0x060, areas</summary>
        public readonly uint s_nareas;
        /// <summary>0x064, directories in each area</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)]
        public readonly uint[] s_dircnt;
        /// <summary>0x0E4, blocks used by file data</summary>
        public readonly uint s_ndblks;
        /// <summary>0x0E8, blocks file data would use uncompressed</summary>
        public readonly uint s_nudblks;
        /// <summary>0x0EC, blocks used by metadata</summary>
        public readonly uint s_nmdblks;
        /// <summary>0x0F0, first free data block</summary>
        public readonly uint s_firstdfree;
        /// <summary>0x0F4, filler</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 66)]
        public readonly uint[] s_filler;
        /// <summary>0x1FC, checksum</summary>
        public readonly uint s_cksum;
    }

#endregion

#region Nested type: Dnode

    /// <summary>On-disk dnode, <c>struct odnode</c>, one per 512 byte block</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct Dnode
    {
        /// <summary>0x000, file type and permissions</summary>
        public readonly uint od_mode;
        /// <summary>0x004, owner</summary>
        public readonly uint od_uid;
        /// <summary>0x008, group</summary>
        public readonly uint od_gid;
        /// <summary>0x00C, size in bytes</summary>
        public readonly int od_size;
        /// <summary>0x010, blocks used</summary>
        public readonly uint od_nblocks;
        /// <summary>0x014, creation counter</summary>
        public readonly ushort od_crcnt;
        /// <summary>0x016, compression algorithm, 0 for none</summary>
        public readonly byte od_calgid;
        /// <summary>0x017, dnode version</summary>
        public readonly byte od_version;
        /// <summary>0x018, last access time</summary>
        public readonly int od_atime;
        /// <summary>0x01C, metadata blocks in version 1, access time microseconds in version 0</summary>
        public readonly uint od_nmdblks;
        /// <summary>0x020, last modification time</summary>
        public readonly int od_mtime;
        /// <summary>0x024, extension in version 1, modification time microseconds in version 0</summary>
        public readonly uint od_ext;
        /// <summary>0x028, last status change time</summary>
        public readonly int od_ctime;
        /// <summary>0x02C, filler in version 1, status change time microseconds in version 0</summary>
        public readonly uint od_filler;
        /// <summary>0x030, creation time</summary>
        public readonly int od_crtime;
        /// <summary>0x034, version time stamp, selects the current copy of the tree blocks</summary>
        public readonly uint od_vts;
        /// <summary>0x038, links</summary>
        public readonly short od_nlink;
        /// <summary>0x03A, tree levels, 1 when the root in the dnode is a leaf</summary>
        public readonly byte od_leaflev;
        /// <summary>0x03B, entries in the tree root and pending operation</summary>
        public readonly byte od_end;
        /// <summary>0x03C, parent dnode</summary>
        public readonly uint od_pdtno;
        /// <summary>0x040, tree root, target of a short symbolic link, or device number</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 192)]
        public readonly byte[] od_data;
        /// <summary>0x100, name</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 256)]
        public readonly byte[] od_name;
    }

#endregion
}