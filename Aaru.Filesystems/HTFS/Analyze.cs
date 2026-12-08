// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Analyze.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : SCO High Throughput File System plugin.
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
public sealed partial class HTFS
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

            DirectoryEntry root = new()
            {
                Number = ROOT_INODE,
                Inode  = _rootInode
            };

            return FindAffectedFiles("/", root, extents, files, updateProgress, pulseProgress, []);
        }
        finally
        {
            endProgress?.Invoke();
        }
    }

#endregion

    /// <summary>Finds the files of a directory, and of its subdirectories, that use any of the sectors</summary>
    /// <param name="path">Path of the directory</param>
    /// <param name="directory">Entry of the directory</param>
    /// <param name="extents">Sectors, sorted and merged</param>
    /// <param name="files">Files found</param>
    /// <param name="updateProgress">Progress indicator</param>
    /// <param name="pulseProgress">Progress indicator for when the total is not known</param>
    /// <param name="visited">Directory inodes being traversed, to stop on loops</param>
    /// <returns>Error number</returns>
    ErrorNumber FindAffectedFiles(string path, DirectoryEntry directory, IReadOnlyList<(ulong Start, ulong End)> extents,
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
            string         childPath = path == "/" ? "/" + children[i].Key : path + "/" + children[i].Key;
            DirectoryEntry child     = children[i].Value;

            updateProgress?.Invoke(childPath, i + 1, children.Length);

            switch(GetFileType(child.Inode))
            {
                case FileType.Directory:
                    errno = FindAffectedFiles(childPath, child, extents, files, updateProgress, pulseProgress,
                                              visited);

                    if(errno != ErrorNumber.NoError) return errno;

                    break;
                case FileType.Regular:
                case FileType.Symlink:
                    AddAffectedFile(childPath, child, extents, files);

                    break;

                // Devices and pipes keep no data, the block addresses of a device hold its number
            }
        }

        visited.Remove(directory.Number);

        return ErrorNumber.NoError;
    }

    /// <summary>Adds a file to the list if it uses any of the sectors</summary>
    /// <param name="path">Path of the file</param>
    /// <param name="entry">Entry of the file</param>
    /// <param name="extents">Sectors, sorted and merged</param>
    /// <param name="files">Files found</param>
    void AddAffectedFile(string path, DirectoryEntry entry, IReadOnlyList<(ulong Start, ulong End)> extents,
                         List<FileSectorInfo> files)
    {
        uint size = entry.Inode.di_size;

        if(size == 0) return;

        List<(ulong Start, ulong End)> overlaps = [];

        // Short symbolic link targets are kept in the block addresses of the inode
        if(GetFileType(entry.Inode) == FileType.Symlink && size < FAST_SYMLINK_SIZE)
            AddByteRangeOverlaps(InodeOffset(entry.Number) + INODE_ADDRESSES_OFFSET, size, extents, overlaps);
        else
        {
            // A broken file is skipped, so the rest of the volume can still be analyzed
            ErrorNumber errno = GetBlocks(entry.Inode, out uint[] blocks);

            if(errno != ErrorNumber.NoError)
            {
                AaruLogging.Debug(MODULE_NAME, "Error finding the blocks of \"{0}\": {1}", path, errno);

                return;
            }

            ulong remaining = size;

            foreach(uint block in blocks)
            {
                ulong length = Math.Min(_blockSize, remaining);

                // Holes use no sectors
                if(block != 0) AddByteRangeOverlaps((ulong)block * _blockSize, length, extents, overlaps);

                remaining -= length;
            }
        }

        if(overlaps.Count == 0) return;

        files.Add(new FileSectorInfo
        {
            Path            = path,
            Inode           = entry.Number,
            AffectedSectors = NormalizeExtents(overlaps)
        });
    }

    /// <summary>Gets where an inode is in the volume</summary>
    /// <param name="number">Inode number</param>
    /// <returns>Offset in bytes from the start of the partition</returns>
    ulong InodeOffset(uint number)
    {
        ulong position = number + 2 * _inodesPerBlock - 1;

        return position / _inodesPerBlock * _blockSize + position % _inodesPerBlock * INODE_SIZE;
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