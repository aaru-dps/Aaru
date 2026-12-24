// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Structs.cs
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

using System;
using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;

namespace Aaru.Filesystems;

/// <inheritdoc />
[SuppressMessage("ReSharper", "NotAccessedField.Local")]
public sealed partial class HPUXIntegral
{
#region Nested type: SuperBlock

    /// <summary>Superblock, in block 1, big-endian</summary>
    readonly struct SuperBlock
    {
        /// <summary>0x000, first data block, the inode list takes blocks 2 to this one minus 1</summary>
        public readonly uint s_isize;
        /// <summary>0x004, blocks in the volume</summary>
        public readonly uint s_fsize;
        /// <summary>0x008, addresses in the free block list of the superblock</summary>
        public readonly uint s_nfree;
        /// <summary>0x19C, entries in the free inode list of the superblock</summary>
        public readonly uint s_ninode;
        /// <summary>0x398, last superblock update</summary>
        public readonly int s_time;
        /// <summary>0x39C, interleave of the free block list</summary>
        public readonly ushort s_gap;
        /// <summary>0x39E, blocks in a cylinder</summary>
        public readonly ushort s_cylinder;
        /// <summary>0x3A4, free blocks</summary>
        public readonly uint s_tfree;
        /// <summary>0x3A8, free inodes</summary>
        public readonly ushort s_tinode;
        /// <summary>0x3AA, file system name</summary>
        public readonly byte[] s_fname;
        /// <summary>0x3B0, pack name</summary>
        public readonly byte[] s_fpack;
        /// <summary>0x3F8, where a System V superblock has its magic</summary>
        public readonly uint sysv_magic;

        /// <summary>Decodes a superblock</summary>
        /// <param name="data">The 1024 bytes of the superblock</param>
        public SuperBlock(ReadOnlySpan<byte> data)
        {
            s_isize    = BinaryPrimitives.ReadUInt32BigEndian(data);
            s_fsize    = BinaryPrimitives.ReadUInt32BigEndian(data[0x004..]);
            s_nfree    = BinaryPrimitives.ReadUInt32BigEndian(data[0x008..]);
            s_ninode   = BinaryPrimitives.ReadUInt32BigEndian(data[0x19C..]);
            s_time     = BinaryPrimitives.ReadInt32BigEndian(data[0x398..]);
            s_gap      = BinaryPrimitives.ReadUInt16BigEndian(data[0x39C..]);
            s_cylinder = BinaryPrimitives.ReadUInt16BigEndian(data[0x39E..]);
            s_tfree    = BinaryPrimitives.ReadUInt32BigEndian(data[0x3A4..]);
            s_tinode   = BinaryPrimitives.ReadUInt16BigEndian(data[0x3A8..]);
            s_fname    = data.Slice(0x3AA, 6).ToArray();
            s_fpack    = data.Slice(0x3B0, 6).ToArray();
            sysv_magic = BinaryPrimitives.ReadUInt32BigEndian(data[SYSV_MAGIC_OFFSET..]);
        }
    }

#endregion

#region Nested type: Inode

    /// <summary>On-disk inode, 64 bytes, big-endian</summary>
    readonly struct Inode
    {
        /// <summary>0x00, file type and permissions</summary>
        public readonly ushort di_mode;
        /// <summary>0x02, links</summary>
        public readonly short di_nlink;
        /// <summary>0x04, owner</summary>
        public readonly ushort di_uid;
        /// <summary>0x06, group</summary>
        public readonly ushort di_gid;
        /// <summary>0x08, size in bytes</summary>
        public readonly uint di_size;
        /// <summary>0x0C, 13 block addresses of 3 bytes: 10 direct, single, double and triple indirect</summary>
        public readonly uint[] di_addr;
        /// <summary>0x33, generation</summary>
        public readonly byte di_gen;
        /// <summary>0x34, last access time</summary>
        public readonly int di_atime;
        /// <summary>0x38, last modification time</summary>
        public readonly int di_mtime;
        /// <summary>0x3C, last status change time</summary>
        public readonly int di_ctime;

        /// <summary>Decodes an inode</summary>
        /// <param name="data">The 64 bytes of the inode</param>
        public Inode(ReadOnlySpan<byte> data)
        {
            di_mode  = BinaryPrimitives.ReadUInt16BigEndian(data);
            di_nlink = BinaryPrimitives.ReadInt16BigEndian(data[0x02..]);
            di_uid   = BinaryPrimitives.ReadUInt16BigEndian(data[0x04..]);
            di_gid   = BinaryPrimitives.ReadUInt16BigEndian(data[0x06..]);
            di_size  = BinaryPrimitives.ReadUInt32BigEndian(data[0x08..]);
            di_addr  = new uint[ADDRESSES];

            for(int i = 0; i < ADDRESSES; i++)
            {
                int offset = (int)INODE_ADDRESSES_OFFSET + i * 3;
                di_addr[i] = (uint)(data[offset] << 16 | data[offset + 1] << 8 | data[offset + 2]);
            }

            di_gen   = data[0x33];
            di_atime = BinaryPrimitives.ReadInt32BigEndian(data[0x34..]);
            di_mtime = BinaryPrimitives.ReadInt32BigEndian(data[0x38..]);
            di_ctime = BinaryPrimitives.ReadInt32BigEndian(data[0x3C..]);
        }
    }

#endregion

#region Nested type: VolumeHeader

    /// <summary>LIF-like volume header in the first bytes of the volume, big-endian</summary>
    readonly struct VolumeHeader
    {
        /// <summary>0x00, <see cref="VOLUME_HEADER_ID" /></summary>
        public readonly ushort identifier;
        /// <summary>0x02, volume label</summary>
        public readonly byte[] label;
        /// <summary>0x08, first sector of the volume directory, in 256 byte sectors</summary>
        public readonly uint directoryStart;
        /// <summary>0x10, sectors of the volume directory</summary>
        public readonly uint directoryLength;
        /// <summary>0x24, initialization date, BCD</summary>
        public readonly byte[] date;

        /// <summary>Decodes a volume header</summary>
        /// <param name="data">The first 256 bytes of the volume</param>
        public VolumeHeader(ReadOnlySpan<byte> data)
        {
            identifier      = BinaryPrimitives.ReadUInt16BigEndian(data);
            label           = data.Slice(0x02, 6).ToArray();
            directoryStart  = BinaryPrimitives.ReadUInt32BigEndian(data[0x08..]);
            directoryLength = BinaryPrimitives.ReadUInt32BigEndian(data[0x10..]);
            date            = data.Slice(0x24, 6).ToArray();
        }
    }

#endregion

#region Nested type: VolumeEntry

    /// <summary>Entry of the volume directory, big-endian</summary>
    readonly struct VolumeEntry
    {
        /// <summary>0x00, file name</summary>
        public readonly byte[] name;
        /// <summary>0x0A, file type, <see cref="LIF_TYPE_HPUX" /> for the file system</summary>
        public readonly ushort type;
        /// <summary>0x0C, first sector, in 256 byte sectors</summary>
        public readonly uint start;
        /// <summary>0x10, sectors</summary>
        public readonly uint length;
        /// <summary>0x14, date, BCD</summary>
        public readonly byte[] date;

        /// <summary>Decodes an entry of the volume directory</summary>
        /// <param name="data">The 32 bytes of the entry</param>
        public VolumeEntry(ReadOnlySpan<byte> data)
        {
            name   = data[..10].ToArray();
            type   = BinaryPrimitives.ReadUInt16BigEndian(data[0x0A..]);
            start  = BinaryPrimitives.ReadUInt32BigEndian(data[0x0C..]);
            length = BinaryPrimitives.ReadUInt32BigEndian(data[0x10..]);
            date   = data.Slice(0x14, 6).ToArray();
        }
    }

#endregion
}