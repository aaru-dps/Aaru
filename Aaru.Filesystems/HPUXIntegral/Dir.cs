// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Dir.cs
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
using System.Collections.Generic;
using System.Linq;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.Logging;

namespace Aaru.Filesystems;

/// <inheritdoc />
public sealed partial class HPUXIntegral
{
    /// <inheritdoc />
    public ErrorNumber OpenDir(string path, out IDirNode node)
    {
        node = null;

        if(!_mounted) return ErrorNumber.AccessDenied;

        ErrorNumber errno = GetEntry(path, out DirectoryEntry entry);

        if(errno != ErrorNumber.NoError) return errno;

        if(GetFileType(entry.Inode) != FileType.Directory) return ErrorNumber.NotDirectory;

        errno = LoadDirectory(entry, out Dictionary<string, DirectoryEntry> entries);

        if(errno != ErrorNumber.NoError) return errno;

        node = new IntegralDirNode
        {
            Path     = path,
            Position = 0,
            Entries  = entries.Keys.ToArray()
        };

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadDir(IDirNode node, out string filename)
    {
        filename = null;

        if(!_mounted) return ErrorNumber.AccessDenied;

        if(node is not IntegralDirNode dirNode || dirNode.Position < 0) return ErrorNumber.InvalidArgument;

        if(dirNode.Position >= dirNode.Entries.Length) return ErrorNumber.NoError;

        filename = dirNode.Entries[dirNode.Position++];

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber CloseDir(IDirNode node)
    {
        if(node is not IntegralDirNode dirNode) return ErrorNumber.InvalidArgument;

        dirNode.Position = -1;
        dirNode.Entries  = null;

        return ErrorNumber.NoError;
    }

    /// <summary>Loads the entries of a directory, without "." and "..", in the order they are stored</summary>
    /// <param name="directory">Directory entry</param>
    /// <param name="entries">Entries by name</param>
    /// <returns>Error number</returns>
    ErrorNumber LoadDirectory(DirectoryEntry directory, out Dictionary<string, DirectoryEntry> entries)
    {
        if(_directoryCache.TryGetValue(directory.Number, out entries)) return ErrorNumber.NoError;

        entries = new Dictionary<string, DirectoryEntry>(StringComparer.Ordinal);

        ErrorNumber errno = ReadWholeFile(directory.Inode, out byte[] data);

        if(errno != ErrorNumber.NoError)
        {
            AaruLogging.Debug(MODULE_NAME, "Error reading directory {0}: {1}", directory.Number, errno);

            return errno;
        }

        for(int offset = 0; offset + DIRENT_SIZE <= data.Length; offset += DIRENT_SIZE)
        {
            ushort number = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(offset));

            // Free slot
            if(number == 0) continue;

            int length = 0;

            while(length < MAX_NAME_LENGTH && data[offset + 2 + length] != 0) length++;

            if(length == 0) continue;

            string name = _encoding.GetString(data, offset + 2, length);

            if(name is "." or "..") continue;

            errno = ReadInode(number, out Inode inode);

            if(errno != ErrorNumber.NoError)
            {
                AaruLogging.Debug(MODULE_NAME, "Error reading inode {0} of entry \"{1}\": {2}", number, name, errno);

                continue;
            }

            // A directory entry pointing to a freed inode
            if(inode.di_mode == 0) continue;

            entries[name] = new DirectoryEntry
            {
                Number = number,
                Inode  = inode
            };
        }

        _directoryCache[directory.Number] = entries;

        return ErrorNumber.NoError;
    }

    /// <summary>Finds the directory entry of a path</summary>
    /// <param name="path">Path, with '/' separators</param>
    /// <param name="entry">The entry</param>
    /// <returns>Error number</returns>
    ErrorNumber GetEntry(string path, out DirectoryEntry entry)
    {
        entry = new DirectoryEntry
        {
            Number = ROOT_INODE,
            Inode  = _rootInode
        };

        string[] components = (path ?? "").Split('/', StringSplitOptions.RemoveEmptyEntries);

        foreach(string component in components)
        {
            if(component == ".") continue;

            if(GetFileType(entry.Inode) != FileType.Directory) return ErrorNumber.NotDirectory;

            ErrorNumber errno = LoadDirectory(entry, out Dictionary<string, DirectoryEntry> entries);

            if(errno != ErrorNumber.NoError) return errno;

            if(!entries.TryGetValue(component, out entry)) return ErrorNumber.NoSuchFile;
        }

        return ErrorNumber.NoError;
    }
}