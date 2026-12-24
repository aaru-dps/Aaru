// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Node.cs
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

using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Helpers;
using Aaru.Logging;
using Partition = Aaru.CommonTypes.Partition;

namespace Aaru.Filesystems;

/// <inheritdoc />
public sealed partial class HPUXIntegral
{
    /// <summary>Reads an inode of the mounted volume</summary>
    /// <param name="number">Inode number</param>
    /// <param name="inode">The inode</param>
    /// <returns>Error number</returns>
    ErrorNumber ReadInode(uint number, out Inode inode)
    {
        ErrorNumber errno = ReadInode(_imagePlugin, _partition, _superBlock, number, out inode);

        if(errno != ErrorNumber.NoError) AaruLogging.Debug(MODULE_NAME, "Error reading inode {0}: {1}", number, errno);

        return errno;
    }

    /// <summary>Reads an inode</summary>
    /// <param name="imagePlugin">Image to read from</param>
    /// <param name="partition">Partition that holds the volume</param>
    /// <param name="superBlock">Superblock</param>
    /// <param name="number">Inode number</param>
    /// <param name="inode">The inode</param>
    /// <returns>Error number</returns>
    static ErrorNumber ReadInode(IMediaImage imagePlugin, Partition partition, SuperBlock superBlock, uint number,
                                 out Inode inode)
    {
        inode = default(Inode);

        if(number < 1 || number > GetInodeCount(superBlock)) return ErrorNumber.InvalidArgument;

        ErrorNumber errno = ReadBytes(imagePlugin, partition, InodeOffset(number), INODE_SIZE, out byte[] data);

        if(errno != ErrorNumber.NoError) return errno;

        inode = new Inode(data);

        return ErrorNumber.NoError;
    }

    /// <summary>Gets where an inode is in the volume</summary>
    /// <param name="number">Inode number, from 1</param>
    /// <returns>Offset in bytes from the start of the partition</returns>
    static ulong InodeOffset(uint number)
    {
        return FIRST_INODE_BLOCK * BLOCK_SIZE + (ulong)(number - 1) * INODE_SIZE;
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
    static FileEntryInfo InodeToEntryInfo(uint number, Inode inode)
    {
        FileEntryInfo stat = new()
        {
            Inode               = number,
            Links               = (ulong)(inode.di_nlink < 0 ? 0 : inode.di_nlink),
            UID                 = inode.di_uid,
            GID                 = inode.di_gid,
            Mode                = (uint)(inode.di_mode & 0xFFF),
            Length              = inode.di_size,
            Blocks              = (inode.di_size + BLOCK_SIZE - 1) / BLOCK_SIZE,
            BlockSize           = BLOCK_SIZE,
            AccessTimeUtc       = DateHandlers.UnixToDateTime(inode.di_atime),
            LastWriteTimeUtc    = DateHandlers.UnixToDateTime(inode.di_mtime),
            StatusChangeTimeUtc = DateHandlers.UnixToDateTime(inode.di_ctime)
        };

        switch(GetFileType(inode))
        {
            case FileType.Directory:
                stat.Attributes = FileAttributes.Directory;

                break;
            case FileType.Fifo:
                stat.Attributes = FileAttributes.FIFO;
                stat.Length     = 0;
                stat.Blocks     = 0;

                break;
            case FileType.CharDevice:
                stat.Attributes = FileAttributes.CharDevice;
                stat.DeviceNo   = inode.di_addr[0];
                stat.Length     = 0;
                stat.Blocks     = 0;

                break;
            case FileType.BlockDevice:
                stat.Attributes = FileAttributes.BlockDevice;
                stat.DeviceNo   = inode.di_addr[0];
                stat.Length     = 0;
                stat.Blocks     = 0;

                break;
            default:
                stat.Attributes = FileAttributes.File;

                break;
        }

        return stat;
    }
}