// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : File.cs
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

using System;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Helpers;
using Aaru.Logging;
using FileAttributes = Aaru.CommonTypes.Structs.FileAttributes;

namespace Aaru.Filesystems;

/// <inheritdoc />
public sealed partial class NWFS286
{
    /// <inheritdoc />
    public ErrorNumber Stat(string path, out FileEntryInfo stat)
    {
        stat = null;

        if(!_mounted) return ErrorNumber.AccessDenied;

        ErrorNumber errno = GetEntry(path, out Entry entry);

        if(errno != ErrorNumber.NoError) return errno;

        int    offset = EntryOffset(entry.Number);
        byte[] record = GetDirStampRecord(entry.Number);

        stat = new FileEntryInfo
        {
            Attributes = ToFileAttributes((NetWareAttributes)_directory[offset + 0x10]),
            BlockSize  = BLOCK_SIZE,
            Inode      = entry.Number,
            Links      = 1
        };

        if(record is not null)
        {
            stat.BackupTime = ToDateTime(BigEndianBitConverter.ToUInt16(record, 4),
                                         BigEndianBitConverter.ToUInt16(record, 6));
        }

        if(entry.IsDirectory)
        {
            stat.Attributes |= FileAttributes.Directory;

            stat.CreationTime = ToDateTime(BigEndianBitConverter.ToUInt16(_directory, offset + 0x12),
                                           BigEndianBitConverter.ToUInt16(_directory, offset + 0x14));

            // Directories keep their last change in DIRSTAMP.SYS
            stat.LastWriteTime = (record is null
                                      ? null
                                      : ToDateTime(BigEndianBitConverter.ToUInt16(record, 8),
                                                   BigEndianBitConverter.ToUInt16(record, 10))) ??
                                 stat.CreationTime;

            return ErrorNumber.NoError;
        }

        var extended = (NetWareExtendedAttributes)_directory[offset + 0x11];

        if(extended.HasFlag(NetWareExtendedAttributes.Transactional)) stat.Attributes |= FileAttributes.Journaled;

        uint length = BigEndianBitConverter.ToUInt32(_directory, offset + 0x12);

        stat.Attributes   |= FileAttributes.File;
        stat.Length       =  length;
        stat.Blocks       =  (length + BLOCK_SIZE - 1) / BLOCK_SIZE;
        stat.CreationTime =  ToDateTime(BigEndianBitConverter.ToUInt16(_directory, offset + 0x16), 0);
        stat.AccessTime   =  ToDateTime(BigEndianBitConverter.ToUInt16(_directory, offset + 0x18), 0);

        stat.LastWriteTime = ToDateTime(BigEndianBitConverter.ToUInt16(_directory, offset + 0x1A),
                                        BigEndianBitConverter.ToUInt16(_directory, offset + 0x1C));

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadLink(string path, out string dest)
    {
        dest = null;

        // NetWare 286 has no links
        return _mounted ? ErrorNumber.NotSupported : ErrorNumber.AccessDenied;
    }

    /// <inheritdoc />
    public ErrorNumber OpenFile(string path, out IFileNode node)
    {
        node = null;

        if(!_mounted) return ErrorNumber.AccessDenied;

        ErrorNumber errno = GetEntry(path, out Entry entry);

        if(errno != ErrorNumber.NoError) return errno;

        if(entry.IsDirectory) return ErrorNumber.IsDirectory;

        errno = GetEntryStream(entry.Number, out DataStream stream);

        if(errno != ErrorNumber.NoError) return errno;

        node = new NwFileNode
        {
            Path        = path,
            Length      = stream.Length,
            Offset      = 0,
            Stream      = stream,
            CachedBlock = -1
        };

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber CloseFile(IFileNode node)
    {
        if(node is not NwFileNode fileNode) return ErrorNumber.InvalidArgument;

        fileNode.Stream      = null;
        fileNode.BlockData   = null;
        fileNode.CachedBlock = -1;

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadFile(IFileNode node, long length, byte[] buffer, out long read)
    {
        read = 0;

        if(!_mounted) return ErrorNumber.AccessDenied;

        if(node is not NwFileNode fileNode) return ErrorNumber.InvalidArgument;

        if(buffer is null || length < 0 || buffer.Length < length) return ErrorNumber.InvalidArgument;

        if(fileNode.Offset >= fileNode.Length) return ErrorNumber.NoError;

        if(length > fileNode.Length - fileNode.Offset) length = fileNode.Length - fileNode.Offset;

        while(read < length)
        {
            long index   = fileNode.Offset / BLOCK_SIZE;
            int  inBlock = (int)(fileNode.Offset % BLOCK_SIZE);
            int  toCopy  = (int)Math.Min(BLOCK_SIZE - inBlock, length - read);

            if(fileNode.CachedBlock != index)
            {
                ErrorNumber errno = ReadStreamBlock(fileNode.Stream, (uint)index, out byte[] data);

                if(errno != ErrorNumber.NoError)
                {
                    AaruLogging.Debug(MODULE_NAME,
                                      "Error reading block {0} of \"{1}\": {2}",
                                      index,
                                      fileNode.Path,
                                      errno);

                    return errno;
                }

                fileNode.BlockData   = data;
                fileNode.CachedBlock = index;
            }

            Array.Copy(fileNode.BlockData, inBlock, buffer, read, toCopy);

            read            += toCopy;
            fileNode.Offset += toCopy;
        }

        return ErrorNumber.NoError;
    }

    /// <summary>Gets the blocks of the file of a directory entry, also of a resource fork entry</summary>
    /// <param name="number">Entry number</param>
    /// <param name="stream">The blocks</param>
    /// <returns>Error number</returns>
    ErrorNumber GetEntryStream(uint number, out DataStream stream)
    {
        int offset = EntryOffset(number);

        return GetStream(BitConverter.ToUInt16(_directory, offset          + 0x1E),
                         BigEndianBitConverter.ToUInt32(_directory, offset + 0x12),
                         out stream);
    }

    /// <summary>Converts a DOS date and time to a date</summary>
    /// <param name="date">DOS date</param>
    /// <param name="time">DOS time</param>
    /// <returns>The date, <c>null</c> if not set</returns>
    static DateTime? ToDateTime(ushort date, ushort time)
    {
        return date == 0 ? null : DateHandlers.DosToDateTime(date, time);
    }

    /// <summary>Converts NetWare attributes to file attributes</summary>
    /// <param name="attributes">NetWare attributes</param>
    /// <returns>File attributes</returns>
    static FileAttributes ToFileAttributes(NetWareAttributes attributes)
    {
        FileAttributes result = FileAttributes.None;

        if(attributes.HasFlag(NetWareAttributes.ReadOnly)) result |= FileAttributes.ReadOnly;

        if(attributes.HasFlag(NetWareAttributes.Hidden)) result |= FileAttributes.Hidden;

        if(attributes.HasFlag(NetWareAttributes.System)) result |= FileAttributes.System;

        if(attributes.HasFlag(NetWareAttributes.Archive)) result |= FileAttributes.Archive;

        if(attributes.HasFlag(NetWareAttributes.Shareable)) result |= FileAttributes.Shared;

        return result;
    }
}