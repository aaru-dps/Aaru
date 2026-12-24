// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : File.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Coleco Adam Elementary Operating System filesystem plugin.
//
// --[ Description ] ----------------------------------------------------------
//
//     Reads the files of a Coleco Adam EOS volume.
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
//     MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the GNU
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

namespace Aaru.Filesystems;

public sealed partial class EOS
{
    /// <summary>Finds a file by its path</summary>
    /// <param name="path">Path</param>
    /// <param name="entry">Its directory entry</param>
    /// <returns>Error number</returns>
    ErrorNumber GetEntry(string path, out DirectoryEntry entry)
    {
        entry = default(DirectoryEntry);

        string[] pieces = path.Split('/', StringSplitOptions.RemoveEmptyEntries);

        if(pieces.Length != 1) return ErrorNumber.NoSuchFile;

        return _files.TryGetValue(pieces[0], out entry) ? ErrorNumber.NoError : ErrorNumber.NoSuchFile;
    }

    /// <summary>Gets the attributes a directory entry's are shown as</summary>
    /// <param name="attributes">Attributes of the entry</param>
    /// <returns>The attributes</returns>
    static FileAttributes ToFileAttributes(EntryAttributes attributes)
    {
        FileAttributes result = FileAttributes.File;

        if(attributes.HasFlag(EntryAttributes.PermanentlyProtected)) result |= FileAttributes.Undeletable;

        if(attributes.HasFlag(EntryAttributes.WriteProtected)) result |= FileAttributes.ReadOnly;

        if(attributes.HasFlag(EntryAttributes.ReadProtected)) result |= FileAttributes.Secured;

        if(attributes.HasFlag(EntryAttributes.SystemFile))
        {
            result |= FileAttributes.System;

            // Only system files are programs: user files are data, of their file type
            if(!attributes.HasFlag(EntryAttributes.ExecuteProtected)) result |= FileAttributes.Executable;
        }

        return result;
    }

#region IReadOnlyFilesystem Members

    /// <inheritdoc />
    public ErrorNumber Stat(string path, out FileEntryInfo stat)
    {
        stat = null;

        if(!_mounted) return ErrorNumber.AccessDenied;

        if(string.IsNullOrEmpty(path) || string.Equals(path, "/", StringComparison.Ordinal))
        {
            stat = new FileEntryInfo
            {
                Attributes   = FileAttributes.Directory,
                BlockSize    = BLOCK_SIZE,
                Blocks       = _volume.DirectorySize & DIRECTORY_SIZE_MASK,
                Length       = (_volume.DirectorySize & DIRECTORY_SIZE_MASK) * BLOCK_SIZE,
                Inode        = DIRECTORY_BLOCK,
                Links        = 1,
                CreationTime = DecodeDate(_volume.Year, _volume.Month, _volume.Day)
            };

            return ErrorNumber.NoError;
        }

        ErrorNumber errno = GetEntry(path, out DirectoryEntry entry);

        if(errno != ErrorNumber.NoError) return errno;

        stat = new FileEntryInfo
        {
            Attributes   = ToFileAttributes(entry.Attributes),
            BlockSize    = BLOCK_SIZE,
            Blocks       = entry.AllocatedBlocks,
            Length       = FileLength(entry),
            Inode        = entry.StartBlock,
            Links        = 1,
            CreationTime = DecodeDate(entry.Year, entry.Month, entry.Day)
        };

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber OpenFile(string path, out IFileNode node)
    {
        node = null;

        if(!_mounted) return ErrorNumber.AccessDenied;

        if(string.IsNullOrEmpty(path) || string.Equals(path, "/", StringComparison.Ordinal))
            return ErrorNumber.IsDirectory;

        ErrorNumber errno = GetEntry(path, out DirectoryEntry entry);

        if(errno != ErrorNumber.NoError) return errno;

        node = new EosFileNode
        {
            Path       = path,
            Length     = FileLength(entry),
            Offset     = 0,
            StartBlock = entry.StartBlock
        };

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber CloseFile(IFileNode node)
    {
        if(!_mounted) return ErrorNumber.AccessDenied;

        return node is EosFileNode ? ErrorNumber.NoError : ErrorNumber.InvalidArgument;
    }

    /// <inheritdoc />
    public ErrorNumber ReadFile(IFileNode node, long length, byte[] buffer, out long read)
    {
        read = 0;

        if(!_mounted) return ErrorNumber.AccessDenied;

        if(node is not EosFileNode fileNode || buffer is null || length < 0 || buffer.Length < length)
            return ErrorNumber.InvalidArgument;

        if(fileNode.Offset >= fileNode.Length) return ErrorNumber.NoError;

        if(length > fileNode.Length - fileNode.Offset) length = fileNode.Length - fileNode.Offset;

        // Files take consecutive blocks
        while(read < length)
        {
            long offset      = fileNode.Offset + read;
            uint block       = fileNode.StartBlock + (uint)(offset / BLOCK_SIZE);
            int  blockOffset = (int)(offset % BLOCK_SIZE);
            int  toCopy      = (int)Math.Min(length - read, BLOCK_SIZE - blockOffset);

            ErrorNumber errno = ReadBlock(_imagePlugin, _partition, _mapping, block, out byte[] data);

            if(errno != ErrorNumber.NoError) return errno;

            Array.Copy(data, blockOffset, buffer, read, toCopy);
            read += toCopy;
        }

        fileNode.Offset += read;

        return ErrorNumber.NoError;
    }

#endregion
}