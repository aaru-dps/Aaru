// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Analyze.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : JXFileSystem plugin.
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
using Aaru.Helpers;
using Aaru.Logging;

namespace Aaru.Filesystems;

/// <inheritdoc />
public sealed partial class JXFS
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

            return FindAffectedFiles("/", _rootEntry.Node, extents, files, updateProgress, pulseProgress, []);
        }
        finally
        {
            endProgress?.Invoke();
        }
    }

#endregion

    /// <summary>Finds the files of a directory, and of its subdirectories, that use any of the sectors</summary>
    /// <param name="path">Path of the directory</param>
    /// <param name="directory">Node of the directory</param>
    /// <param name="extents">Sectors, sorted and merged</param>
    /// <param name="files">Files found</param>
    /// <param name="updateProgress">Progress indicator</param>
    /// <param name="pulseProgress">Progress indicator for when the total is not known</param>
    /// <param name="visited">Directory nodes being traversed, to stop on loops</param>
    /// <returns>Error number</returns>
    ErrorNumber FindAffectedFiles(string path, Node directory, IReadOnlyList<(ulong Start, ulong End)> extents,
                                  List<FileSectorInfo> files, UpdateProgressHandler updateProgress,
                                  PulseProgressHandler pulseProgress, HashSet<uint> visited)
    {
        pulseProgress?.Invoke(path);

        if(!visited.Add(directory.Number)) return ErrorNumber.InvalidArgument;

        ErrorNumber errno = LoadDirectory(directory, out Dictionary<string, DirectoryEntry> entries);

        if(errno != ErrorNumber.NoError) return errno;

        KeyValuePair<string, DirectoryEntry>[] children =
            entries.OrderBy(static e => e.Key, StringComparer.Ordinal).ToArray();

        for(int i = 0; i < children.Length; i++)
        {
            string childPath = path == "/" ? "/" + children[i].Key : path + "/" + children[i].Key;
            Node   child     = children[i].Value.Node;

            updateProgress?.Invoke(childPath, i + 1, children.Length);

            if((child.Flags & NodeFlags.Directory) != 0)
            {
                errno = FindAffectedFiles(childPath, child, extents, files, updateProgress, pulseProgress, visited);

                if(errno != ErrorNumber.NoError) return errno;

                continue;
            }

            // The pointer of a soft link is the block in :misc: that holds its target, it owns no data
            if((child.Flags & NodeFlags.SoftLink) != 0) continue;

            AddAffectedFile(childPath, child, extents, files);
        }

        visited.Remove(directory.Number);

        return ErrorNumber.NoError;
    }

    /// <summary>Adds a file to the list if it uses any of the sectors</summary>
    /// <param name="path">Path of the file</param>
    /// <param name="node">Node of the file</param>
    /// <param name="extents">Sectors, sorted and merged</param>
    /// <param name="files">Files found</param>
    void AddAffectedFile(string path, Node node, IReadOnlyList<(ulong Start, ulong End)> extents,
                         List<FileSectorInfo> files)
    {
        if(node.Size == 0) return;

        List<(ulong Start, ulong End)> overlaps = [];

        // A broken file is skipped, so the rest of the volume can still be analyzed
        ErrorNumber errno = IsSmallFile(node)
                                ? AddSmallFileOverlaps(node, extents, overlaps)
                                : AddExtentFileOverlaps(node, extents, overlaps);

        if(errno != ErrorNumber.NoError)
        {
            AaruLogging.Debug(MODULE_NAME, "Error finding the blocks of \"{0}\": {1}", path, errno);

            return;
        }

        if(overlaps.Count == 0) return;

        files.Add(new FileSectorInfo
        {
            Path            = path,
            Inode           = node.Number,
            AffectedSectors = NormalizeExtents(overlaps)
        });
    }

    /// <summary>Finds the sectors of a small file, whose data blocks are chained in <c>:misc:</c></summary>
    /// <param name="node">Node of the file</param>
    /// <param name="extents">Sectors, sorted and merged</param>
    /// <param name="overlaps">Sectors of the file that are in <paramref name="extents" /></param>
    /// <returns>Error number</returns>
    ErrorNumber AddSmallFileOverlaps(Node node, IReadOnlyList<(ulong Start, ulong End)> extents,
                                     List<(ulong Start, ulong End)> overlaps)
    {
        ulong payload  = _blockSize - DATA_HEADER_SIZE;
        ulong blocks   = (node.Size + payload - 1) / payload;
        uint  relative = FirstDataBlock(node);

        for(ulong i = 0; i < blocks; i++)
        {
            if(relative == 0) return ErrorNumber.InvalidArgument;

            ErrorNumber errno = MapBlock(_miscFile, relative, out ulong block);

            if(errno != ErrorNumber.NoError) return errno;

            // Data blocks are checksummed as a whole, so all of the block is needed to read any of its data
            AddByteRangeOverlaps(block * _blockSize, _blockSize, extents, overlaps);

            if(i + 1 == blocks) break;

            errno = ReadSystemFileBlock(_miscFile, relative, DATA_ID, out byte[] data);

            if(errno != ErrorNumber.NoError) return errno;

            relative = BigEndianBitConverter.ToUInt32(data, DATA_NEXT_OFFSET);
        }

        return ErrorNumber.NoError;
    }

    /// <summary>Finds the sectors of a file that keeps its data in extents</summary>
    /// <param name="node">Node of the file</param>
    /// <param name="extents">Sectors, sorted and merged</param>
    /// <param name="overlaps">Sectors of the file that are in <paramref name="extents" /></param>
    /// <returns>Error number</returns>
    ErrorNumber AddExtentFileOverlaps(Node node, IReadOnlyList<(ulong Start, ulong End)> extents,
                                      List<(ulong Start, ulong End)> overlaps)
    {
        ErrorNumber errno = GetExtents(node, out List<Extent> fileExtents);

        if(errno != ErrorNumber.NoError) return errno;

        // Extents are allocated in units of 128 blocks, only the bytes up to the size of the file hold data
        ulong remaining = node.Size;

        foreach(Extent extent in fileExtents)
        {
            if(remaining == 0) break;

            ulong length = Math.Min(extent.Blocks * _blockSize, remaining);

            AddByteRangeOverlaps(extent.Start * _blockSize, length, extents, overlaps);

            remaining -= length;
        }

        return remaining == 0 ? ErrorNumber.NoError : ErrorNumber.InvalidArgument;
    }

    /// <summary>Adds the sectors of a range of bytes of the volume that are in the requested sectors</summary>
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