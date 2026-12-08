// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Dir.cs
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
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.Helpers;
using Aaru.Logging;

namespace Aaru.Filesystems;

/// <inheritdoc />
public sealed partial class NWFS386
{
    /// <summary>Name spaces whose names are preferred, best first</summary>
    static readonly NameSpace[] _bestNameSpaces = [NameSpace.Long, NameSpace.Nfs, NameSpace.Mac];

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
            Entries  = GetDirectory(entry.DirNo).Keys.ToArray()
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

    /// <summary>Gets the header of a directory record</summary>
    /// <param name="record">Directory number of the record</param>
    /// <returns>The header</returns>
    DirectoryRecordHeader GetHeader(uint record)
    {
        return Marshal.ByteArrayToStructureLittleEndian<DirectoryRecordHeader>(_directory,
                                                                               (int)(record * RECORD_SIZE),
                                                                               12);
    }

    /// <summary>Gets a directory record</summary>
    /// <typeparam name="T">Type of the record</typeparam>
    /// <param name="record">Directory number of the record</param>
    /// <returns>The record</returns>
    T GetRecord<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors |
                                    DynamicallyAccessedMemberTypes.NonPublicConstructors)]
        T>(uint record) where T : struct
    {
        return Marshal.ByteArrayToStructureLittleEndian<T>(_directory, (int)(record * RECORD_SIZE), RECORD_SIZE);
    }

    /// <summary>Finds the files and directories in the directory, with their names in all name spaces</summary>
    void LoadEntries()
    {
        _entries  = [];
        _children = [];

        uint records = (uint)(_directory.Length / RECORD_SIZE);

        // Every file and directory has a DOS record, and a record for each other name space linked from it
        for(uint record = 1; record < records; record++)
        {
            DirectoryRecordHeader header = GetHeader(record);

            if(header.Subdirectory < 0 || header.NameSpace != NameSpace.Dos) continue;

            // Deleted files are kept until purged, to salvage them
            if(header.Flags.HasFlag(DirectoryFlags.Deleted)) continue;

            Entry entry = new()
            {
                DirNo       = record,
                Parent      = (uint)header.Subdirectory,
                IsDirectory = header.Flags.HasFlag(DirectoryFlags.Subdirectory),
                Attributes  = header.FileAttributes
            };

            AddName(entry, record, header);

            uint next = BitConverter.ToUInt32(_directory, (int)(record * RECORD_SIZE + 124));

            for(int i = 0; i < 16 && next != 0 && next < records; i++)
            {
                DirectoryRecordHeader other   = GetHeader(next);
                uint                  primary = BitConverter.ToUInt32(_directory, (int)(next * RECORD_SIZE + 120));

                if(other.Subdirectory < 0 || primary != record) break;

                AddName(entry, next, other);

                next = BitConverter.ToUInt32(_directory, (int)(next * RECORD_SIZE + 124));
            }

            _entries[record] = entry;

            if(!_children.TryGetValue(entry.Parent, out List<Entry> siblings))
            {
                siblings                = [];
                _children[entry.Parent] = siblings;
            }

            siblings.Add(entry);
        }

        AaruLogging.Debug(MODULE_NAME, "{0} files and directories", _entries.Count);
    }

    /// <summary>Adds the name in a name space record to an entry</summary>
    /// <param name="entry">Entry</param>
    /// <param name="record">Directory number of the record</param>
    /// <param name="header">Header of the record</param>
    void AddName(Entry entry, uint record, DirectoryRecordHeader header)
    {
        if(entry.Records.ContainsKey(header.NameSpace)) return;

        entry.Records[header.NameSpace] = record;

        if(header.Flags.HasFlag(DirectoryFlags.Primary)) entry.PrimaryNameSpace = header.NameSpace;

        string name = GetName(record, header);

        if(!string.IsNullOrEmpty(name)) entry.Names[header.NameSpace] = name;
    }

    /// <summary>Gets the name in a name space record, with the rest of it from the extended directory</summary>
    /// <param name="record">Directory number of the record</param>
    /// <param name="header">Header of the record</param>
    /// <returns>The name, <c>null</c> if the name space is not known</returns>
    string GetName(uint record, DirectoryRecordHeader header)
    {
        int    offset = (int)(record * RECORD_SIZE);
        string name;

        switch(header.NameSpace)
        {
            case NameSpace.Dos:
                name = _encoding.GetString(_directory,
                                           offset + 12,
                                           Math.Min((int)header.FileNameLength, DOS_NAME_LENGTH));

                break;
            case NameSpace.Mac:
            {
                byte[] bytes = new byte[Math.Min((int)header.FileNameLength, MAC_NAME_LENGTH - 1)];

                Array.Copy(_directory, offset + 12, bytes, 0, bytes.Length);

                // Single augmented characters are valid Macintosh characters, only the escaped ones are replaced
                int length = RemoveAugmentedCharacters(bytes, bytes.Length, false);

                name = _macEncoding.GetString(bytes, 0, length);

                // The path separator is valid in Macintosh names
                name = name.Replace('/', ':');

                break;
            }
            case NameSpace.Nfs:
            {
                NfsRecord nfs      = GetRecord<NfsRecord>(record);
                int       inRecord = Math.Min((int)header.FileNameLength, NFS_NAME_LENGTH);
                byte[]    bytes    = new byte[Math.Max(inRecord, (int)nfs.TotalFileNameLength)];

                Array.Copy(nfs.FileName, 0, bytes, 0, inRecord);

                int length = inRecord;

                // The rest of the name is in the extended directory, after its length
                if(nfs.TotalFileNameLength > inRecord && nfs.ExtantsUsed > 0)
                {
                    int rest = GetExtendedName(nfs.StartExtantNumber, NFS_NAME_SIGNATURE, record, out int start);

                    if(rest >= 0)
                    {
                        rest = Math.Min(rest, bytes.Length - inRecord);
                        Array.Copy(_extendedDirectory, start, bytes, inRecord, rest);
                        length += rest;
                    }
                }

                name = _encoding.GetString(bytes, 0, length);

                break;
            }
            case NameSpace.Long:
            {
                LongRecord longRecord = GetRecord<LongRecord>(record);
                int        inRecord   = Math.Min((int)header.FileNameLength, LONG_NAME_LENGTH);
                byte[]     bytes      = new byte[header.FileNameLength];

                Array.Copy(longRecord.FileName, 0, bytes, 0, inRecord);

                int length = inRecord;

                if(header.FileNameLength > inRecord && longRecord.ExtantsUsed > 0)
                {
                    int rest = GetExtendedName(longRecord.ExtendedSpace, LONG_NAME_SIGNATURE, record, out int start);

                    if(rest >= 0)
                    {
                        rest = Math.Min(rest, bytes.Length - inRecord);
                        Array.Copy(_extendedDirectory, start, bytes, inRecord, rest);
                        length += rest;
                    }
                }

                length = RemoveAugmentedCharacters(bytes, length, true);
                name   = _encoding.GetString(bytes, 0, length);

                break;
            }
            default:
                return null;
        }

        return name.Replace('/', '_');
    }

    /// <summary>
    ///     Replaces the augmented characters NetWare keeps wildcards as, alone or escaped with
    ///     <see cref="AUGMENTED_ESCAPE" />, by the wildcards
    /// </summary>
    /// <param name="bytes">Name</param>
    /// <param name="length">Length of the name</param>
    /// <param name="single">Whether augmented characters that are not escaped are replaced too</param>
    /// <returns>Length of the name after the replacement</returns>
    static int RemoveAugmentedCharacters(byte[] bytes, int length, bool single)
    {
        int output = 0;

        for(int input = 0; input < length; input++)
        {
            bool escaped = bytes[input] == AUGMENTED_ESCAPE && input + 1 < length && GetWildcard(bytes[input + 1]) != 0;

            if(escaped) input++;

            byte wildcard = escaped || single ? GetWildcard(bytes[input]) : (byte)0;

            bytes[output++] = wildcard != 0 ? wildcard : bytes[input];
        }

        return output;
    }

    /// <summary>Gets the wildcard an augmented character stands for</summary>
    /// <param name="augmented">Augmented character</param>
    /// <returns>The wildcard, 0 if it is not an augmented character</returns>
    static byte GetWildcard(byte augmented)
    {
        return augmented switch
               {
                   AUGMENTED_ASTERISK      => (byte)'*',
                   AUGMENTED_PERIOD        => (byte)'.',
                   AUGMENTED_QUESTION_MARK => (byte)'?',
                   _                       => 0
               };
    }

    /// <summary>Finds the rest of a name in the extended directory</summary>
    /// <param name="index">Record of the extended directory</param>
    /// <param name="signature">Signature the record must have</param>
    /// <param name="record">Directory number of the name space record the name belongs to</param>
    /// <param name="start">Offset of the rest of the name in the extended directory</param>
    /// <returns>Length of the rest of the name, -1 if it is not there</returns>
    int GetExtendedName(uint index, uint signature, uint record, out int start)
    {
        start = 0;

        if(_extendedDirectory is null || (ulong)(index + 1) * RECORD_SIZE > (ulong)_extendedDirectory.Length) return -1;

        int offset = (int)(index * RECORD_SIZE);

        if(BitConverter.ToUInt32(_extendedDirectory, offset)     != signature ||
           BitConverter.ToUInt32(_extendedDirectory, offset + 8) != record)
        {
            AaruLogging.Debug(MODULE_NAME,
                              "Extended directory record {0} is not the name of record {1}",
                              index,
                              record);

            return -1;
        }

        int length;

        // Long names keep the length in a 32-bit word, NFS names in a byte before the name
        if(signature == NFS_NAME_SIGNATURE)
        {
            length = _extendedDirectory[offset + NFS_NAME_EXTENSION_OFFSET];
            start  = offset + NFS_NAME_EXTENSION_OFFSET + 1;
        }
        else
        {
            length = (int)Math.Min(BitConverter.ToUInt32(_extendedDirectory, offset + 4), MAX_NAME_LENGTH);
            start  = offset + LONG_NAME_EXTENSION_OFFSET;
        }

        return Math.Min(length, _extendedDirectory.Length - start);
    }

    /// <summary>Gets the name of an entry in the name space shown</summary>
    /// <param name="entry">Entry</param>
    /// <returns>Its name</returns>
    string GetDisplayName(Entry entry)
    {
        if(_namespace is {} forced)
            return entry.Names.TryGetValue(forced, out string name)
                       ? name
                       : entry.Names.GetValueOrDefault(NameSpace.Dos);

        // The name space the entry was created in has its whole name, the others may have a shortened one
        if(entry.PrimaryNameSpace != NameSpace.Dos &&
           entry.Names.TryGetValue(entry.PrimaryNameSpace, out string primary))
            return primary;

        foreach(NameSpace nameSpace in _bestNameSpaces)
            if(entry.Names.TryGetValue(nameSpace, out string name))
                return name;

        return entry.Names.GetValueOrDefault(NameSpace.Dos);
    }

    /// <summary>Gets the entries of a directory, by name</summary>
    /// <param name="dirNo">Directory number of the directory</param>
    /// <returns>Entries by name</returns>
    Dictionary<string, Entry> GetDirectory(uint dirNo)
    {
        if(_directoryCache.TryGetValue(dirNo, out Dictionary<string, Entry> entries)) return entries;

        entries = new Dictionary<string, Entry>(StringComparer.Ordinal);

        if(_children.TryGetValue(dirNo, out List<Entry> children))
        {
            foreach(Entry child in children)
            {
                string name = GetDisplayName(child);

                // When two names clash, as when one of them lacks a name in the name space shown, the DOS name is used
                if(string.IsNullOrEmpty(name) || entries.ContainsKey(name))
                    name = child.Names.GetValueOrDefault(NameSpace.Dos);

                if(string.IsNullOrEmpty(name) || name is "." or ".." || entries.ContainsKey(name))
                {
                    AaruLogging.Debug(MODULE_NAME, "Cannot name entry {0} in directory {1}", child.DirNo, dirNo);

                    continue;
                }

                child.Name    = name;
                entries[name] = child;
            }
        }

        _directoryCache[dirNo] = entries;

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
            DirNo       = ROOT_DIRECTORY,
            IsDirectory = true,
            Attributes  = _root.FileAttributes
        };

        string[] components = (path ?? "").Split('/', StringSplitOptions.RemoveEmptyEntries);

        foreach(string component in components)
        {
            if(component == ".") continue;

            if(!entry.IsDirectory) return ErrorNumber.NotDirectory;

            if(!GetDirectory(entry.DirNo).TryGetValue(component, out entry)) return ErrorNumber.NoSuchFile;
        }

        return ErrorNumber.NoError;
    }
}