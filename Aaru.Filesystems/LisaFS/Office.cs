// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Office.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Apple Lisa filesystem plugin.
//
// --[ Description ] ----------------------------------------------------------
//
//     Builds the view of the volume the Lisa Office System Desktop Manager
//     shows, from its {!CATALOG} database or, failing that, from file labels.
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
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Aaru.CommonTypes.Enums;
using Aaru.Helpers;
using Aaru.Logging;

namespace Aaru.Filesystems;

public sealed partial class LisaFS
{
    /// <summary>OS file holding the Desktop Manager catalog database</summary>
    const string OFFICE_CATALOG = "{!CATALOG}";
    /// <summary>Page type of a database leaf page, also the first check word of its descriptor</summary>
    const ushort DB_LEAF = 0x9999;
    /// <summary>Page type of a database index page, also the second check word of its descriptor</summary>
    const ushort DB_NONLEAF = 0x9797;
    /// <summary>Database pointer to nothing</summary>
    const uint DB_NIL = 0xFFFFFFFF;
    /// <summary>Database null value of a 4-byte integer field</summary>
    const uint DB_NULL_INT4 = 0x80000000;
    /// <summary>Size of the fixed part of a catalog record, the name follows</summary>
    const int CATREC_FIXED = 56;
    /// <summary>Longest object name the Desktop Manager keeps</summary>
    const int OFFICE_NAME_MAX = 63;

    /// <summary>Catalog ID of the disk itself, parent of the objects on its desktop</summary>
    const int OFFICE_ID_DISK = 1;

    const short OFFICE_KIND_FOLDER     = 3;
    const short OFFICE_KIND_DOC        = 4;
    const short OFFICE_KIND_DOC_PAD    = 5;
    const short OFFICE_KIND_TRASH      = 6;
    const short OFFICE_KIND_CALC       = 8;
    const short OFFICE_KIND_COMPUTER   = 10;
    const short OFFICE_KIND_COMPUTER2  = 11;
    const short OFFICE_KIND_FOLDER_PAD = 16;
    const short OFFICE_KIND_CLOCK      = 19;
    const short OFFICE_KIND_TOOL       = 24;

    /// <summary>OS file name of a document</summary>
    static readonly Regex DocFileRegex =
        new(@"^\{D(\d+)T(\d+)\}$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    /// <summary>OS file name of a folder</summary>
    static readonly Regex FolderFileRegex =
        new(@"^\{F(\d+)\}$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    /// <summary>OS file name of the main file of a tool</summary>
    static readonly Regex ToolFileRegex =
        new(@"^\{T(\d+)\}obj$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Directories of the Office System view, index 0 is the desktop of the disk</summary>
    List<OfficeNode> _officeDirs;
    /// <summary>Show the volume as the Lisa Office System does</summary>
    bool _officeNamespace;

    /// <summary>Checks if an object kind is a folder, the Desktop Manager keeps no files for its contents</summary>
    static bool IsOfficeFolder(short kind)
    {
        return kind is OFFICE_KIND_FOLDER or OFFICE_KIND_FOLDER_PAD;
    }

    /// <summary>Checks if an object kind is a document, kept in the file named {D&lt;id&gt;T&lt;tool&gt;}</summary>
    static bool IsOfficeDocument(short kind)
    {
        return kind is OFFICE_KIND_DOC or OFFICE_KIND_DOC_PAD;
    }

    /// <summary>Checks if an object kind is a tool, kept in the file named {T&lt;tool&gt;}obj</summary>
    static bool IsOfficeTool(short kind)
    {
        return kind is OFFICE_KIND_TOOL
                    or OFFICE_KIND_CALC
                    or OFFICE_KIND_CLOCK
                    or OFFICE_KIND_COMPUTER
                    or OFFICE_KIND_COMPUTER2;
    }

    /// <summary>Builds the Office System view of the volume</summary>
    void ReadOfficeView()
    {
        List<OfficeObject> objects = ReadOfficeCatalog();

        if(objects is null)
        {
            AaruLogging.Debug(MODULE_NAME, "No usable {0}, building the Office view from file labels", OFFICE_CATALOG);

            objects = ReadOfficeLabels();
        }

        // OS files on the root catalog, by name, that hold the objects
        Dictionary<string, short> rootFiles = new(StringComparer.InvariantCultureIgnoreCase);

        foreach(CatalogEntry entry in _catalogCache.Where(e => e.parentID == DIRID_ROOT && e.entry_type != 0x01))
            rootFiles.TryAdd(StringHandlers.CToString(entry.filename, _encoding), entry.fileID);

        var root = new OfficeNode
        {
            IsDirectory = true,
            Children    = []
        };

        _officeDirs = [root];

        Dictionary<int, OfficeNode> folders = new();
        OfficeNode                  trash   = null;

        foreach(OfficeObject obj in objects)
        {
            if(IsOfficeFolder(obj.Kind))
            {
                folders.TryAdd(obj.SelfId,
                               new OfficeNode
                               {
                                   Name        = obj.Name,
                                   IsDirectory = true,
                                   Children    = [],
                                   Created     = obj.Created,
                                   Modified    = obj.Modified,
                                   ParentId    = obj.ParentId,
                                   SelfId      = obj.SelfId
                               });
            }
            else if(obj.Kind == OFFICE_KIND_TRASH && trash is null)
            {
                trash = new OfficeNode
                {
                    Name        = obj.Name,
                    IsDirectory = true,
                    Children    = [],
                    SelfId      = obj.SelfId
                };
            }
        }

        foreach(OfficeObject obj in objects)
        {
            string osName;

            if(IsOfficeDocument(obj.Kind))
                osName = $"{{D{obj.SelfId}T{obj.ToolId}}}";
            else if(IsOfficeTool(obj.Kind))
                osName = $"{{T{obj.ToolId}}}obj";
            else
                continue;

            // An object whose main file is not on the volume cannot be shown
            if(!rootFiles.TryGetValue(osName, out short fileId)) continue;

            OfficeNode parent = FindOfficeParent(obj.ParentId, folders, trash, root);

            parent.Children.Add(new OfficeNode
            {
                Name     = string.IsNullOrEmpty(obj.Name) ? osName : obj.Name,
                FileId   = fileId,
                SelfId   = obj.SelfId,
                Created  = obj.Created,
                Modified = obj.Modified
            });
        }

        foreach(OfficeNode folder in folders.Values)
        {
            if(string.IsNullOrEmpty(folder.Name)) folder.Name = $"{{F{folder.SelfId}}}";

            // A folder cannot be its own ancestor
            OfficeNode parent = IsOfficeAncestor(folder, folder.ParentId, folders)
                                    ? root
                                    : FindOfficeParent(folder.ParentId, folders, trash, root);

            parent.Children.Add(folder);
        }

        if(trash?.Children.Count > 0)
        {
            if(string.IsNullOrEmpty(trash.Name)) trash.Name = "Wastebasket";

            root.Children.Add(trash);
        }

        // Directories get an index usable as their identifier
        Queue<OfficeNode> pending = new([root]);

        while(pending.Count > 0)
        {
            OfficeNode dir = pending.Dequeue();

            if(dir != root)
            {
                dir.FileId = (short)_officeDirs.Count;
                _officeDirs.Add(dir);
            }

            MakeOfficeNamesUnique(dir);

            foreach(OfficeNode child in dir.Children.Where(c => c.IsDirectory)) pending.Enqueue(child);
        }
    }

    /// <summary>Gets the directory an object is shown in</summary>
    static OfficeNode FindOfficeParent(int parentId, Dictionary<int, OfficeNode> folders, OfficeNode trash,
                                       OfficeNode root)
    {
        if(folders.TryGetValue(parentId, out OfficeNode folder)) return folder;

        if(trash is not null && parentId == trash.SelfId) return trash;

        // The Desktop Manager moves objects with a broken ancestry to the desktop
        return root;
    }

    /// <summary>Checks if following the parents from a given one leads back to a folder</summary>
    static bool IsOfficeAncestor(OfficeNode folder, int parentId, Dictionary<int, OfficeNode> folders)
    {
        HashSet<int> visited = [];

        while(folders.TryGetValue(parentId, out OfficeNode parent))
        {
            if(parent == folder || !visited.Add(parentId)) return true;

            parentId = parent.ParentId;
        }

        return false;
    }

    /// <summary>Gives every entry of a directory a distinct name, as the Desktop Manager allows repeated ones</summary>
    void MakeOfficeNamesUnique(OfficeNode dir)
    {
        dir.Children.Sort((a, b) =>
        {
            int cmp = string.Compare(a.Name, b.Name, StringComparison.InvariantCultureIgnoreCase);

            return cmp != 0 ? cmp : a.SelfId.CompareTo(b.SelfId);
        });

        HashSet<string> used = new(StringComparer.InvariantCultureIgnoreCase);

        foreach(OfficeNode child in dir.Children)
        {
            // Do same trick as Mac OS X, replace filesystem '/' with '-'
            string name      = child.Name.Replace('/', '-');
            string candidate = name;

            for(var n = 2; !used.Add(candidate); n++) candidate = $"{name} ({n})";

            child.Name = candidate;
        }
    }

    /// <summary>Reads the objects from the Desktop Manager catalog database</summary>
    /// <returns>The objects, or <c>null</c> if there is no usable catalog.</returns>
    List<OfficeObject> ReadOfficeCatalog()
    {
        CatalogEntry? catalogEntry = null;

        foreach(CatalogEntry entry in _catalogCache.Where(e => e.parentID == DIRID_ROOT))
        {
            string osName = StringHandlers.CToString(entry.filename, _encoding);

            if(!string.Equals(osName, OFFICE_CATALOG, StringComparison.InvariantCultureIgnoreCase)) continue;

            catalogEntry = entry;

            break;
        }

        if(catalogEntry is null) return null;

        if(ReadFile(catalogEntry.Value.fileID, out byte[] db) != ErrorNumber.NoError || db.Length < 512)
            return null;

        // File descriptor: check words, database version and page geometry
        if(BigEndianBitConverter.ToUInt16(db, 0) != DB_LEAF || BigEndianBitConverter.ToUInt16(db, 66) != DB_NONLEAF)
            return null;

        // Version 0 is the format of Lisa Office System 1.0, its catalog is laid out the same
        if(db[2] > 1)
        {
            AaruLogging.Debug(MODULE_NAME, "Unsupported {0} database version {1}", OFFICE_CATALOG, db[2]);

            return null;
        }

        if((BigEndianBitConverter.ToUInt16(db, 6) & 0x10) == 0)
            AaruLogging.Debug(MODULE_NAME, "{0} was not closed cleanly", OFFICE_CATALOG);

        uint firstPage = BigEndianBitConverter.ToUInt32(db, 8);
        uint lastPage  = BigEndianBitConverter.ToUInt32(db, 12);
        int  pageSize  = BigEndianBitConverter.ToUInt16(db, 20);
        int  depth     = BigEndianBitConverter.ToInt16(db, 32);
        uint root      = BigEndianBitConverter.ToUInt32(db, 34);

        if(pageSize < 512 || pageSize % 2 != 0) return null;

        List<OfficeObject> objects = [];

        // Empty catalog
        if(root == DB_NIL) return objects;

        // Descend to the leftmost leaf, index records start with the page they lead to
        uint page = root;

        for(var level = 1; level < depth && page != DB_NIL; level++)
        {
            if(!IsDbPage(db, page, pageSize, DB_NONLEAF, out int nkeys) || nkeys == 0)
            {
                page = DB_NIL;

                break;
            }

            int offset = BigEndianBitConverter.ToUInt16(db, (int)page + pageSize - 14);
            page = offset + 4 <= pageSize - 12 ? BigEndianBitConverter.ToUInt32(db, (int)page + offset) : DB_NIL;
        }

        HashSet<uint> visited = [];

        // Follow the chain of leaves
        while(page != DB_NIL && IsDbPage(db, page, pageSize, DB_LEAF, out _) && visited.Add(page))
        {
            ReadOfficeLeaf(db, (int)page, pageSize, objects);
            page = BigEndianBitConverter.ToUInt32(db, (int)page + pageSize - 4);
        }

        if(visited.Count > 0) return objects;

        // The tree could not be followed, take every leaf page in the file
        AaruLogging.Debug(MODULE_NAME, "Cannot follow the {0} tree, scanning its leaf pages", OFFICE_CATALOG);

        for(long p = firstPage; p + pageSize <= Math.Min(lastPage, (uint)db.Length); p += pageSize)
            if(IsDbPage(db, (uint)p, pageSize, DB_LEAF, out _))
                ReadOfficeLeaf(db, (int)p, pageSize, objects);

        return objects;
    }

    /// <summary>Checks a database page exists and has the given type</summary>
    static bool IsDbPage(byte[] db, uint page, int pageSize, ushort type, out int nkeys)
    {
        nkeys = 0;

        if(page < 512 || page + (ulong)pageSize > (ulong)db.Length) return false;

        if(BigEndianBitConverter.ToUInt16(db, (int)page + pageSize - 10) != type) return false;

        nkeys = BigEndianBitConverter.ToInt16(db, (int)page + pageSize - 12);

        return nkeys >= 0 && 14 + nkeys * 2 + 2 <= pageSize;
    }

    /// <summary>Reads the catalog records of a leaf page, found through the offsets growing down from its end</summary>
    void ReadOfficeLeaf(byte[] db, int page, int pageSize, List<OfficeObject> objects)
    {
        int nkeys   = BigEndianBitConverter.ToInt16(db, page + pageSize - 12);
        int dataEnd = pageSize - 14 - nkeys * 2;

        for(var i = 0; i < nkeys; i++)
        {
            int start = BigEndianBitConverter.ToUInt16(db, page + pageSize - 14 - i * 2);
            int end   = BigEndianBitConverter.ToUInt16(db, page + pageSize - 16 - i * 2);

            if(end - start < CATREC_FIXED || end > dataEnd) continue;

            int    rec      = page + start;
            short  nameSize = BigEndianBitConverter.ToInt16(db, rec + 4);
            short  nameOff  = BigEndianBitConverter.ToInt16(db, rec + 6);
            string name     = "";

            if(nameSize is > 0 and <= OFFICE_NAME_MAX && nameOff >= CATREC_FIXED && nameOff + nameSize <= end - start)
                name = _encoding.GetString(db, rec + nameOff, nameSize);

            objects.Add(new OfficeObject
            {
                ParentId = BigEndianBitConverter.ToInt32(db, rec),
                SelfId   = BigEndianBitConverter.ToInt32(db, rec + 8),
                Kind     = BigEndianBitConverter.ToInt16(db, rec + 12),
                Created  = OfficeDate(BigEndianBitConverter.ToUInt32(db, rec + 30)),
                Modified = OfficeDate(BigEndianBitConverter.ToUInt32(db, rec + 34)),
                ToolId   = BigEndianBitConverter.ToInt32(db, rec + 42),
                Name     = name
            });
        }
    }

    /// <summary>Converts a catalog date, where the database null value means no date</summary>
    static DateTime OfficeDate(uint lisaTime)
    {
        return lisaTime == DB_NULL_INT4 ? default(DateTime) : DateHandlers.LisaToDateTime(lisaTime);
    }

    /// <summary>
    ///     Gets the objects from the labels of their main files, as the Desktop Manager does when it rebuilds a
    ///     catalog
    /// </summary>
    List<OfficeObject> ReadOfficeLabels()
    {
        List<OfficeObject> objects = [];

        foreach(CatalogEntry entry in _catalogCache.Where(e => e.parentID == DIRID_ROOT && e.entry_type != 0x01))
        {
            string      osName = StringHandlers.CToString(entry.filename, _encoding);
            OfficeObject obj;
            Match       match;

            if((match = DocFileRegex.Match(osName)).Success)
            {
                obj = new OfficeObject
                {
                    Kind   = OFFICE_KIND_DOC,
                    SelfId = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture),
                    ToolId = int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture)
                };
            }
            else if((match = FolderFileRegex.Match(osName)).Success)
            {
                obj = new OfficeObject
                {
                    Kind   = OFFICE_KIND_FOLDER,
                    SelfId = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture)
                };
            }
            else if((match = ToolFileRegex.Match(osName)).Success)
            {
                obj = new OfficeObject
                {
                    Kind   = OFFICE_KIND_TOOL,
                    ToolId = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture)
                };
            }
            else
                continue;

            obj.ParentId = OFFICE_ID_DISK;

            if(ReadExtentsFile(entry.fileID, out ExtentFile file) == ErrorNumber.NoError)
            {
                obj.Created  = DateHandlers.LisaToDateTime(file.dtc);
                obj.Modified = DateHandlers.LisaToDateTime(file.dtm);

                // LabelFmt: version, name as string[63], kind; version 2 adds the parent at 84
                byte[] label   = file.LisaInfo;
                int    version = label is null ? 0 : BigEndianBitConverter.ToInt16(label, 0);

                if(version is 1 or 2)
                {
                    int length = label[2];

                    if(length <= OFFICE_NAME_MAX) obj.Name = _encoding.GetString(label, 3, length);

                    short kind = BigEndianBitConverter.ToInt16(label, 66);

                    // Keeps the kind of stationery pads
                    if(IsOfficeFolder(kind) && obj.Kind == OFFICE_KIND_FOLDER ||
                       IsOfficeDocument(kind) && obj.Kind == OFFICE_KIND_DOC)
                        obj.Kind = kind;

                    if(version == 2) obj.ParentId = BigEndianBitConverter.ToInt32(label, 84);
                }
            }

            objects.Add(obj);
        }

        return objects;
    }

    /// <summary>Resolves a path of the Office System view</summary>
    ErrorNumber LookupOfficePath(string[] pathElements, out short fileId, out bool isDir)
    {
        OfficeNode current = _officeDirs[0];

        fileId = 0;
        isDir  = true;

        for(var lvl = 0; lvl < pathElements.Length; lvl++)
        {
            if(!current.IsDirectory) return ErrorNumber.NotDirectory;

            OfficeNode next = current.Children.FirstOrDefault(c => string.Equals(c.Name,
                                                                                  pathElements[lvl],
                                                                                  StringComparison
                                                                                     .InvariantCultureIgnoreCase));

            if(next is null) return ErrorNumber.NoSuchFile;

            current = next;
        }

        fileId = current.FileId;
        isDir  = current.IsDirectory;

        return ErrorNumber.NoError;
    }

#region Nested type: OfficeNode

    /// <summary>An entry in the Office System view</summary>
    sealed class OfficeNode
    {
        internal List<OfficeNode> Children;
        internal DateTime         Created;
        /// <summary>Main OS file of an object, or index of a directory in the view</summary>
        internal short FileId;
        internal bool     IsDirectory;
        internal DateTime Modified;
        internal string   Name;
        internal int      ParentId;
        internal int      SelfId;
    }

#endregion

#region Nested type: OfficeObject

    /// <summary>An object of the Desktop Manager catalog</summary>
    struct OfficeObject
    {
        public int      ParentId;
        public int      SelfId;
        public short    Kind;
        public int      ToolId;
        public DateTime Created;
        public DateTime Modified;
        public string   Name;
    }

#endregion
}