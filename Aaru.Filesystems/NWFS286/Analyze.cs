// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Analyze.cs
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
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;

namespace Aaru.Filesystems;

/// <inheritdoc />
public sealed partial class NWFS286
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

            return FindAffectedFiles("/", ROOT_ENTRY, extents, files, updateProgress, pulseProgress, 0);
        }
        finally
        {
            endProgress?.Invoke();
        }
    }

#endregion

    /// <summary>Finds the files of a directory, and of its subdirectories, that use any of the sectors</summary>
    /// <param name="path">Path of the directory</param>
    /// <param name="number">Entry number of the directory</param>
    /// <param name="extents">Sectors, sorted and merged</param>
    /// <param name="files">Files found</param>
    /// <param name="updateProgress">Progress indicator</param>
    /// <param name="pulseProgress">Progress indicator for when the total is not known</param>
    /// <param name="depth">Depth of the directory, to stop on loops</param>
    /// <returns>Error number</returns>
    ErrorNumber FindAffectedFiles(string path, uint number, IReadOnlyList<(ulong Start, ulong End)> extents,
                                  List<FileSectorInfo> files, UpdateProgressHandler updateProgress,
                                  PulseProgressHandler pulseProgress, int depth)
    {
        pulseProgress?.Invoke(path);

        // The directory is a flat array, a chain of parents longer than its entries is a loop
        if(depth > _entries.Count) return ErrorNumber.InvalidArgument;

        KeyValuePair<string, Entry>[] children =
            GetDirectory(number).OrderBy(static e => e.Key, StringComparer.Ordinal).ToArray();

        for(int i = 0; i < children.Length; i++)
        {
            string childPath = path == "/" ? "/" + children[i].Key : path + "/" + children[i].Key;
            Entry  child     = children[i].Value;

            updateProgress?.Invoke(childPath, i + 1, children.Length);

            if(child.IsDirectory)
            {
                ErrorNumber errno = FindAffectedFiles(childPath, child.Number, extents, files, updateProgress,
                                                      pulseProgress, depth + 1);

                if(errno != ErrorNumber.NoError) return errno;

                continue;
            }

            AddAffectedStream(childPath, null, child.Number, child.Number, extents, files);

            if(child.ResourceForkEntry != 0)
            {
                AddAffectedStream(childPath, Xattrs.XATTR_APPLE_RESOURCE_FORK, child.Number,
                                  child.ResourceForkEntry, extents, files);
            }
        }

        return ErrorNumber.NoError;
    }

    /// <summary>Adds a file, or its resource fork, to the list if it uses any of the sectors</summary>
    /// <param name="path">Path of the file</param>
    /// <param name="stream">Name of the stream, <c>null</c> for the data</param>
    /// <param name="number">Entry number of the file</param>
    /// <param name="streamEntry">Entry number of the directory entry of the stream</param>
    /// <param name="extents">Sectors, sorted and merged</param>
    /// <param name="files">Files found</param>
    void AddAffectedStream(string path, string stream, uint number, uint streamEntry,
                           IReadOnlyList<(ulong Start, ulong End)> extents, List<FileSectorInfo> files)
    {
        // A broken chain is skipped, so the rest of the volume can still be analyzed
        if(GetEntryStream(streamEntry, out DataStream data) != ErrorNumber.NoError) return;

        List<(ulong Start, ulong End)> overlaps = [];

        foreach(KeyValuePair<uint, ushort> block in data.Blocks)
        {
            long used = Math.Min(BLOCK_SIZE, data.Length - (long)block.Key * BLOCK_SIZE);

            // Chains can have one block more than the size needs
            if(used <= 0) continue;

            uint physical = _volume.Start + block.Value;

            if(_disk.Redirections.TryGetValue(physical, out uint moved)) physical = moved;

            ulong first = _disk.Base + (ulong)physical * SECTORS_PER_BLOCK;
            ulong last  = first + (ulong)((used + SECTOR_SIZE - 1) / SECTOR_SIZE) - 1;

            foreach((ulong Start, ulong End) extent in extents)
            {
                if(extent.End < first || extent.Start > last) continue;

                overlaps.Add((Math.Max(first, extent.Start), Math.Min(last, extent.End)));
            }
        }

        if(overlaps.Count == 0) return;

        files.Add(new FileSectorInfo
        {
            Path            = path,
            Stream          = stream,
            Inode           = number,
            AffectedSectors = NormalizeExtents(overlaps)
        });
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