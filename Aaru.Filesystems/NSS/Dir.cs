// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Dir.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Novell Storage Services plugin.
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
public sealed partial class NSS
{
    /// <inheritdoc />
    public ErrorNumber OpenDir(string path, out IDirNode node)
    {
        node = null;

        if(!_mounted) return ErrorNumber.AccessDenied;

        ErrorNumber errno = GetEntry(path, out Beast beast);

        if(errno != ErrorNumber.NoError) return errno;

        if(!beast.Attributes.HasFlag(Attributes.Directory)) return ErrorNumber.NotDirectory;

        errno = LoadDirectory(beast.Zid, out Dictionary<string, ulong> entries);

        if(errno != ErrorNumber.NoError) return errno;

        node = new NssDirNode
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

        if(node is not NssDirNode dirNode || dirNode.Position < 0) return ErrorNumber.InvalidArgument;

        if(dirNode.Position >= dirNode.Entries.Length) return ErrorNumber.NoError;

        filename = dirNode.Entries[dirNode.Position++];

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber CloseDir(IDirNode node)
    {
        if(node is not NssDirNode dirNode) return ErrorNumber.InvalidArgument;

        dirNode.Position = -1;
        dirNode.Entries  = null;

        return ErrorNumber.NoError;
    }

    /// <summary>Loads the entries of a directory</summary>
    /// <param name="zid">Zid of the directory</param>
    /// <param name="entries">Zids of the entries, by name</param>
    /// <returns>Error number</returns>
    ErrorNumber LoadDirectory(ulong zid, out Dictionary<string, ulong> entries)
    {
        if(_directoryCache.TryGetValue(zid, out entries)) return ErrorNumber.NoError;

        entries = new Dictionary<string, ulong>(StringComparer.Ordinal);

        // Each name in each name space of each child has its own entry in the name tree
        Dictionary<ulong, List<NameRecord>> children = new();
        List<ulong>                         order    = [];

        foreach(NameRecord record in GetNames(zid))
        {
            if(record.NameType != NameType.Normal) continue;

            if(!children.TryGetValue(record.Zid, out List<NameRecord> names))
            {
                names                = [];
                children[record.Zid] = names;
                order.Add(record.Zid);
            }

            names.Add(record);
        }

        foreach(ulong child in order)
        {
            string name = ChooseName(zid, child, children[child]);

            if(string.IsNullOrEmpty(name) || name.Contains('/')) continue;

            if(!entries.TryAdd(name, child))
                AaruLogging.Debug(MODULE_NAME, "Directory {0} has more than one entry named \"{1}\"", zid, name);
        }

        _directoryCache[zid] = entries;

        return ErrorNumber.NoError;
    }

    /// <summary>Chooses the name an entry is shown with</summary>
    /// <param name="parentZid">Zid of its directory</param>
    /// <param name="zid">Zid of the entry</param>
    /// <param name="names">Its names in the directory</param>
    /// <returns>The name, <c>null</c> if it has none</returns>
    string ChooseName(ulong parentZid, ulong zid, List<NameRecord> names)
    {
        // Macintosh names can have slashes, which cannot be in a path, so another name space is used
        names = names.Where(n => n.Name.Length > 0 && !n.Name.Contains('/')).ToList();

        if(names.Count == 0) return null;

        // DOS shows names in upper case, even if they were created in lower case through another name space
        if(_namespace.HasValue)
        {
            foreach(NameRecord record in names)
            {
                if((record.NameSpaces & 1u << (int)_namespace.Value) == 0) continue;

                return _namespace == NameSpace.Dos ? record.Name.ToUpperInvariant() : record.Name;
            }
        }

        List<NameSpace> preference = [NameSpace.Long, NameSpace.Nfs, NameSpace.Mac, NameSpace.Dos];

        // The name space the entry was created in goes first
        if(GetBeast(zid, out Beast beast) == ErrorNumber.NoError)
        {
            foreach(ParentEntry parent in beast.Parents)
            {
                if(parent.ParentZid != parentZid || parent.NameType != NameType.Normal) continue;

                var primary = (NameSpace)parent.PrimaryNameSpace;

                if(preference.Remove(primary)) preference.Insert(0, primary);

                break;
            }
        }

        foreach(NameSpace nameSpace in preference)
        {
            foreach(NameRecord record in names)
                if((record.NameSpaces & 1u << (int)nameSpace) != 0)
                    return record.Name;
        }

        return names[0].Name;
    }

        /// <summary>Gets a beast, or the beast a hard link points to</summary>
    /// <param name="zid">Zid</param>
    /// <param name="beast">The beast, the primary one if it is a hard link</param>
    /// <returns>Error number</returns>
    ErrorNumber GetLinkedBeast(ulong zid, out Beast beast)
    {
        ErrorNumber errno = GetBeast(zid, out beast);

        if(errno != ErrorNumber.NoError || beast.Class != BeastClass.HardLink) return errno;

        // The data, size and times are in the primary beast, whose zid follows the file part of the link
        if(beast.ClassData + HARDLINK_PRIMARY_OFFSET + 8 > beast.Raw.Length) return ErrorNumber.InvalidArgument;

        ulong primary = BitConverter.ToUInt64(beast.Raw, beast.ClassData + HARDLINK_PRIMARY_OFFSET);

        errno = GetBeast(primary, out Beast target);

        if(errno != ErrorNumber.NoError)
        {
            AaruLogging.Debug(MODULE_NAME, "Hard link {0} points to missing beast {1}", zid, primary);

            return errno;
        }

        beast = target;

        return ErrorNumber.NoError;
    }

    /// <summary>Finds the beast of a path</summary>
    /// <param name="path">Path, with '/' separators</param>
    /// <param name="beast">The beast</param>
    /// <returns>Error number</returns>
    ErrorNumber GetEntry(string path, out Beast beast)
    {
        ErrorNumber errno = GetBeast(ZID_ROOT, out beast);

        if(errno != ErrorNumber.NoError) return errno;

        string[] components = (path ?? "").Split('/', StringSplitOptions.RemoveEmptyEntries);

        foreach(string component in components)
        {
            if(component == ".") continue;

            if(!beast.Attributes.HasFlag(Attributes.Directory)) return ErrorNumber.NotDirectory;

            errno = LoadDirectory(beast.Zid, out Dictionary<string, ulong> entries);

            if(errno != ErrorNumber.NoError) return errno;

            if(!entries.TryGetValue(component, out ulong zid)) return ErrorNumber.NoSuchFile;

                        errno = GetLinkedBeast(zid, out beast);

            if(errno != ErrorNumber.NoError) return errno;
        }

        return ErrorNumber.NoError;
    }
}