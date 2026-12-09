// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Beast.cs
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
using System.Text;
using Aaru.CommonTypes.Enums;
using Aaru.Logging;

namespace Aaru.Filesystems;

/// <inheritdoc />
public sealed partial class NSS
{
    /// <summary>Opens a volume, loading its system beasts and the roots of its trees</summary>
    /// <param name="volume">Volume</param>
    /// <returns>Error number</returns>
    ErrorNumber OpenVolume(VolumeInfo volume)
    {
        _beastCache.Clear();
        _systemBeasts.Clear();
        _directoryCache.Clear();
                _beastTreeRoot = NO_BLOCK;
        _nameTreeRoot  = NO_BLOCK;

        // The authorization model decides how beasts are packed
        ErrorNumber errno = ReadVolumeData(volume.VolumeDataBlock, out VolumeDataBlock volumeData, out _);

        if(errno != ErrorNumber.NoError) return errno;

        _unixAuth = volumeData.AuthModel == AUTH_MODEL_UNIX;

        errno = ReadBlock(volume.SystemBeastBlock, out byte[] data);

        if(errno != ErrorNumber.NoError) return errno;

        if(BitConverter.ToUInt32(data, 0) != (_wide ? LEAF64_MAGIC : LEAF_MAGIC)) return ErrorNumber.InvalidArgument;

        // The system beasts are not in the beast tree, they are packed in their own leaf
        foreach(byte[] record in GetLeafRecords(data))
        {
            if(ParseBeast(record, _wide, _unixAuth, out Beast beast) != ErrorNumber.NoError) continue;

            _systemBeasts[beast.Zid] = beast;

            if(beast.ClassData + (_wide ? 8 : 4) > beast.Raw.Length) continue;

            switch(beast.Class)
            {
                case BeastClass.BeastTree:
                    _beastTreeRoot = ReadBlockNumber(beast.Raw, beast.ClassData);

                    break;
                case BeastClass.NameTree:
                    _nameTreeRoot = ReadBlockNumber(beast.Raw, beast.ClassData);

                    break;
            }
        }

        AaruLogging.Debug(MODULE_NAME,
                          "Volume {0}: beast tree at {1}, name tree at {2}",
                          volume.Name,
                          _beastTreeRoot,
                          _nameTreeRoot);

        return _beastTreeRoot == NO_BLOCK || _nameTreeRoot == NO_BLOCK ? ErrorNumber.InvalidArgument
                                                                        : ErrorNumber.NoError;
    }

    /// <summary>Reads a block number, 32-bit or 64-bit depending on the pool</summary>
    /// <param name="data">Data</param>
    /// <param name="offset">Offset of the block number</param>
    /// <returns>The block number, <see cref="NO_BLOCK" /> for no block</returns>
    ulong ReadBlockNumber(byte[] data, int offset) => ReadBlockNumber(data, offset, _wide);

    /// <summary>Reads a block number, 32-bit or 64-bit</summary>
    /// <param name="data">Data</param>
    /// <param name="offset">Offset of the block number</param>
    /// <param name="wide">Whether block numbers are 64-bit</param>
    /// <returns>The block number, <see cref="NO_BLOCK" /> for no block</returns>
    static ulong ReadBlockNumber(byte[] data, int offset, bool wide)
    {
        if(wide)
        {
            ulong block = BitConverter.ToUInt64(data, offset);

            return block == NO_BLOCK64 ? NO_BLOCK : block;
        }

        uint block32 = BitConverter.ToUInt32(data, offset);

        return block32 == NO_BLOCK32 ? NO_BLOCK : block32;
    }

    /// <summary>Gets the packed beasts of a beast tree leaf</summary>
    /// <param name="data">Leaf</param>
    /// <returns>The packed beasts</returns>
    IEnumerable<byte[]> GetLeafRecords(byte[] data)
    {
        // Pools with 64-bit block numbers have a 64-bit next leaf, which moves the records
        int recordsOffset = _wide ? LEAF64_RECORDS : LEAF_RECORDS;

        ushort records = BitConverter.ToUInt16(data, 6);

        // The offsets of the records grow down from the end of the block
        for(int i = 0; i < records && LEAF_OFFSETS - 2 * i >= recordsOffset; i++)
        {
            int offset = BitConverter.ToUInt16(data, LEAF_OFFSETS - 2 * i) + recordsOffset;

            if(offset + 0x10 > data.Length) continue;

            ushort length = BitConverter.ToUInt16(data, offset);

            if(BitConverter.ToUInt16(data, offset + 2) != BEAST_MAGIC || length < PACKED_ROOT_V1_SIZE ||
               offset + length                         > data.Length)
                continue;

            yield return data.AsSpan(offset, length).ToArray();
        }
    }

    /// <summary>Gets a beast by its zid</summary>
    /// <param name="zid">Zid</param>
    /// <param name="beast">The beast</param>
    /// <returns>Error number</returns>
    ErrorNumber GetBeast(ulong zid, out Beast beast)
    {
        if(_beastCache.TryGetValue(zid, out beast) || _systemBeasts.TryGetValue(zid, out beast))
            return ErrorNumber.NoError;

        ulong node = _beastTreeRoot;

        for(int depth = 0; depth < MAX_TREE_DEPTH; depth++)
        {
            ErrorNumber errno = ReadBlock(node, out byte[] data);

            if(errno != ErrorNumber.NoError) return errno;

            uint   magic   = BitConverter.ToUInt32(data, 0);
            ushort records = BitConverter.ToUInt16(data, 6);

            if(magic == (_wide ? LEAF64_MAGIC : LEAF_MAGIC))
            {
                foreach(byte[] record in GetLeafRecords(data))
                {
                    if(BitConverter.ToUInt64(record, 8) != zid) continue;

                    errno = ParseBeast(record, _wide, _unixAuth, out beast);

                    if(errno != ErrorNumber.NoError) return errno;

                    _beastCache[zid] = beast;

                    return ErrorNumber.NoError;
                }

                return ErrorNumber.NoSuchFile;
            }

            if(magic != BRANCH_MAGIC) return ErrorNumber.InvalidArgument;

            // Each child holds the zids from its key to the key of the next one
            ulong child     = NO_BLOCK;
            int   entrySize = _wide ? BRANCH64_ENTRY_SIZE : BRANCH_ENTRY_SIZE;

            for(int i = 0; i < records; i++)
            {
                int entry = BRANCH_ENTRIES + i * entrySize;

                if(entry + entrySize > data.Length) break;

                if(BitConverter.ToUInt64(data, entry) > zid) break;

                child = ReadBlockNumber(data, entry + 8);
            }

            if(child == NO_BLOCK) return ErrorNumber.NoSuchFile;

            node = child;
        }

        return ErrorNumber.InvalidArgument;
    }

    /// <summary>Unpacks a beast</summary>
    /// <param name="data">Packed beast</param>
    /// <param name="wide">Whether the pool stores 64-bit block numbers</param>
    /// <param name="unixAuth">Whether the volume uses the UNIX authorization model</param>
    /// <param name="beast">The beast</param>
    /// <returns>Error number</returns>
    static ErrorNumber ParseBeast(byte[] data, bool wide, bool unixAuth, out Beast beast)
    {
        beast = new Beast
        {
            Class      = (BeastClass)BitConverter.ToUInt32(data, 4),
            Zid        = BitConverter.ToUInt64(data, 8),
            Layout     = data[0x10],
            BlockShift = data[0x11],
            Size       = BitConverter.ToUInt64(data, 0x18),
            Raw        = data,
            Parents    = [],
            Extents    = []
        };

        if(beast.Layout is < 1 or > 3) return ErrorNumber.NotSupported;

        bool v1         = beast.Layout == 1;
        int  fmapSize   = BitConverter.ToUInt16(data, 0x12);
        int offset = wide ? v1 ? PACKED_ROOT64_V1_SIZE : PACKED_ROOT64_SIZE : v1 ? PACKED_ROOT_V1_SIZE : PACKED_ROOT_SIZE;
        int  varSize    = BitConverter.ToUInt16(data, offset - 2);
        int  variable   = offset;
        int  fileMap    = variable + varSize;
        int  classParts = fileMap  + fmapSize;

        if(classParts > data.Length) return ErrorNumber.InvalidArgument;

        if(!v1) beast.Owner = data.AsSpan(0x20, 16).ToArray();

        ParseVariableData(data, variable, varSize, ref beast);
        ParseFileMap(data, fileMap, fmapSize, wide, ref beast);

        beast.ClassData = classParts;

        // These classes have their own data right after the file map
        if(beast.Class is BeastClass.Root or BeastClass.AclOverflow or BeastClass.VisibilityOverflow
                       or BeastClass.Compression or BeastClass.CompressionIntermediate)
            return ErrorNumber.NoError;

        offset = classParts;

        int namedSize = beast.Layout == 3 ? NAMED_V3_SIZE : NAMED_SIZE;

        if(offset + namedSize > data.Length) return ErrorNumber.InvalidArgument;

        beast.IsNamed    = true;
        beast.Attributes = (Attributes)BitConverter.ToUInt32(data, offset + 8);

        int parentCount = BitConverter.ToUInt16(data, offset + 0x0E);

        // Layout 3 keeps other links as hard link beasts
        if(beast.Layout == 3) parentCount = Math.Min(parentCount, 1);

        offset += namedSize;

        List<ParentEntry> parents = [];

        for(int i = 0; i < parentCount; i++)
        {
            if(offset + PARENT_ENTRY_SIZE > data.Length) return ErrorNumber.InvalidArgument;

            ParentEntry parent = new()
            {
                NameType         = (NameType)BitConverter.ToUInt16(data, offset + 2),
                PrimaryNameSpace = data[offset + 4],
                ParentZid        = BitConverter.ToUInt64(data, offset + 0x0C)
            };

            int names = data[offset + 5];

            offset += PARENT_ENTRY_SIZE;

            if(parent.NameType == NameType.Deleted) offset += v1 ? DELETED_ENTRY_V1_SIZE : DELETED_ENTRY_SIZE;

            List<(uint nameSpaces, string name)> nameList = [];

            for(int j = 0; j < names; j++)
            {
                if(offset + 6 > data.Length) return ErrorNumber.InvalidArgument;

                uint nameSpaces = BitConverter.ToUInt32(data, offset);
                int  length     = (BitConverter.ToUInt16(data, offset + 4) & 0xFFF) * 2;

                offset += 6;

                if(offset + length > data.Length) return ErrorNumber.InvalidArgument;

                nameList.Add((nameSpaces, Encoding.Unicode.GetString(data, offset, length)));

                offset += length;
            }

            parent.Names = nameList.ToArray();
            parents.Add(parent);
        }

        beast.Parents   = parents.ToArray();
        beast.ClassData = offset;

        if(beast.Class is BeastClass.Named or BeastClass.ExtendedAttribute) return ErrorNumber.NoError;

        // Volumes with UNIX authorization have a fixed record instead of trustees
        if(unixAuth)
        {
            if(offset + UNIX_AUTH_INFO_SIZE > data.Length) return ErrorNumber.InvalidArgument;

            offset += UNIX_AUTH_INFO_SIZE;
        }
        else
        {
            // Authorization information, with the trustees and the visibility list
            if(offset + AUTH_INFO_SIZE > data.Length) return ErrorNumber.InvalidArgument;

            int trustees   = BitConverter.ToUInt16(data, offset + 0x28);
            int visibility = BitConverter.ToUInt16(data, offset + 0x2A);
            int entrySize  = v1 ? AUTH_ENTRY_V1_SIZE : AUTH_ENTRY_SIZE;

            if(offset + AUTH_INFO_SIZE + (trustees + visibility) * entrySize > data.Length)
                return ErrorNumber.InvalidArgument;

            if(!v1)
            {
                beast.InheritedRights = BitConverter.ToUInt32(data, offset + 0x14);

                // Each trustee is a 16-byte user ID and 16-bit rights
                byte[] list = new byte[trustees * 18];

                for(int i = 0; i < trustees; i++)
                    Array.Copy(data, offset + AUTH_INFO_SIZE + i * AUTH_ENTRY_SIZE, list, i * 18, 18);

                beast.Trustees = list;
            }

            offset += AUTH_INFO_SIZE + (trustees + visibility) * entrySize;
        }

        beast.ClassData = offset;

        if(beast.Class == BeastClass.Authenticated) return ErrorNumber.NoError;

        int fileSize = v1 ? FILE_PART_V1_SIZE : FILE_PART_SIZE;

        if(offset + fileSize > data.Length) return ErrorNumber.InvalidArgument;

        beast.HasTimes         = true;
        beast.AccessTime       = BitConverter.ToUInt32(data, offset);
        beast.CreationTime     = BitConverter.ToUInt32(data, offset + 4);
        beast.ModificationTime = BitConverter.ToUInt32(data, offset + 8);
        beast.MetadataTime     = BitConverter.ToUInt32(data, offset + 0x0C);
        beast.ArchiveTime      = BitConverter.ToUInt32(data, offset + 0x10);
        beast.ClassData        = offset + fileSize;

        return ErrorNumber.NoError;
    }

    /// <summary>Parses the variable data of a beast, the Macintosh, UNIX and compression information</summary>
    /// <param name="data">Packed beast</param>
    /// <param name="offset">Offset of the variable data</param>
    /// <param name="size">Size of the variable data</param>
    /// <param name="beast">The beast</param>
    static void ParseVariableData(byte[] data, int offset, int size, ref Beast beast)
    {
        int end = offset + size;

        while(offset + 4 <= end)
        {
            var    type   = (VariableDataType)BitConverter.ToUInt16(data, offset);
            ushort layout = BitConverter.ToUInt16(data, offset + 2);
            int    length;

            switch(type)
            {
                case VariableDataType.Mac:
                    length = MAC_INFO_SIZE;

                    if(offset + length > end) return;

                    beast.FinderInfo = data.AsSpan(offset + 4, FINDER_INFO_SIZE).ToArray();
                    beast.ProDosInfo = data.AsSpan(offset + 4 + FINDER_INFO_SIZE, PRODOS_INFO_SIZE).ToArray();

                    break;
                case VariableDataType.Unix when layout == 1:
                    length = 0x20;

                    if(offset + length > end) return;

                    beast.HasUnixInfo = true;
                    beast.UnixGid     = BitConverter.ToUInt32(data, offset + 4);
                    beast.UnixUid     = BitConverter.ToUInt32(data, offset + 8);
                    beast.UnixMode    = BitConverter.ToUInt32(data, offset + 0x0C);

                    break;
                case VariableDataType.Unix:
                    if(offset + 0x34 > end) return;

                    length = 0x34 + BitConverter.ToInt16(data, offset + 0x32);

                    if(length < 0x34 || offset + length > end) return;

                    beast.HasUnixInfo = true;
                    beast.UnixMode    = BitConverter.ToUInt32(data, offset + 4);
                    beast.UnixUid     = BitConverter.ToUInt32(data, offset + 0x10);
                    beast.UnixGid     = BitConverter.ToUInt32(data, offset + 0x14);

                    break;
                case VariableDataType.Compression:
                    length = 0x20;

                    if(offset + length > end) return;

                    beast.CompressionZid     = BitConverter.ToUInt64(data, offset + 4);
                    beast.UncompressedCopies = BitConverter.ToUInt32(data, offset + 0x10);
                    beast.CompressedCopies   = BitConverter.ToUInt32(data, offset + 0x14);

                    break;
                default:
                    AaruLogging.Debug(MODULE_NAME,
                                      "Unknown variable data type {0} in beast {1}",
                                      (ushort)type,
                                      beast.Zid);

                    return;
            }

            offset += length;
        }
    }

    /// <summary>Parses the file map of a beast</summary>
    /// <param name="data">Packed beast</param>
    /// <param name="offset">Offset of the file map</param>
    /// <param name="size">Size of the file map</param>
    /// <param name="wide">Whether the pool stores 64-bit block numbers</param>
    /// <param name="beast">The beast</param>
    static void ParseFileMap(byte[] data, int offset, int size, bool wide, ref Beast beast)
    {
        // The record count is followed by the root of the file map tree, then the extents
        int header    = wide ? 12 : 8;
        int entrySize = wide ? 16 : 8;

        if(size < header) return;

        uint records = BitConverter.ToUInt32(data, offset);

        beast.FileMapRoot = ReadBlockNumber(data, offset + 4, wide);

        if(beast.FileMapRoot == NO_BLOCK) beast.FileMapRoot = 0;

        // The ends are cumulative and the first record is a placeholder with the start of the first extent
        List<Extent> extents = [];
        ulong        start   = 0;

        for(uint i = 0; i < records && header + (i + 1) * entrySize <= size; i++)
        {
            int   entry = offset + header + (int)i * entrySize;
            ulong end   = wide ? BitConverter.ToUInt64(data, entry) : BitConverter.ToUInt32(data, entry);
            ulong block = ReadBlockNumber(data, entry + entrySize / 2, wide);

            if(block == NO_BLOCK) block = 0;

            if(i > 0 && end > start) extents.Add(new Extent(start, end, block));

            start = end;
        }

        beast.Extents = extents.ToArray();
    }

    /// <summary>Gets the pool block that holds a block of the data of a beast</summary>
    /// <param name="beast">Beast</param>
    /// <param name="fileBlock">Block of its data</param>
    /// <param name="poolBlock">Pool block, 0 for a hole</param>
    /// <returns>Error number</returns>
    ErrorNumber MapBlock(Beast beast, ulong fileBlock, out ulong poolBlock)
    {
        poolBlock = 0;

        foreach(Extent extent in beast.Extents)
        {
            if(fileBlock < extent.Start || fileBlock >= extent.End) continue;

            poolBlock = extent.Block == 0 ? 0 : extent.Block + (fileBlock - extent.Start);

            return ErrorNumber.NoError;
        }

        if(beast.FileMapRoot == 0) return ErrorNumber.NoError;

        // The rest of the extents are in the file map tree
        ulong node = beast.FileMapRoot;

        for(int depth = 0; depth < MAX_TREE_DEPTH; depth++)
        {
            ErrorNumber errno = ReadFileMapNode(node, out bool leaf, out List<Extent> entries);

            if(errno != ErrorNumber.NoError) return errno;

            bool found = false;

            foreach(Extent entry in entries)
            {
                if(fileBlock < entry.Start || fileBlock >= entry.End) continue;

                if(leaf)
                {
                    poolBlock = entry.Block == 0 ? 0 : entry.Block + (fileBlock - entry.Start);

                    return ErrorNumber.NoError;
                }

                node  = entry.Block;
                found = true;

                break;
            }

            // Blocks no extent maps are holes
            if(!found) return ErrorNumber.NoError;
        }

        return ErrorNumber.InvalidArgument;
    }

    /// <summary>Reads a node of a file map tree</summary>
    /// <param name="node">Pool block of the node</param>
    /// <param name="leaf">Whether it is a leaf</param>
    /// <param name="entries">
    ///     Its entries, with the file blocks each covers and, in a leaf, the pool block of the first one (0 for a hole),
    ///     or in a branch, the child with them
    /// </param>
    /// <returns>Error number</returns>
    ErrorNumber ReadFileMapNode(ulong node, out bool leaf, out List<Extent> entries)
    {
        leaf    = false;
        entries = [];

        ErrorNumber errno = ReadBlock(node, out byte[] data);

        if(errno != ErrorNumber.NoError) return errno;

        uint magic = BitConverter.ToUInt32(data, 0);

        if(magic != FMAP_ROOT_MAGIC && magic != FMAP_BRANCH_MAGIC && magic != FMAP_LEAF_MAGIC)
            return ErrorNumber.InvalidArgument;

        leaf = (BitConverter.ToUInt16(data, 4) & 1) != 0;

        ushort records   = BitConverter.ToUInt16(data, 6);
        int    entrySize = _wide ? 16 : 8;
        int    first     = _wide ? FMAP64_NODE_ENTRIES : FMAP_NODE_ENTRIES;

        // Each entry gives the end of what it covers, it starts where the one before ends, and the first entry only
        // gives where the node starts
        if(records == 0 || first + entrySize > data.Length) return ErrorNumber.NoError;

        ulong start = _wide ? BitConverter.ToUInt64(data, first) : BitConverter.ToUInt32(data, first);

        for(int i = 1; i < records; i++)
        {
            int entry = first + i * entrySize;

            if(entry + entrySize > data.Length) break;

            ulong end   = _wide ? BitConverter.ToUInt64(data, entry) : BitConverter.ToUInt32(data, entry);
            ulong block = ReadBlockNumber(data, entry + entrySize / 2);

            if(block == NO_BLOCK) block = 0;

            if(end > start) entries.Add(new Extent(start, end, block));

            start = end;
        }

        return ErrorNumber.NoError;
    }

    /// <summary>Gets the name tree entries of the children of a beast</summary>
    /// <param name="parentZid">Zid of the parent</param>
    /// <returns>The entries, in key order</returns>
    List<NameRecord> GetNames(ulong parentZid)
    {
        List<NameRecord> names = [];
        ulong node = _nameTreeRoot;

        // Descend to the leaf where the names of the parent start
        for(int depth = 0; depth < MAX_TREE_DEPTH; depth++)
        {
            if(ReadBlock(node, out byte[] data) != ErrorNumber.NoError) return names;

            if(BitConverter.ToUInt32(data, 0) != NAME_TREE_MAGIC) return names;

            if((BitConverter.ToUInt16(data, 4) & 1) != 0) break;

            ushort records = BitConverter.ToUInt16(data, 6);
            ulong child = ReadBlockNumber(data, _wide ? NAME64_BRANCH_LEFTMOST : NAME_BRANCH_LEFTMOST);

            for(int i = 0; i < records; i++)
            {
                int record = GetNameRecordOffset(data, records, i);

                if(record < 0 || record + 0x10 > data.Length) break;

                // The key of the child, after its block, starts with the zid of the parent
                if(BitConverter.ToUInt64(data, record + (_wide ? 0x0C : 8)) >= parentZid) break;

                child = ReadBlockNumber(data, record + 4);
            }

            node = child;
        }

        HashSet<ulong> visited = [];

        while(node != NO_BLOCK && node != 0 && visited.Add(node))
        {
            if(ReadBlock(node, out byte[] data) != ErrorNumber.NoError) break;

            ushort state = BitConverter.ToUInt16(data, 4);

            if(BitConverter.ToUInt32(data, 0) != NAME_TREE_MAGIC || (state & 1) == 0) break;

            if((state & 9) == 9)
            {
                AaruLogging.Debug(MODULE_NAME, "Unsupported overflow name tree leaf {0}", node);

                break;
            }

            ushort records = BitConverter.ToUInt16(data, 6);

            for(int i = 0; i < records; i++)
            {
                int record = GetNameRecordOffset(data, records, i);

                if(record < 0) break;

                ulong parent = record + 0x20 <= data.Length ? BitConverter.ToUInt64(data, record + 0x18) : 0;

                if(parent < parentZid) continue;

                if(parent > parentZid) return names;

                ParseNameRecord(data, record, names);
            }

            node = ReadBlockNumber(data, NODE_NEXT_LEAF);
        }

        return names;
    }

    /// <summary>Gets the offset of a record of a name tree node</summary>
    /// <param name="data">Node</param>
    /// <param name="records">Records in the node</param>
    /// <param name="index">Record</param>
    /// <returns>Offset of the record, -1 if it is out of the node</returns>
        int GetNameRecordOffset(byte[] data, int records, int index)
    {
        // Pools with 64-bit block numbers have 64-bit links in the header, which moves the records
        int recordsOffset = _wide ? NAME64_RECORDS : NAME_RECORDS;

        // The offsets are at the end of the block, in key order
        int table = BLOCK_SIZE - 4 * records + 4 * index;

        if(table < recordsOffset || table + 4 > data.Length) return -1;

        long offset = BitConverter.ToUInt32(data, table) + (long)recordsOffset;

        return offset < data.Length ? (int)offset : -1;
    }

    /// <summary>Parses a name tree leaf entry and the entries in its duplicate list</summary>
    /// <param name="data">Leaf</param>
    /// <param name="offset">Offset of the entry</param>
    /// <param name="names">List to add the entries to</param>
    static void ParseNameRecord(byte[] data, int offset, List<NameRecord> names)
    {
        if(offset + 0x2C > data.Length) return;

        ushort lengthAndFlags = BitConverter.ToUInt16(data, offset + 0x2A);
        int    length         = (lengthAndFlags & 0xFFF) * 2;

        if(offset + 0x2C + length > data.Length) return;

        names.Add(new NameRecord(BitConverter.ToUInt32(data, offset + 4),
                                 BitConverter.ToUInt64(data, offset + 8),
                                 BitConverter.ToUInt64(data, offset + 0x18),
                                 (NameType)BitConverter.ToUInt16(data, offset + 0x28),
                                 Encoding.Unicode.GetString(data, offset + 0x2C, length)));

        // Names that collide when ignoring case share an entry, the others follow it
        if((lengthAndFlags & 0x6000) != 0x2000) return;

        int duplicates = offset + (length + 0x35 & ~7);

        if(duplicates + 8 > data.Length) return;

        uint count = BitConverter.ToUInt32(data, duplicates);
        int  entry = duplicates + 8;

        for(uint i = 0; i < count && entry + 4 <= data.Length; i++)
        {
            int size = (BitConverter.ToUInt16(data, entry) & 0xFFFF) * 4;

            if(size == 0) break;

            ushort nested = entry + 0x2C <= data.Length ? BitConverter.ToUInt16(data, entry + 0x2A) : (ushort)0;

            // A duplicate cannot have duplicates itself
            if((nested & 0x6000) != 0x2000) ParseNameRecord(data, entry, names);

            entry += size;
        }
    }
}