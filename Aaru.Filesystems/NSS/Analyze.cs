// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Analyze.cs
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
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;
using Aaru.Logging;

namespace Aaru.Filesystems;

/// <inheritdoc />
public sealed partial class NSS
{
#region IReadOnlyFilesystem Members

    /// <inheritdoc />
    public ErrorNumber GetFilesWithAffectedSectors(IEnumerable<(ulong Start, ulong End)> sectorExtents,
                                                   out List<FileSectorInfo>              files,
                                                   InitProgressHandler                   initProgress   = null,
                                                   UpdateProgressHandler                 updateProgress = null,
                                                   PulseProgressHandler                  pulseProgress  = null,
                                                   EndProgressHandler                    endProgress    = null)
    {
        files = [];

        if(!_mounted) return ErrorNumber.AccessDenied;

        if(sectorExtents is null) return ErrorNumber.InvalidArgument;

        List<(ulong Start, ulong End)> extents = NormalizeExtents(sectorExtents);

        if(extents.Count == 0) return ErrorNumber.NoError;

        try
        {
            initProgress?.Invoke();

            ErrorNumber errno = GetBeast(ZID_ROOT, out Beast root);

            if(errno != ErrorNumber.NoError) return errno;

            AddAffectedStreams("/", root, extents, files);

            return FindAffectedFiles("/", root.Zid, extents, files, updateProgress, pulseProgress, []);
        }
        finally
        {
            endProgress?.Invoke();
        }
    }

#endregion

    /// <summary>Finds the files of a directory, and of its subdirectories, that use any of the sectors</summary>
    /// <param name="path">Path of the directory</param>
    /// <param name="zid">Zid of the directory</param>
    /// <param name="extents">Sectors, sorted and merged</param>
    /// <param name="files">Files found</param>
    /// <param name="updateProgress">Progress indicator</param>
    /// <param name="pulseProgress">Progress indicator for when the total is not known</param>
    /// <param name="visited">Directories being traversed, to stop on loops</param>
    /// <returns>Error number</returns>
    ErrorNumber FindAffectedFiles(string path, ulong zid, IReadOnlyList<(ulong Start, ulong End)> extents,
                                  List<FileSectorInfo> files, UpdateProgressHandler updateProgress,
                                  PulseProgressHandler pulseProgress, HashSet<ulong> visited)
    {
        pulseProgress?.Invoke(path);

        if(!visited.Add(zid)) return ErrorNumber.InvalidArgument;

        ErrorNumber errno = LoadDirectory(zid, out Dictionary<string, ulong> entries);

        if(errno != ErrorNumber.NoError) return errno;

        KeyValuePair<string, ulong>[] children = entries.OrderBy(static e => e.Key, StringComparer.Ordinal).ToArray();

        for(int i = 0; i < children.Length; i++)
        {
            string childPath = path == "/" ? "/" + children[i].Key : path + "/" + children[i].Key;

            updateProgress?.Invoke(childPath, i + 1, children.Length);

            // A broken entry is skipped, so the rest of the volume can still be analyzed
            if(GetBeast(children[i].Value, out Beast child) != ErrorNumber.NoError)
            {
                AaruLogging.Debug(MODULE_NAME, "Error reading the beast of \"{0}\"", childPath);

                continue;
            }

            AddAffectedStreams(childPath, child, extents, files);

            if(!child.Attributes.HasFlag(Attributes.Directory)) continue;

            errno = FindAffectedFiles(childPath, child.Zid, extents, files, updateProgress, pulseProgress, visited);

            if(errno != ErrorNumber.NoError) return errno;
        }

        visited.Remove(zid);

        return ErrorNumber.NoError;
    }

    /// <summary>Adds the data, data streams and extended attributes of an entry that use any of the sectors</summary>
    /// <param name="path">Path of the entry</param>
    /// <param name="beast">Beast of the entry</param>
    /// <param name="extents">Sectors, sorted and merged</param>
    /// <param name="files">Files found</param>
    void AddAffectedStreams(string path, Beast beast, IReadOnlyList<(ulong Start, ulong End)> extents,
                            List<FileSectorInfo> files)
    {
        if(!beast.Attributes.HasFlag(Attributes.Directory)) AddAffectedStream(path, null, beast, extents, files);

        foreach(NameRecord record in GetNames(beast.Zid))
        {
            string streamName;

            switch(record.NameType)
            {
                case NameType.DataStream:
                    streamName = record.Name == RESOURCE_FORK_STREAM ? Xattrs.XATTR_APPLE_RESOURCE_FORK
                                                                     : STREAM_XATTR_PREFIX + record.Name;

                    break;
                case NameType.ExtendedAttribute:
                    streamName = Os2Ea.ToXattr(record.Name);

                    break;
                default:
                    continue;
            }

            if(GetBeast(record.Zid, out Beast stream) != ErrorNumber.NoError)
            {
                AaruLogging.Debug(MODULE_NAME, "Error reading stream \"{0}\" of \"{1}\"", streamName, path);

                continue;
            }

            AddAffectedStream(path, streamName, stream, extents, files);
        }
    }

    /// <summary>Adds a stream of a file to the list if it uses any of the sectors</summary>
    /// <param name="path">Path of the file</param>
    /// <param name="streamName">Name of the stream, <c>null</c> for the data</param>
    /// <param name="beast">Beast with the data</param>
    /// <param name="extents">Sectors, sorted and merged</param>
    /// <param name="files">Files found</param>
    void AddAffectedStream(string path, string streamName, Beast beast, IReadOnlyList<(ulong Start, ulong End)> extents,
                           List<FileSectorInfo> files)
    {
        Beast data = beast;

        // Compressed data is in its own beast, and all of it is needed to expand any part
        if(beast.CompressionZid != 0 && GetBeast(beast.CompressionZid, out Beast compressed) == ErrorNumber.NoError)
            data = compressed;

        if(data.Size == 0) return;

        if(GetRuns(data, out List<Extent> runs) != ErrorNumber.NoError)
        {
            AaruLogging.Debug(MODULE_NAME, "Error finding the extents of \"{0}\"", path);

            return;
        }

        ulong blocks = (data.Size + BLOCK_SIZE - 1) / BLOCK_SIZE;

        List<(ulong Start, ulong End)> overlaps = [];

        foreach(Extent run in runs)
        {
            // Holes use no sectors, and blocks after the end of the data are not part of it
            if(run.Block == 0 || run.Start >= blocks) continue;

            ulong count = Math.Min(run.End, blocks) - run.Start;

            AddByteRangeOverlaps(_poolOffset + (ulong)run.Block * BLOCK_SIZE, count * BLOCK_SIZE, extents, overlaps);
        }

        if(overlaps.Count == 0) return;

        files.Add(new FileSectorInfo
        {
            Path            = path,
            Stream          = streamName,
            Inode           = beast.Zid,
            AffectedSectors = NormalizeExtents(overlaps)
        });
    }

    /// <summary>Gets all the extents of the data of a beast, from the beast and from its file map tree</summary>
    /// <param name="beast">Beast</param>
    /// <param name="runs">Extents</param>
    /// <returns>Error number</returns>
    ErrorNumber GetRuns(Beast beast, out List<Extent> runs)
    {
        runs = [..beast.Extents];

        return beast.FileMapRoot == 0 ? ErrorNumber.NoError : AddTreeRuns(beast.FileMapRoot, runs, 0, []);
    }

    /// <summary>Adds the extents of a file map tree node and its children</summary>
    /// <param name="node">Pool block of the node</param>
    /// <param name="runs">Extents</param>
    /// <param name="depth">Depth of the node</param>
    /// <param name="visited">Nodes already read, to stop on loops</param>
    /// <returns>Error number</returns>
    ErrorNumber AddTreeRuns(uint node, List<Extent> runs, int depth, HashSet<uint> visited)
    {
        if(depth >= MAX_TREE_DEPTH || !visited.Add(node)) return ErrorNumber.InvalidArgument;

        ErrorNumber errno = ReadBlock(node, out byte[] data);

        if(errno != ErrorNumber.NoError) return errno;

        uint magic = BitConverter.ToUInt32(data, 0);

        if(magic != FMAP_ROOT_MAGIC && magic != FMAP_BRANCH_MAGIC && magic != FMAP_LEAF_MAGIC)
            return ErrorNumber.InvalidArgument;

        bool   leaf    = (BitConverter.ToUInt16(data, 4) & 1) != 0;
        ushort records = BitConverter.ToUInt16(data, 6);
        ulong  start   = BitConverter.ToUInt32(data, FMAP_NODE_START);

        for(int i = 0; i < records; i++)
        {
            int entry = FMAP_NODE_ENTRIES + i * 8;

            if(entry + 8 > data.Length) break;

            uint end   = BitConverter.ToUInt32(data, entry);
            uint block = BitConverter.ToUInt32(data, entry + 4);

            if(leaf)
            {
                if(end > start) runs.Add(new Extent(start, end, block));
            }
            else
            {
                errno = AddTreeRuns(block, runs, depth + 1, visited);

                if(errno != ErrorNumber.NoError) return errno;
            }

            start = end;
        }

        return ErrorNumber.NoError;
    }

    /// <summary>Adds the sectors of a range of bytes of the partition that are in the requested sectors</summary>
    /// <param name="offset">Offset in bytes from the start of the partition</param>
    /// <param name="length">Length in bytes</param>
    /// <param name="extents">Sectors, sorted and merged</param>
    /// <param name="overlaps">Sectors of the range that are in <paramref name="extents" /></param>
    void AddByteRangeOverlaps(ulong offset, ulong length, IReadOnlyList<(ulong Start, ulong End)> extents,
                              List<(ulong Start, ulong End)> overlaps)
    {
        if(length == 0) return;

        ulong sectorSize = _imagePlugin.Info.SectorSize;
        ulong first      = _partition.Start + offset / sectorSize;
        ulong last       = _partition.Start + (offset + length - 1) / sectorSize;

        foreach((ulong Start, ulong End) extent in extents)
        {
            if(extent.End < first || extent.Start > last) continue;

            overlaps.Add((Math.Max(first, extent.Start), Math.Min(last, extent.End)));
        }
    }

    /// <summary>Sorts sector extents and merges the ones that overlap or touch</summary>
    /// <param name="extents">Sector extents, inclusive</param>
    /// <returns>The sorted and merged extents</returns>
    static List<(ulong Start, ulong End)> NormalizeExtents(IEnumerable<(ulong Start, ulong End)> extents)
    {
        List<(ulong Start, ulong End)> sorted = extents.Where(static e => e.End >= e.Start)
                                                       .OrderBy(static e => e.Start)
                                                       .ThenBy(static e => e.End)
                                                       .ToList();

        List<(ulong Start, ulong End)> merged = [];

        foreach((ulong Start, ulong End) extent in sorted)
        {
            if(merged.Count > 0 && extent.Start <= merged[^1].End + 1)
            {
                merged[^1] = (merged[^1].Start, Math.Max(merged[^1].End, extent.End));

                continue;
            }

            merged.Add(extent);
        }

        return merged;
    }
}