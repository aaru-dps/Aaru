// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Dir.cs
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
using System.Collections.Generic;
using System.Linq;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.Helpers;
using Aaru.Logging;

namespace Aaru.Filesystems;

/// <inheritdoc />
public sealed partial class NWFS286
{
    /// <inheritdoc />
    public ErrorNumber OpenDir(string path, out IDirNode node)
    {
        node = null;

        if(!_mounted) return ErrorNumber.AccessDenied;

        ErrorNumber errno = GetEntry(path, out Entry entry);

        if(errno != ErrorNumber.NoError) return errno;

        if(!entry.IsDirectory) return ErrorNumber.NotDirectory;

        node = new NwDirNode
        {
            Path     = path,
            Position = 0,
            Entries  = GetDirectory(entry.Number).Keys.ToArray()
        };

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadDir(IDirNode node, out string filename)
    {
        filename = null;

        if(!_mounted) return ErrorNumber.AccessDenied;

        if(node is not NwDirNode dirNode || dirNode.Position < 0) return ErrorNumber.InvalidArgument;

        if(dirNode.Position >= dirNode.Entries.Length) return ErrorNumber.NoError;

        filename = dirNode.Entries[dirNode.Position++];

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber CloseDir(IDirNode node)
    {
        if(node is not NwDirNode dirNode) return ErrorNumber.InvalidArgument;

        dirNode.Position = -1;
        dirNode.Entries  = null;

        return ErrorNumber.NoError;
    }

    /// <summary>Gets the offset of a directory entry in the directory</summary>
    /// <param name="number">Entry number</param>
    /// <returns>The offset</returns>
    static int EntryOffset(uint number)
    {
        return (int)(number * ENTRY_SIZE);
    }

    /// <summary>Gets the type of a directory entry</summary>
    /// <param name="number">Entry number</param>
    /// <returns>The type</returns>
    EntryType GetEntryType(uint number)
    {
        int offset = EntryOffset(number);

        switch(BitConverter.ToUInt16(_directory, offset))
        {
            case FREE_ENTRY:
                return EntryType.Free;
            case SALVAGEABLE_ENTRY:
                return EntryType.Salvageable;
            case RESOURCE_FORK_ENTRY:
                return EntryType.ResourceFork;
            case TRUSTEE_ENTRY:
                return EntryType.Trustee;
        }

        return BitConverter.ToUInt16(_directory, offset + 0x1C) == DIRECTORY_SIGNATURE &&
               ((NetWareAttributes)_directory[offset + 0x10]).HasFlag(NetWareAttributes.Directory)
                   ? EntryType.Directory
                   : EntryType.File;
    }

    /// <summary>Gets the record of DIRSTAMP.SYS that belongs to a directory entry</summary>
    /// <param name="number">Entry number</param>
    /// <returns>The record, <c>null</c> if there is none</returns>
    byte[] GetDirStampRecord(uint number)
    {
        long offset = (long)number * DIRSTAMP_RECORD_SIZE;

        if(_dirStamp is null || offset + DIRSTAMP_RECORD_SIZE > _dirStamp.Length) return null;

        return _dirStamp.AsSpan((int)offset, DIRSTAMP_RECORD_SIZE).ToArray();
    }

    /// <summary>Reads the directory of the mounted volume and finds its files and directories</summary>
    /// <returns>Error number</returns>
    ErrorNumber LoadEntries()
    {
        ErrorNumber errno = ReadBlocks(_volume.Directory, out _directory);

        if(errno != ErrorNumber.NoError)
        {
            AaruLogging.Debug(MODULE_NAME, "Error reading the directory, trying its copy: {0}", errno);

            errno = ReadBlocks(_volume.DirectoryCopy, out _directory);

            if(errno != ErrorNumber.NoError) return errno;
        }

        uint count = (uint)(_directory.Length / ENTRY_SIZE);

        if(count <= ROOT_ENTRY || GetEntryType(ROOT_ENTRY) != EntryType.Directory) return ErrorNumber.InvalidArgument;

        _entries  = [];
        _children = [];

        // Entry 0 is reserved and entry 1 is the root
        for(uint number = ROOT_ENTRY + 1; number < count; number++)
        {
            EntryType type = GetEntryType(number);

            if(type is not (EntryType.File or EntryType.Directory)) continue;

            int offset = EntryOffset(number);

            _entries[number] = new Entry
            {
                Number      = number,
                Parent      = BigEndianBitConverter.ToUInt16(_directory, offset),
                IsDirectory = type == EntryType.Directory,
                DosName     = GetString(_directory, offset + 2, NAME_LENGTH, _encoding)
            };
        }

        LoadDirStamp();

        foreach(Entry entry in _entries.Values)
        {
            // Entries whose parent is not a directory are lost, as VREPAIR would report them
            if(entry.Parent != ROOT_ENTRY &&
               !(_entries.TryGetValue(entry.Parent, out Entry parent) && parent.IsDirectory))
            {
                AaruLogging.Debug(MODULE_NAME, "Entry {0} has an invalid parent {1}", entry.Number, entry.Parent);

                continue;
            }

            LoadMacName(entry);

            if(!_children.TryGetValue(entry.Parent, out List<Entry> siblings))
            {
                siblings                = [];
                _children[entry.Parent] = siblings;
            }

            siblings.Add(entry);
        }

        AaruLogging.Debug(MODULE_NAME, "{0} files and directories", _entries.Count);

        return ErrorNumber.NoError;
    }

    /// <summary>Reads DIRSTAMP.SYS, in the root directory, with the extended information of every entry</summary>
    void LoadDirStamp()
    {
        _dirStamp = null;

        Entry dirStamp = _entries.Values.FirstOrDefault(static e => e is { Parent: ROOT_ENTRY, IsDirectory: false } &&
                                                                    e.DosName == DIRSTAMP_NAME);

        if(dirStamp is null) return;

        int offset = EntryOffset(dirStamp.Number);

        if(GetStream(BitConverter.ToUInt16(_directory, offset          + 0x1E),
                     BigEndianBitConverter.ToUInt32(_directory, offset + 0x12),
                     out DataStream stream) !=
           ErrorNumber.NoError ||
           ReadStream(stream, out _dirStamp) != ErrorNumber.NoError)
        {
            AaruLogging.Debug(MODULE_NAME, "Error reading {0}", DIRSTAMP_NAME);

            _dirStamp = null;
        }
    }

    /// <summary>Finds the Macintosh name of an entry, in the record of its resource fork entry</summary>
    /// <param name="entry">Entry</param>
    void LoadMacName(Entry entry)
    {
        byte[] record = GetDirStampRecord(entry.Number);

        if(record is null) return;

        uint companion = BigEndianBitConverter.ToUInt32(record, 0x1C);

        if(companion is 0 or > uint.MaxValue / ENTRY_SIZE          ||
           EntryOffset(companion) + ENTRY_SIZE > _directory.Length ||
           GetEntryType(companion)             != EntryType.ResourceFork)
            return;

        entry.ResourceForkEntry = companion;

        byte[] companionRecord = GetDirStampRecord(companion);

        if(companionRecord is null) return;

        // The name fills the rest of the record, terminated with a NUL only when it is shorter
        int length = Array.IndexOf(companionRecord, (byte)0, 0x20, MAC_NAME_LENGTH);

        length = length < 0 ? MAC_NAME_LENGTH : length - 0x20;

        if(length == 0) return;

        // The path separator is valid in Macintosh names
        entry.MacName = _macEncoding.GetString(companionRecord, 0x20, length).Replace('/', ':');
    }

    /// <summary>Gets the entries of a directory, by name</summary>
    /// <param name="number">Entry number of the directory</param>
    /// <returns>Entries by name</returns>
    Dictionary<string, Entry> GetDirectory(uint number)
    {
        if(_directoryCache.TryGetValue(number, out Dictionary<string, Entry> entries)) return entries;

        entries = new Dictionary<string, Entry>(StringComparer.Ordinal);

        if(_children.TryGetValue(number, out List<Entry> children))
        {
            foreach(Entry child in children)
            {
                string name = _useMacNames && child.MacName is not null ? child.MacName : child.DosName;

                // When two names clash the DOS name, unique in its directory, is used
                if(string.IsNullOrEmpty(name) || entries.ContainsKey(name)) name = child.DosName;

                if(string.IsNullOrEmpty(name) || name is "." or ".." || entries.ContainsKey(name))
                {
                    AaruLogging.Debug(MODULE_NAME, "Cannot name entry {0} in directory {1}", child.Number, number);

                    continue;
                }

                child.Name    = name;
                entries[name] = child;
            }
        }

        _directoryCache[number] = entries;

        return entries;
    }

    /// <summary>Finds the entry of a path</summary>
    /// <param name="path">Path, with '/' separators</param>
    /// <param name="entry">The entry</param>
    /// <returns>Error number</returns>
    ErrorNumber GetEntry(string path, out Entry entry)
    {
        entry = new Entry
        {
            Number      = ROOT_ENTRY,
            IsDirectory = true
        };

        string[] components = (path ?? "").Split('/', StringSplitOptions.RemoveEmptyEntries);

        foreach(string component in components)
        {
            if(component == ".") continue;

            if(!entry.IsDirectory) return ErrorNumber.NotDirectory;

            if(!GetDirectory(entry.Number).TryGetValue(component, out entry)) return ErrorNumber.NoSuchFile;
        }

        return ErrorNumber.NoError;
    }
}