// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : File.cs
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

using System;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Helpers;
using Aaru.Logging;
using FileAttributes = Aaru.CommonTypes.Structs.FileAttributes;

namespace Aaru.Filesystems;

/// <inheritdoc />
public sealed partial class NWFS386
{
    /// <inheritdoc />
    public ErrorNumber Stat(string path, out FileEntryInfo stat)
    {
        stat = null;

        if(!_mounted) return ErrorNumber.AccessDenied;

        ErrorNumber errno = GetEntry(path, out Entry entry);

        if(errno != ErrorNumber.NoError) return errno;

        stat = new FileEntryInfo
        {
            Attributes = ToFileAttributes(entry.Attributes),
            BlockSize  = _volume.ClusterSize,
            Inode      = entry.DirNo,
            Links      = 1
        };

        if(entry.DirNo == ROOT_DIRECTORY)
        {
            stat.Attributes    |= FileAttributes.Directory;
            stat.CreationTime  =  ToDateTime(_root.CreateDateAndTime);
            stat.LastWriteTime =  ToDateTime(_root.LastModifiedDateAndTime);
            stat.BackupTime    =  ToDateTime(_root.LastArchivedDateAndTime);

            return ErrorNumber.NoError;
        }

        if(entry.IsDirectory)
        {
            DosDirectoryRecord directory = GetRecord<DosDirectoryRecord>(entry.DirNo);

            stat.Attributes    |= FileAttributes.Directory;
            stat.CreationTime  =  ToDateTime(directory.CreateDateAndTime);
            stat.LastWriteTime =  ToDateTime(directory.LastModifiedDateAndTime);
            stat.BackupTime    =  ToDateTime(directory.LastArchivedDateAndTime);
        }
        else
        {
            DosFileRecord file = GetRecord<DosFileRecord>(entry.DirNo);

            stat.Attributes    |= FileAttributes.File;
            stat.Length        =  file.FileSize;
            stat.Blocks        =  (file.FileSize + _volume.ClusterSize - 1) / _volume.ClusterSize;
            stat.CreationTime  =  ToDateTime(file.CreateDateAndTime);
            stat.LastWriteTime =  ToDateTime(file.LastUpdatedDateAndTime);
            stat.BackupTime    =  ToDateTime(file.LastArchivedDateAndTime);

            if(file.LastAccessedDate != 0) stat.AccessTime = DateHandlers.DosToDateTime(file.LastAccessedDate, 0);
        }

        // The NFS name space keeps the UNIX ownership, permissions and links
        if(entry.Records.TryGetValue(NameSpace.Nfs, out uint nfsRecord))
        {
            NfsRecord nfs = GetRecord<NfsRecord>(nfsRecord);

            if(nfs.Mode != 0)
            {
                stat.Mode  = nfs.Mode & 0xFFF;
                stat.UID   = nfs.Uid;
                stat.GID   = nfs.Gid;
                stat.Links = Math.Max(nfs.Nlinks, 1u);

                if(IsSymlink(nfs))
                {
                    stat.Attributes &= ~FileAttributes.File;
                    stat.Attributes |= FileAttributes.Symlink;
                }
            }
        }

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadLink(string path, out string dest)
    {
        dest = null;

        if(!_mounted) return ErrorNumber.AccessDenied;

        ErrorNumber errno = GetEntry(path, out Entry entry);

        if(errno != ErrorNumber.NoError) return errno;

        if(entry.IsDirectory                                             ||
           !entry.Records.TryGetValue(NameSpace.Nfs, out uint nfsRecord) ||
           !IsSymlink(GetRecord<NfsRecord>(nfsRecord)))
            return ErrorNumber.InvalidArgument;

        // The target is the data of the file
        errno = GetDataStream(entry, out DataStream stream);

        if(errno != ErrorNumber.NoError) return errno;

        errno = ReadStream(stream, out byte[] data);

        if(errno != ErrorNumber.NoError) return errno;

        dest = StringHandlers.CToString(data, _encoding);

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber OpenFile(string path, out IFileNode node)
    {
        node = null;

        if(!_mounted) return ErrorNumber.AccessDenied;

        ErrorNumber errno = GetEntry(path, out Entry entry);

        if(errno != ErrorNumber.NoError) return errno;

        if(entry.IsDirectory) return ErrorNumber.IsDirectory;

        errno = GetDataStream(entry, out DataStream stream);

        if(errno != ErrorNumber.NoError) return errno;

        node = new NwFileNode
        {
            Path          = path,
            Length        = stream.Length,
            Offset        = 0,
            Stream        = stream,
            CachedCluster = -1
        };

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber CloseFile(IFileNode node)
    {
        if(node is not NwFileNode fileNode) return ErrorNumber.InvalidArgument;

        fileNode.Stream        = null;
        fileNode.ClusterData   = null;
        fileNode.CachedCluster = -1;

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
            long index     = fileNode.Offset / _volume.ClusterSize;
            int  inCluster = (int)(fileNode.Offset % _volume.ClusterSize);
            int  toCopy    = (int)Math.Min(_volume.ClusterSize - inCluster, length - read);

            if(fileNode.CachedCluster != index)
            {
                ErrorNumber errno = ReadStreamCluster(fileNode.Stream, (uint)index, out byte[] data);

                if(errno != ErrorNumber.NoError)
                {
                    AaruLogging.Debug(MODULE_NAME,
                                      "Error reading cluster {0} of \"{1}\": {2}",
                                      index,
                                      fileNode.Path,
                                      errno);

                    return errno;
                }

                fileNode.ClusterData   = data;
                fileNode.CachedCluster = index;
            }

            Array.Copy(fileNode.ClusterData, inCluster, buffer, read, toCopy);

            read            += toCopy;
            fileNode.Offset += toCopy;
        }

        return ErrorNumber.NoError;
    }

    /// <summary>Gets the data stream of a file</summary>
    /// <param name="entry">Entry of the file</param>
    /// <param name="stream">The data stream</param>
    /// <returns>Error number</returns>
    ErrorNumber GetDataStream(Entry entry, out DataStream stream)
    {
        stream = null;

        DosFileRecord file = GetRecord<DosFileRecord>(entry.DirNo);

        return GetStream(file.FirstBlock,
                         file.FileSize,
                         file.FileAttributes.HasFlag(NetWareAttributes.DataStreamIsCompressed),
                         out stream);
    }

    /// <summary>Gets a data stream, expanding it when compressed</summary>
    /// <param name="head">First cluster of the stream</param>
    /// <param name="length">Size of the stream, expanded</param>
    /// <param name="compressed">Whether the stream is compressed</param>
    /// <param name="stream">The data stream</param>
    /// <returns>Error number</returns>
    ErrorNumber GetStream(uint head, long length, bool compressed, out DataStream stream)
    {
        stream = null;

        if(!compressed || head == END_OF_CHAIN) return GetStream(head, length, out stream);

        ErrorNumber errno = ReadCompressedStream(head, length, out byte[] expanded);

        if(errno != ErrorNumber.NoError) return errno;

        stream = new DataStream
        {
            Length   = expanded.Length,
            Clusters = [],
            Expanded = expanded
        };

        return ErrorNumber.NoError;
    }

    /// <summary>Checks if an NFS record is the one of a symbolic link</summary>
    /// <param name="nfs">NFS record</param>
    /// <returns><c>true</c> if it is a symbolic link</returns>
    static bool IsSymlink(NfsRecord nfs)
    {
        return (nfs.Mode & S_IFMT) == S_IFLNK;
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

        if(attributes.HasFlag(NetWareAttributes.Transactional)) result |= FileAttributes.Journaled;

        if(attributes.HasFlag(NetWareAttributes.DeleteInhibit)) result |= FileAttributes.Undeletable;

        if(attributes.HasFlag(NetWareAttributes.RenameInhibit) && attributes.HasFlag(NetWareAttributes.DeleteInhibit))
            result |= FileAttributes.Immutable;

        if(attributes.HasFlag(NetWareAttributes.DataStreamIsCompressed)) result |= FileAttributes.Compressed;

        if(attributes.HasFlag(NetWareAttributes.RemoteDataAccess)) result |= FileAttributes.Offline;

        return result;
    }
}