// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Node.cs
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

using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;
using Aaru.Helpers;
using Aaru.Logging;

namespace Aaru.Filesystems;

/// <inheritdoc />
public sealed partial class DTFS
{
    /// <summary>Reads a dnode</summary>
    /// <param name="dtno">Dnode number, the block holding it except for the root directory</param>
    /// <param name="dnode">The dnode</param>
    /// <returns>Error number</returns>
    ErrorNumber ReadDnode(uint dtno, out Dnode dnode)
    {
        dnode = default(Dnode);

        if(dtno < ROOT_DTNO || dtno >= _superBlock.s_nblock) return ErrorNumber.InvalidArgument;

        uint block = dtno == ROOT_DTNO ? _superBlock.s_rootdtbn : dtno;

        ErrorNumber errno = ReadBlocks(block, 1, out byte[] data);

        if(errno != ErrorNumber.NoError)
        {
            AaruLogging.Debug(MODULE_NAME, "Error reading dnode {0}: {1}", dtno, errno);

            return errno;
        }

        dnode = Marshal.ByteArrayToStructureLittleEndian<Dnode>(data);

        return ErrorNumber.NoError;
    }

    /// <summary>Gets the file type of a dnode</summary>
    /// <param name="dnode">Dnode</param>
    /// <returns>File type</returns>
    static FileType GetFileType(Dnode dnode)
    {
        return (FileType)(dnode.od_mode & (uint)FileType.Mask);
    }

    /// <summary>Converts a dnode to file information</summary>
    /// <param name="dtno">Dnode number</param>
    /// <param name="dnode">Dnode</param>
    /// <returns>File information</returns>
    static FileEntryInfo DnodeToEntryInfo(uint dtno, Dnode dnode)
    {
        FileEntryInfo stat = new()
        {
            Inode               = dtno,
            Links               = (ulong)(dnode.od_nlink < 0 ? 0 : dnode.od_nlink),
            UID                 = dnode.od_uid,
            GID                 = dnode.od_gid,
            Mode                = dnode.od_mode & 0xFFF,
            Length              = dnode.od_size < 0 ? 0 : dnode.od_size,
            Blocks              = dnode.od_nblocks,
            BlockSize           = BLOCK_SIZE,
            AccessTimeUtc       = DateHandlers.UnixToDateTime(dnode.od_atime),
            LastWriteTimeUtc    = DateHandlers.UnixToDateTime(dnode.od_mtime),
            StatusChangeTimeUtc = DateHandlers.UnixToDateTime(dnode.od_ctime),
            CreationTimeUtc     = DateHandlers.UnixToDateTime(dnode.od_crtime)
        };

        switch(GetFileType(dnode))
        {
            case FileType.Directory:
                stat.Attributes = FileAttributes.Directory;

                break;
            case FileType.Symlink:
                stat.Attributes = FileAttributes.Symlink;

                break;
            case FileType.Fifo:
                stat.Attributes = FileAttributes.FIFO;

                break;
            case FileType.CharDevice:
                stat.Attributes = FileAttributes.CharDevice;
                stat.DeviceNo   = GetDeviceNumber(dnode);

                break;
            case FileType.BlockDevice:
                stat.Attributes = FileAttributes.BlockDevice;
                stat.DeviceNo   = GetDeviceNumber(dnode);

                break;
            case FileType.NamedFile:
                stat.Attributes = FileAttributes.Device;
                stat.DeviceNo   = GetDeviceNumber(dnode);

                break;
            default:
                stat.Attributes = FileAttributes.File;

                break;
        }

        // Files written with compression enabled
        if(dnode.od_calgid != 0 && GetFileType(dnode) == FileType.Regular) stat.Attributes |= FileAttributes.Compressed;

        return stat;
    }

    /// <summary>Gets the device number of a special file, a 16-bit SCO <c>dev_t</c></summary>
    /// <param name="dnode">Dnode</param>
    /// <returns>Device number, with the major in the upper 32 bits and the minor in the lower ones</returns>
    static ulong GetDeviceNumber(Dnode dnode)
    {
        ushort dev = (ushort)(dnode.od_data[DNODE_RDEV_OFFSET - DNODE_DATA_OFFSET] |
                              dnode.od_data[DNODE_RDEV_OFFSET - DNODE_DATA_OFFSET + 1] << 8);

        return (ulong)(dev >> 8) << 32 | (uint)(dev & 0xFF);
    }
}