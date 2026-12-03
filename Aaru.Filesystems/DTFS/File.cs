// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : File.cs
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
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Logging;

namespace Aaru.Filesystems;

/// <inheritdoc />
public sealed partial class DTFS
{
    /// <inheritdoc />
    public ErrorNumber Stat(string path, out FileEntryInfo stat)
    {
        stat = null;

        if(!_mounted) return ErrorNumber.AccessDenied;

        ErrorNumber errno = GetEntry(path, out DirectoryEntry entry);

        if(errno != ErrorNumber.NoError) return errno;

        stat = DnodeToEntryInfo(entry.Dtno, entry.Dnode);

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadLink(string path, out string dest)
    {
        dest = null;

        if(!_mounted) return ErrorNumber.AccessDenied;

        ErrorNumber errno = GetEntry(path, out DirectoryEntry entry);

        if(errno != ErrorNumber.NoError) return errno;

        if(GetFileType(entry.Dnode) != FileType.Symlink) return ErrorNumber.InvalidArgument;

        int size = entry.Dnode.od_size;

        if(size < 0) return ErrorNumber.InvalidArgument;

        // Short targets are kept in the dnode, longer ones are stored as file data
        if(size <= INLINE_SYMLINK_SIZE)
        {
            dest = _encoding.GetString(entry.Dnode.od_data, 0, size);

            return ErrorNumber.NoError;
        }

        errno = ReadWholeFile(entry.Dnode, out byte[] data);

        if(errno != ErrorNumber.NoError) return errno;

        dest = _encoding.GetString(data);

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber OpenFile(string path, out IFileNode node)
    {
        node = null;

        if(!_mounted) return ErrorNumber.AccessDenied;

        ErrorNumber errno = GetEntry(path, out DirectoryEntry entry);

        if(errno != ErrorNumber.NoError) return errno;

        switch(GetFileType(entry.Dnode))
        {
            case FileType.Directory:
                return ErrorNumber.IsDirectory;
            case FileType.Regular:
                break;
            default:
                return ErrorNumber.InvalidArgument;
        }

        errno = BuildPages(entry.Dnode, out Dictionary<long, List<Segment>> pages);

        if(errno != ErrorNumber.NoError) return errno;

        node = new DtfsFileNode
        {
            Path       = path,
            Length     = entry.Dnode.od_size < 0 ? 0 : entry.Dnode.od_size,
            Offset     = 0,
            Pages      = pages,
            CachedPage = -1
        };

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber CloseFile(IFileNode node)
    {
        if(node is not DtfsFileNode fileNode) return ErrorNumber.InvalidArgument;

        fileNode.Pages      = null;
        fileNode.PageData   = null;
        fileNode.CachedPage = -1;

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadFile(IFileNode node, long length, byte[] buffer, out long read)
    {
        read = 0;

        if(!_mounted) return ErrorNumber.AccessDenied;

        if(node is not DtfsFileNode fileNode) return ErrorNumber.InvalidArgument;

        if(buffer is null || length < 0 || buffer.Length < length) return ErrorNumber.InvalidArgument;

        if(fileNode.Offset >= fileNode.Length) return ErrorNumber.NoError;

        if(length > fileNode.Length - fileNode.Offset) length = fileNode.Length - fileNode.Offset;

        while(read < length)
        {
            long page   = fileNode.Offset & ~(long)(PAGE_SIZE - 1);
            int  inPage = (int)(fileNode.Offset - page);
            int  toCopy = (int)Math.Min(PAGE_SIZE - inPage, length - read);

            if(fileNode.CachedPage != page)
            {
                ErrorNumber errno = ReadPage(fileNode.Pages, page, out byte[] data);

                if(errno != ErrorNumber.NoError)
                {
                    AaruLogging.Debug(MODULE_NAME, "Error reading page at {0} of \"{1}\": {2}", page, fileNode.Path,
                                      errno);

                    return errno;
                }

                fileNode.PageData   = data;
                fileNode.CachedPage = page;
            }

            Array.Copy(fileNode.PageData, inPage, buffer, read, toCopy);

            read            += toCopy;
            fileNode.Offset += toCopy;
        }

        return ErrorNumber.NoError;
    }

    /// <summary>Groups the segments of a file by the page they belong to</summary>
    /// <param name="dnode">Dnode of the file</param>
    /// <param name="pages">Segments by page offset</param>
    /// <returns>Error number</returns>
    ErrorNumber BuildPages(Dnode dnode, out Dictionary<long, List<Segment>> pages)
    {
        pages = null;

        ErrorNumber errno = GetSegments(dnode, out List<Segment> segments);

        if(errno != ErrorNumber.NoError) return errno;

        pages = new Dictionary<long, List<Segment>>();

        foreach(Segment segment in segments)
        {
            if(segment.Offset < 0) continue;

            long page = segment.Offset & ~(long)(PAGE_SIZE - 1);

            if(!pages.TryGetValue(page, out List<Segment> list))
            {
                list        = [];
                pages[page] = list;
            }

            list.Add(segment);
        }

        return ErrorNumber.NoError;
    }

    /// <summary>Reads a page of file data</summary>
    /// <param name="pages">Segments of the file by page offset</param>
    /// <param name="page">Offset of the page</param>
    /// <param name="data">Page contents, missing data reads as zeroes</param>
    /// <returns>Error number</returns>
    ErrorNumber ReadPage(Dictionary<long, List<Segment>> pages, long page, out byte[] data)
    {
        data = new byte[PAGE_SIZE];

        if(!pages.TryGetValue(page, out List<Segment> segments)) return ErrorNumber.NoError;

        int first = 0;

        // A compressed page is one LZW stream spread over the stored bytes of its segments
        if(segments[0].IsCompressed)
        {
            int compressed = 0;
            int expected   = 0;

            while(compressed < segments.Count && segments[compressed].IsCompressed)
            {
                expected += (int)Math.Min(segments[compressed].Uncompressed, PAGE_SIZE);
                compressed++;
            }

            byte[][] streams = new byte[compressed][];
            int[]    lengths = new int[compressed];

            for(int i = 0; i < compressed; i++)
            {
                Segment segment = segments[i];

                if(segment.Blocks == 0) return ErrorNumber.InvalidArgument;

                ErrorNumber errno = ReadBlocks(segment.Address, segment.Blocks, out streams[i]);

                if(errno != ErrorNumber.NoError) return errno;

                lengths[i] = Math.Min(segment.Stored, streams[i].Length);
            }

            int start = (int)(segments[0].Offset - page);
            int got   = Expand(streams, lengths, data, start, Math.Min(expected, PAGE_SIZE - start));

            if(got != Math.Min(expected, PAGE_SIZE - start))
                AaruLogging.Debug(MODULE_NAME, "Page at {0} expanded to {1} bytes instead of {2}", page, got, expected);

            first = compressed;
        }

        // Stored segments, the uncompressed length is 0 when the whole blocks hold data
        for(int i = first; i < segments.Count; i++)
        {
            Segment segment = segments[i];
            int     start   = (int)(segment.Offset - page);
            int     size    = segment.Uncompressed != 0 ? (int)segment.Uncompressed : segment.Blocks * BLOCK_SIZE;

            if(size > PAGE_SIZE - start) size = PAGE_SIZE - start;

            if(size <= 0 || segment.Blocks == 0) continue;

            ErrorNumber errno = ReadBlocks(segment.Address, segment.Blocks, out byte[] stored);

            if(errno != ErrorNumber.NoError) return errno;

            Array.Copy(stored, 0, data, start, Math.Min(size, stored.Length));
        }

        return ErrorNumber.NoError;
    }

    /// <summary>Reads all the data of a file</summary>
    /// <param name="dnode">Dnode of the file</param>
    /// <param name="data">File contents</param>
    /// <returns>Error number</returns>
    ErrorNumber ReadWholeFile(Dnode dnode, out byte[] data)
    {
        data = null;

        if(dnode.od_size < 0) return ErrorNumber.InvalidArgument;

        ErrorNumber errno = BuildPages(dnode, out Dictionary<long, List<Segment>> pages);

        if(errno != ErrorNumber.NoError) return errno;

        data = new byte[dnode.od_size];

        for(long page = 0; page < data.Length; page += PAGE_SIZE)
        {
            errno = ReadPage(pages, page, out byte[] pageData);

            if(errno != ErrorNumber.NoError) return errno;

            Array.Copy(pageData, 0, data, page, Math.Min(PAGE_SIZE, data.Length - page));
        }

        return ErrorNumber.NoError;
    }
}