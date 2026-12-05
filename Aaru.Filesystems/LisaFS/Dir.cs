// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Dir.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Apple Lisa filesystem plugin.
//
// --[ Description ] ----------------------------------------------------------
//
//     Methods to handle Apple Lisa filesystem catalogs (aka directories).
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
using Aaru.CommonTypes.Structs;
using Aaru.Decoders;
using Aaru.Helpers;
using FileAttributes = Aaru.CommonTypes.Structs.FileAttributes;

namespace Aaru.Filesystems;

public sealed partial class LisaFS
{
    void ReadDir(short dirId, out List<string> contents)
    {
        if(_officeNamespace)
        {
            contents = dirId >= 0 && dirId < _officeDirs.Count
                           ? _officeDirs[dirId].Children.Select(c => c.Name).ToList()
                           : [];

            return;
        }

        // Do same trick as Mac OS X, replace filesystem '/' with '-',
        // as '-' is the path separator in Lisa OS
        contents = (from entry in _catalogCache
                    where entry.parentID == dirId
                    select StringHandlers.CToString(entry.filename, _encoding).Replace('/', '-')).ToList();
    }

    /// <summary>Reads, interprets and caches the Catalog File</summary>
    ErrorNumber ReadCatalog()
    {
        ErrorNumber errno;

        if(!_mounted) return ErrorNumber.AccessDenied;

        _catalogCache = [];

        // Do differently for V1 and V2
        if(_mddf.fsversion is LISA_V2 or LISA_V1)
        {
            ErrorNumber error = ReadFile((short)FILEID_CATALOG, out byte[] buf);

            if(error != ErrorNumber.NoError) return error;

            var                  offset    = 0;
            List<CatalogEntryV2> catalogV2 = [];

            // For each entry on the catalog
            while(offset + 54 < buf.Length)
            {
                var entV2 = new CatalogEntryV2
                {
                    filenameLen    = buf[offset],
                    filename       = new byte[E_NAME],
                    filename_pad   = buf[offset                                 + 0x21],
                    entry_type     = buf[offset                                 + 0x22],
                    entry_type_pad = buf[offset                                 + 0x23],
                    sfile          = BigEndianBitConverter.ToInt16(buf, offset  + 0x24),
                    attributes     = BigEndianBitConverter.ToUInt32(buf, offset + 0x26),
                    read_page      = BigEndianBitConverter.ToUInt32(buf, offset + 0x2A),
                    read_offset    = BigEndianBitConverter.ToUInt16(buf, offset + 0x2E),
                    write_page     = BigEndianBitConverter.ToUInt32(buf, offset + 0x30),
                    write_offset   = BigEndianBitConverter.ToUInt16(buf, offset + 0x34)
                };

                Array.Copy(buf, offset + 0x01, entV2.filename, 0, E_NAME);

                offset += 54;

                // Check that the entry is correct, not empty or garbage
                if(entV2.filenameLen != 0 && entV2.filenameLen <= E_NAME && entV2.entry_type != 0 && entV2.sfile > 0)
                    catalogV2.Add(entV2);
            }

            // Convert entries to V3 format
            foreach(CatalogEntryV2 entV2 in catalogV2)
            {
                error = ReadExtentsFile(entV2.sfile, out ExtentFile ext);

                if(error != ErrorNumber.NoError) continue;

                var entV3 = new CatalogEntry
                {
                    fileID     = entV2.sfile,
                    filename   = new byte[32],
                    entry_type = entV2.entry_type,
                    length     = (int)_srecords[entV2.sfile].filesize,
                    dtc        = ext.dtc,
                    dtm        = ext.dtm
                };

                Array.Copy(entV2.filename, 0, entV3.filename, 0, entV2.filenameLen);

                _catalogCache.Add(entV3);
            }

            return ErrorNumber.NoError;
        }

        // Lisa OS descends from the root node of the catalog B-tree to its leftmost leaf
        byte[] firstCatalogBlock = FindFirstCatalogLeaf();

        // Search for the first sector describing the catalog
        if(firstCatalogBlock == null)
        {
            for(ulong i = 0; i < _device.Info.Sectors; i++)
            {
                errno = ReadLisaSectorTag(i, out byte[] tag);

                if(errno != ErrorNumber.NoError) continue;

                DecodeTag(tag, out LisaTag.PriamTag catTag);

                if(catTag.FileId != FILEID_CATALOG || catTag.RelPage != 0) continue;

                errno = ReadLisaSectors(i, NODE_BLOCKS, out firstCatalogBlock);

                if(errno != ErrorNumber.NoError) return errno;

                break;
            }
        }

        // Catalog not found
        if(firstCatalogBlock == null) return ErrorNumber.NoSuchFile;

        ulong prevCatalogPointer = BigEndianBitConverter.ToUInt32(firstCatalogBlock, 0x7F6);

        // Traverse double-linked list until first catalog block
        while(prevCatalogPointer != 0xFFFFFFFF)
        {
            errno = ReadLisaSectorTag(prevCatalogPointer + _mddf.mddf_block + _volumePrefix, out byte[] tag);

            if(errno != ErrorNumber.NoError) return errno;

            DecodeTag(tag, out LisaTag.PriamTag prevTag);

            if(prevTag.FileId != FILEID_CATALOG) return ErrorNumber.InvalidArgument;

            errno = ReadLisaSectors(prevCatalogPointer + _mddf.mddf_block + _volumePrefix,
                                    NODE_BLOCKS,
                                    out firstCatalogBlock);

            if(errno != ErrorNumber.NoError) return errno;

            prevCatalogPointer = BigEndianBitConverter.ToUInt32(firstCatalogBlock, 0x7F6);
        }

        ulong nextCatalogPointer = BigEndianBitConverter.ToUInt32(firstCatalogBlock, 0x7FA);

        List<byte[]> catalogBlocks = [firstCatalogBlock];

        // Traverse double-linked list to read full catalog
        while(nextCatalogPointer != 0xFFFFFFFF)
        {
            errno = ReadLisaSectorTag(nextCatalogPointer + _mddf.mddf_block + _volumePrefix, out byte[] tag);

            if(errno != ErrorNumber.NoError) return errno;

            DecodeTag(tag, out LisaTag.PriamTag nextTag);

            if(nextTag.FileId != FILEID_CATALOG) return ErrorNumber.InvalidArgument;

            errno = ReadLisaSectors(nextCatalogPointer + _mddf.mddf_block + _volumePrefix,
                                    NODE_BLOCKS,
                                    out byte[] nextCatalogBlock);

            if(errno != ErrorNumber.NoError) return errno;

            nextCatalogPointer = BigEndianBitConverter.ToUInt32(nextCatalogBlock, 0x7FA);
            catalogBlocks.Add(nextCatalogBlock);
        }

        // Foreach catalog block
        foreach(byte[] buf in catalogBlocks)
        {
            // Only leaves keep catalog records
            if(buf[NODE_KIND_OFFSET] != NODE_KIND_LEAF) continue;

            int nkeys = BigEndianBitConverter.ToUInt16(buf, NODE_NKEYS_OFFSET);

            // Records are found through the offsets array, past them is free space with stale records
            for(var r = 0; r < nkeys; r++)
            {
                int offsetPosition = NODE_OFFSETS_OFFSET - r * 2;

                if(offsetPosition < 0) break;

                int offset = BigEndianBitConverter.ToUInt16(buf, offsetPosition);

                if(offset + 0x26 > NODE_NKEYS_OFFSET || buf[offset] != 0x24) continue;

                switch(buf[offset + 0x24])
                {
                    // File entry
                    case 0x03 when offset + 64 <= NODE_NKEYS_OFFSET:
                    {
                        var entry = new CatalogEntry
                        {
                            key_length     = buf[offset],
                            parentID       = BigEndianBitConverter.ToUInt16(buf, offset + 0x01),
                            filename       = new byte[E_NAME],
                            terminator     = buf[offset                                 + 0x23],
                            entry_type     = buf[offset                                 + 0x24],
                            entry_type_pad = buf[offset                                 + 0x25],
                            fileID         = BigEndianBitConverter.ToInt16(buf, offset  + 0x26),
                            dtc            = BigEndianBitConverter.ToUInt32(buf, offset + 0x28),
                            dtm            = BigEndianBitConverter.ToUInt32(buf, offset + 0x2C),
                            length         = BigEndianBitConverter.ToInt32(buf, offset  + 0x30),
                            physSize       = BigEndianBitConverter.ToInt32(buf, offset  + 0x34),
                            fsOvrhd        = BigEndianBitConverter.ToUInt16(buf, offset + 0x38),
                            flags          = BigEndianBitConverter.ToUInt16(buf, offset + 0x3A),
                            unused         = BigEndianBitConverter.ToUInt32(buf, offset + 0x3C)
                        };

                        Array.Copy(buf, offset + 0x03, entry.filename, 0, E_NAME);

                        if(ReadExtentsFile(entry.fileID, out _) == ErrorNumber.NoError &&
                           !_fileSizeCache.ContainsKey(entry.fileID))
                        {
                            _catalogCache.Add(entry);
                            _fileSizeCache.Add(entry.fileID, entry.length);
                        }

                        break;
                    }

                    // Subdirectory entry
                    case 0x01 when offset + 48 <= NODE_NKEYS_OFFSET:
                    {
                        var entry = new CatalogEntry
                        {
                            key_length     = buf[offset],
                            parentID       = BigEndianBitConverter.ToUInt16(buf, offset + 0x01),
                            filename       = new byte[E_NAME],
                            terminator     = buf[offset                                 + 0x23],
                            entry_type     = buf[offset                                 + 0x24],
                            entry_type_pad = buf[offset                                 + 0x25],
                            fileID         = BigEndianBitConverter.ToInt16(buf, offset  + 0x26),
                            dtc            = BigEndianBitConverter.ToUInt32(buf, offset + 0x28),
                            dtm            = BigEndianBitConverter.ToUInt32(buf, offset + 0x2C)
                        };

                        Array.Copy(buf, offset + 0x03, entry.filename, 0, E_NAME);

                        if(_directoryDtcCache.ContainsKey(entry.fileID)) break;

                        _directoryDtcCache.Add(entry.fileID, DateHandlers.LisaToDateTime(entry.dtc));
                        _catalogCache.Add(entry);

                        break;
                    }

                    // Thread records and anything else carry no entry to list
                }
            }
        }

        return ErrorNumber.NoError;
    }

    /// <summary>Reads the leftmost leaf of the catalog B-tree, descending from the root node in the MDDF</summary>
    /// <returns>The leaf node, or <c>null</c> if the tree cannot be followed.</returns>
    byte[] FindFirstCatalogLeaf()
    {
        ulong page = _mddf.root_page;

        // Lisa OS keeps a path of at most 16 nodes
        for(var depth = 0; depth < 16; depth++)
        {
            ulong sector = page + _mddf.mddf_block + _volumePrefix;

            if(sector + NODE_BLOCKS > _device.Info.Sectors) return null;

            if(ReadLisaSectorTag(sector, out byte[] tag) != ErrorNumber.NoError) return null;

            DecodeTag(tag, out LisaTag.PriamTag nodeTag);

            if(nodeTag.FileId != FILEID_CATALOG) return null;

            if(ReadLisaSectors(sector, NODE_BLOCKS, out byte[] node) != ErrorNumber.NoError) return null;

            if(node[NODE_KIND_OFFSET] == NODE_KIND_LEAF) return node;

            if(BigEndianBitConverter.ToUInt16(node, NODE_NKEYS_OFFSET) == 0) return null;

            // Index records start with the page of the node they lead to
            int offset = BigEndianBitConverter.ToUInt16(node, NODE_OFFSETS_OFFSET);

            if(offset + 4 > NODE_NKEYS_OFFSET) return null;

            page = BigEndianBitConverter.ToUInt32(node, offset);
        }

        return null;
    }

    ErrorNumber StatDir(short dirId, out FileEntryInfo stat)
    {
        stat = null;

        if(!_mounted) return ErrorNumber.AccessDenied;

        stat = new FileEntryInfo
        {
            Attributes = FileAttributes.Directory,
            Inode      = FILEID_CATALOG,
            Mode       = 0x16D,
            Links      = 0,
            UID        = 0,
            GID        = 0,
            DeviceNo   = 0,
            Length     = 0,
            BlockSize  = _mddf.datasize,
            Blocks     = 0
        };

        if(_officeNamespace)
        {
            if(dirId < 0 || dirId >= _officeDirs.Count) return ErrorNumber.NoSuchFile;

            OfficeNode dir = _officeDirs[dirId];

            stat.Inode = (ulong)dirId;

            if(dir.Created != default) stat.CreationTime = dir.Created;

            if(dir.Modified != default) stat.LastWriteTime = dir.Modified;

            return ErrorNumber.NoError;
        }

        _directoryDtcCache.TryGetValue(dirId, out DateTime tmp);
        stat.CreationTime = tmp;

        return ErrorNumber.NoError;
    }

#region IReadOnlyFilesystem Members

    /// <inheritdoc />
    public ErrorNumber ReadLink(string path, out string dest)
    {
        dest = null;

        // LisaFS does not support symbolic links (afaik)
        return ErrorNumber.NotSupported;
    }

    /// <inheritdoc />
    public ErrorNumber OpenDir(string path, out IDirNode node)
    {
        node = null;
        ErrorNumber error = LookupFileId(path, out short fileId, out bool isDir);

        if(error != ErrorNumber.NoError) return error;

        if(!isDir) return ErrorNumber.NotDirectory;

        /*List<CatalogEntry> catalog;
        error = ReadCatalog(fileId, out catalog);
        if(error != ErrorNumber.NoError)
            return error;*/

        ReadDir(fileId, out List<string> contents);

        // On debug add system files as readable files
        // Syntax similar to NTFS
        if(_debug && fileId == DIRID_ROOT)
        {
            contents.Add("$MDDF");
            contents.Add("$Boot");
            contents.Add("$Loader");
            contents.Add("$Bitmap");
            contents.Add("$S-Record");
            contents.Add("$");
        }

        contents.Sort(StringComparer.Ordinal);

        node = new LisaDirNode
        {
            Path     = path,
            Contents = contents.ToArray(),
            Position = 0
        };

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadDir(IDirNode node, out string filename)
    {
        filename = null;

        if(!_mounted) return ErrorNumber.AccessDenied;

        if(node is not LisaDirNode mynode) return ErrorNumber.InvalidArgument;

        if(mynode.Position < 0) return ErrorNumber.InvalidArgument;

        if(mynode.Position >= mynode.Contents.Length) return ErrorNumber.NoError;

        filename = mynode.Contents[mynode.Position++];

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber CloseDir(IDirNode node)
    {
        if(node is not LisaDirNode mynode) return ErrorNumber.InvalidArgument;

        mynode.Position = -1;
        mynode.Contents = null;

        return ErrorNumber.NoError;
    }

#endregion
}