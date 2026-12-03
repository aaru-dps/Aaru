// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Node.cs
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

using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;
using Aaru.Helpers;
using Aaru.Logging;

namespace Aaru.Filesystems;

/// <inheritdoc />
public sealed partial class HTFS
{
    /// <summary>Reads an inode</summary>
    /// <param name="number">Inode number</param>
    /// <param name="inode">The inode</param>
    /// <returns>Error number</returns>
    ErrorNumber ReadInode(uint number, out Inode inode)
    {
        inode = default(Inode);

        // The inode list starts at block 2 and ends before block s_isize
        ulong inodes = (ulong)(_superBlock.s_isize - 2) * _inodesPerBlock;

        if(number < 1 || number > inodes) return ErrorNumber.InvalidArgument;

        ulong position = number + 2 * _inodesPerBlock - 1;
        ulong block    = position / _inodesPerBlock;
        ulong inBlock  = position % _inodesPerBlock;

        ErrorNumber errno = ReadBytes(_imagePlugin, _partition, block * _blockSize + inBlock * INODE_SIZE, INODE_SIZE,
                                      out byte[] data);

        if(errno != ErrorNumber.NoError)
        {
            AaruLogging.Debug(MODULE_NAME, "Error reading inode {0}: {1}", number, errno);

            return errno;
        }

        inode = Marshal.ByteArrayToStructureLittleEndian<Inode>(data);

        return ErrorNumber.NoError;
    }

    /// <summary>Gets the file type of an inode</summary>
    /// <param name="inode">Inode</param>
    /// <returns>File type</returns>
    static FileType GetFileType(Inode inode)
    {
        return (FileType)(inode.di_mode & (ushort)FileType.Mask);
    }

    /// <summary>Converts an inode to file information</summary>
    /// <param name="number">Inode number</param>
    /// <param name="inode">Inode</param>
    /// <returns>File information</returns>
    FileEntryInfo InodeToEntryInfo(uint number, Inode inode)
    {
        FileEntryInfo stat = new()
        {
            Inode               = number,
            Links               = (ulong)(inode.di_nlink < 0 ? 0 : inode.di_nlink),
            UID                 = inode.di_uid,
            GID                 = inode.di_gid,
            Mode                = (uint)(inode.di_mode & 0xFFF),
            Length              = inode.di_size,
            Blocks              = (inode.di_size + _blockSize - 1) / _blockSize,
            BlockSize           = _blockSize,
            AccessTimeUtc       = DateHandlers.UnixToDateTime(inode.di_atime),
            LastWriteTimeUtc    = DateHandlers.UnixToDateTime(inode.di_mtime),
            StatusChangeTimeUtc = DateHandlers.UnixToDateTime(inode.di_ctime)
        };

        if(inode.di_crtime != 0) stat.CreationTimeUtc = DateHandlers.UnixToDateTime(inode.di_crtime);

        switch(GetFileType(inode))
        {
            case FileType.Directory:
                stat.Attributes = FileAttributes.Directory;

                break;
            case FileType.Symlink:
                stat.Attributes = FileAttributes.Symlink;

                break;
            case FileType.Fifo:
                stat.Attributes = FileAttributes.FIFO;
                stat.Length     = 0;
                stat.Blocks     = 0;

                break;
            case FileType.CharDevice:
                stat.Attributes = FileAttributes.CharDevice;
                stat.DeviceNo   = GetDeviceNumber(inode);
                stat.Length     = 0;
                stat.Blocks     = 0;

                break;
            case FileType.BlockDevice:
                stat.Attributes = FileAttributes.BlockDevice;
                stat.DeviceNo   = GetDeviceNumber(inode);
                stat.Length     = 0;
                stat.Blocks     = 0;

                break;
            case FileType.NamedFile:
                stat.Attributes = FileAttributes.Device;
                stat.DeviceNo   = GetDeviceNumber(inode);
                stat.Length     = 0;
                stat.Blocks     = 0;

                break;
            default:
                stat.Attributes = FileAttributes.File;

                break;
        }

        return stat;
    }

    /// <summary>Gets the device number of a special file, a 16-bit SCO <c>dev_t</c> in the first block address</summary>
    /// <param name="inode">Inode</param>
    /// <returns>Device number, with the major in the upper 32 bits and the minor in the lower ones</returns>
    static ulong GetDeviceNumber(Inode inode)
    {
        ushort dev = (ushort)inode.di_addr[0];

        return (ulong)(dev >> 8) << 32 | (uint)(dev & 0xFF);
    }
}