// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Dir.cs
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

using System;
using System.Collections.Generic;
using System.Linq;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.Logging;

namespace Aaru.Filesystems;

/// <inheritdoc />
public sealed partial class DTFS
{
    /// <inheritdoc />
    public ErrorNumber OpenDir(string path, out IDirNode node)
    {
        node = null;

        if(!_mounted) return ErrorNumber.AccessDenied;

        ErrorNumber errno = GetEntry(path, out DirectoryEntry entry);

        if(errno != ErrorNumber.NoError) return errno;

        if(GetFileType(entry.Dnode) != FileType.Directory) return ErrorNumber.NotDirectory;

        errno = LoadDirectory(entry, out Dictionary<string, DirectoryEntry> entries);

        if(errno != ErrorNumber.NoError) return errno;

        node = new DtfsDirNode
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

        if(node is not DtfsDirNode dirNode || dirNode.Position < 0) return ErrorNumber.InvalidArgument;

        if(dirNode.Position >= dirNode.Entries.Length) return ErrorNumber.NoError;

        filename = dirNode.Entries[dirNode.Position++];

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber CloseDir(IDirNode node)
    {
        if(node is not DtfsDirNode dirNode) return ErrorNumber.InvalidArgument;

        dirNode.Position = -1;
        dirNode.Entries  = null;

        return ErrorNumber.NoError;
    }

    /// <summary>Loads the entries of a directory, without "." and ".."</summary>
    /// <param name="directory">Directory entry</param>
    /// <param name="entries">Entries by name</param>
    /// <returns>Error number</returns>
    ErrorNumber LoadDirectory(DirectoryEntry directory, out Dictionary<string, DirectoryEntry> entries)
    {
        if(_directoryCache.TryGetValue(directory.Dtno, out entries)) return ErrorNumber.NoError;

        entries = new Dictionary<string, DirectoryEntry>(StringComparer.Ordinal);

        ErrorNumber errno = ReadWholeFile(directory.Dnode, out byte[] data);

        if(errno != ErrorNumber.NoError)
        {
            AaruLogging.Debug(MODULE_NAME, "Error reading directory {0}: {1}", directory.Dtno, errno);

            return errno;
        }

        // Older versions of files are hidden in directories that keep them
        bool versioning = (directory.Dnode.od_mode & VERSIONING_BIT) != 0;

        // Entries never cross a 512 byte block, and the last one in a block takes the rest of it
        for(int block = 0; block < data.Length; block += BLOCK_SIZE)
        {
            int end    = Math.Min(block + BLOCK_SIZE, data.Length);
            int offset = block;

            while(offset + DIRENT_HEADER_SIZE <= end)
            {
                uint   dtno       = BitConverter.ToUInt32(data, offset);
                ushort version    = BitConverter.ToUInt16(data, offset + 4);
                ushort recordSize = BitConverter.ToUInt16(data, offset + 6);
                byte   nameLength = data[offset + 8];

                if(recordSize < DIRENT_HEADER_SIZE || offset + recordSize > end) break;

                int nameOffset = offset + DIRENT_HEADER_SIZE;

                offset += recordSize;

                // Free slot
                if(dtno == 0 || nameOffset + nameLength > end) continue;

                string name = _encoding.GetString(data, nameOffset, nameLength);

                if(name is "." or ".." || name.Length == 0) continue;

                if(version != 0 && version != UNVERSIONED)
                {
                    if(versioning) continue;

                    name += $";{version}";
                }

                errno = ReadDnode(dtno, out Dnode dnode);

                if(errno != ErrorNumber.NoError)
                {
                    AaruLogging.Debug(MODULE_NAME, "Error reading dnode {0} of entry \"{1}\": {2}", dtno, name, errno);

                    continue;
                }

                entries[name] = new DirectoryEntry
                {
                    Dtno  = dtno,
                    Dnode = dnode
                };
            }
        }

        _directoryCache[directory.Dtno] = entries;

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
            Dtno  = ROOT_DTNO,
            Dnode = _rootDnode
        };

        string[] components = (path ?? "").Split('/', StringSplitOptions.RemoveEmptyEntries);

        foreach(string component in components)
        {
            if(component == ".") continue;

            if(GetFileType(entry.Dnode) != FileType.Directory) return ErrorNumber.NotDirectory;

            ErrorNumber errno = LoadDirectory(entry, out Dictionary<string, DirectoryEntry> entries);

            if(errno != ErrorNumber.NoError) return errno;

            if(!entries.TryGetValue(component, out entry)) return ErrorNumber.NoSuchFile;
        }

        return ErrorNumber.NoError;
    }
}