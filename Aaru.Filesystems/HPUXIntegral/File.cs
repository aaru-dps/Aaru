// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : File.cs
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

namespace Aaru.Filesystems;

/// <inheritdoc />
public sealed partial class HPUXIntegral
{
    /// <inheritdoc />
    public ErrorNumber Stat(string path, out FileEntryInfo stat)
    {
        stat = null;

        if(!_mounted) return ErrorNumber.AccessDenied;

        ErrorNumber errno = GetEntry(path, out DirectoryEntry entry);

        if(errno != ErrorNumber.NoError) return errno;

        stat = InodeToEntryInfo(entry.Number, entry.Inode);

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadLink(string path, out string dest)
    {
        dest = null;

        if(!_mounted) return ErrorNumber.AccessDenied;

        ErrorNumber errno = GetEntry(path, out _);

        // This file system has no symbolic links
        return errno != ErrorNumber.NoError ? errno : ErrorNumber.InvalidArgument;
    }

    /// <inheritdoc />
    public ErrorNumber OpenFile(string path, out IFileNode node)
    {
        node = null;

        if(!_mounted) return ErrorNumber.AccessDenied;

        ErrorNumber errno = GetEntry(path, out DirectoryEntry entry);

        if(errno != ErrorNumber.NoError) return errno;

        switch(GetFileType(entry.Inode))
        {
            case FileType.Directory:
                return ErrorNumber.IsDirectory;
            case FileType.Regular:
                break;
            default:
                return ErrorNumber.InvalidArgument;
        }

        errno = GetBlocks(entry.Inode, out uint[] blocks);

        if(errno != ErrorNumber.NoError) return errno;

        node = new IntegralFileNode
        {
            Path   = path,
            Length = entry.Inode.di_size,
            Offset = 0,
            Blocks = blocks
        };

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber CloseFile(IFileNode node)
    {
        if(node is not IntegralFileNode fileNode) return ErrorNumber.InvalidArgument;

        fileNode.Blocks = null;

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadFile(IFileNode node, long length, byte[] buffer, out long read)
    {
        read = 0;

        if(!_mounted) return ErrorNumber.AccessDenied;

        if(node is not IntegralFileNode fileNode || fileNode.Blocks is null) return ErrorNumber.InvalidArgument;

        if(buffer is null || length < 0 || buffer.Length < length) return ErrorNumber.InvalidArgument;

        if(fileNode.Offset >= fileNode.Length) return ErrorNumber.NoError;

        if(length > fileNode.Length - fileNode.Offset) length = fileNode.Length - fileNode.Offset;

        if(length == 0) return ErrorNumber.NoError;

        ErrorNumber errno = ReadData(fileNode.Blocks, fileNode.Offset, length, buffer, 0);

        if(errno != ErrorNumber.NoError) return errno;

        read            =  length;
        fileNode.Offset += length;

        return ErrorNumber.NoError;
    }
}