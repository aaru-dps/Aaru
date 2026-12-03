// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Structs.cs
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

using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;

namespace Aaru.Filesystems;

/// <inheritdoc />
[SuppressMessage("ReSharper", "NotAccessedField.Local")]
public sealed partial class HTFS
{
#region Nested type: SuperBlock

    /// <summary>Superblock, <c>struct filsys</c>, 512 bytes into the volume</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    readonly struct SuperBlock
    {
        /// <summary>0x000, blocks before the first data block, the boot block, superblock and inode list</summary>
        public readonly uint s_isize;
        /// <summary>0x004, blocks in the volume</summary>
        public readonly uint s_fsize;
        /// <summary>0x008, addresses in <see cref="s_free" />, -1 when free blocks are kept in bitmaps</summary>
        public readonly short s_nfree;
        /// <summary>0x00A, padding</summary>
        public readonly ushort s_pad1;
        /// <summary>0x00C, free block list</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 50)]
        public readonly uint[] s_free;
        /// <summary>0x0D4, inode groups</summary>
        public readonly int s_nigrp;
        /// <summary>0x0D8, active inode group</summary>
        public readonly int s_cigdx;
        /// <summary>0x0DC, blocks used by inodes</summary>
        public readonly uint s_tiblks;
        /// <summary>0x0E0, in-memory inode group summary</summary>
        public readonly uint s_igmap;
        /// <summary>0x0E4, in-memory active inode group</summary>
        public readonly uint s_cigrp;
        /// <summary>0x0E8, reserved</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 3)]
        public readonly int[] s_ghfill;
        /// <summary>0x0F4, block of the inode group summary</summary>
        public readonly uint s_sumbn;
        /// <summary>0x0F8, reserved</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 42)]
        public readonly int[] s_ifill;
        /// <summary>0x1A0, free list lock</summary>
        public readonly byte s_flock;
        /// <summary>0x1A1, inode list lock</summary>
        public readonly byte s_ilock;
        /// <summary>0x1A2, superblock modified</summary>
        public readonly byte s_fmod;
        /// <summary>0x1A3, mounted read-only</summary>
        public readonly byte s_ronly;
        /// <summary>0x1A4, last superblock update</summary>
        public readonly int s_time;
        /// <summary>0x1A8, device information</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)]
        public readonly short[] s_dinfo;
        /// <summary>0x1B0, free blocks</summary>
        public readonly uint s_tfree;
        /// <summary>0x1B4, free inodes, truncated to 16 bits</summary>
        public readonly ushort s_tinode;
        /// <summary>0x1B6, filesystem name</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 6)]
        public readonly byte[] s_fname;
        /// <summary>0x1BC, filesystem pack name</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 6)]
        public readonly byte[] s_fpack;
        /// <summary>0x1C2, padding</summary>
        public readonly ushort s_pad2;
        /// <summary>0x1C4, cluster size</summary>
        public readonly int s_clsize;
        /// <summary>0x1C8, interleave gap</summary>
        public readonly int s_gap;
        /// <summary>0x1CC, first data block</summary>
        public readonly int s_firstblk;
        /// <summary>0x1D0, free clusters</summary>
        public readonly int s_clfree;
        /// <summary>0x1D4, in-memory bitmap list</summary>
        public readonly int s_maplist;
        /// <summary>0x1D8, free inodes</summary>
        public readonly uint s_totinode;
        /// <summary>0x1DC, inode of the intent log</summary>
        public readonly uint s_logino;
        /// <summary>0x1E0, current transaction</summary>
        public readonly uint s_txid;
        /// <summary>0x1E4, inode of the synchronous write log</summary>
        public readonly uint s_slogino;
        /// <summary>0x1E8, reserved</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 2)]
        public readonly int[] s_fill;
        /// <summary>0x1F0, format version</summary>
        public readonly int s_version;
        /// <summary>0x1F4, state, <see cref="STATE_OKAY" /> minus <see cref="s_time" /> when clean</summary>
        public readonly uint s_state;
        /// <summary>0x1F8, <see cref="HTFS32_MAGIC" /></summary>
        public readonly uint s_magic;
        /// <summary>0x1FC, block size, <see cref="TYPE_512" /> or <see cref="TYPE_1024" /></summary>
        public readonly uint s_type;
    }

#endregion

#region Nested type: Inode

    /// <summary>On-disk inode, <c>struct dinode32</c>, 128 bytes</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    readonly struct Inode
    {
        /// <summary>0x00, file type and permissions</summary>
        public readonly ushort di_mode;
        /// <summary>0x02, links</summary>
        public readonly short di_nlink;
        /// <summary>0x04, owner</summary>
        public readonly uint di_uid;
        /// <summary>0x08, group</summary>
        public readonly uint di_gid;
        /// <summary>0x0C, size in bytes, the kernel only uses the lower half</summary>
        public readonly uint di_size;
        /// <summary>0x10, upper half of the size</summary>
        public readonly uint di_size_hi;
        /// <summary>0x14, block addresses, the target of a short symbolic link, or the device number</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = ADDRESSES)]
        public readonly uint[] di_addr;
        /// <summary>0x48, generation</summary>
        public readonly int di_gen;
        /// <summary>0x4C, last access time</summary>
        public readonly int di_atime;
        /// <summary>0x50, last modification time</summary>
        public readonly int di_mtime;
        /// <summary>0x54, last status change time</summary>
        public readonly int di_ctime;
        /// <summary>0x58, creation time</summary>
        public readonly int di_crtime;
        /// <summary>0x5C, flags</summary>
        public readonly uint di_flag;
        /// <summary>0x60, reserved</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)]
        public readonly byte[] di_fill;
    }

#endregion
}