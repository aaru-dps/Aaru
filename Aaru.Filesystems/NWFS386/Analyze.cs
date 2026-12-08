// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Analyze.cs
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
using System.Linq;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;

namespace Aaru.Filesystems;

/// <inheritdoc />
public sealed partial class NWFS386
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

            return TraverseDirectoryForAffectedSectors("/",
                                                       ROOT_DIRECTORY,
                                                       extents,
                                                       files,
                                                       updateProgress,
                                                       pulseProgress,
                                                       0);
        }
        finally
        {
            endProgress?.Invoke();
        }
    }

#endregion

    /// <summary>Finds the files of a directory, and of its subdirectories, that use any of the sectors</summary>
    /// <param name="path">Path of the directory</param>
    /// <param name="dirNo">Directory number of the directory</param>
    /// <param name="extents">Sectors, sorted and merged</param>
    /// <param name="files">Files found</param>
    /// <param name="updateProgress">Progress indicator</param>
    /// <param name="pulseProgress">Progress indicator for when the total is not known</param>
    /// <param name="depth">Depth of the directory, to stop on loops</param>
    /// <returns>Error number</returns>
    ErrorNumber TraverseDirectoryForAffectedSectors(string path, uint dirNo,
                                                    IReadOnlyList<(ulong Start, ulong End)> extents,
                                                    List<FileSectorInfo> files, UpdateProgressHandler updateProgress,
                                                    PulseProgressHandler pulseProgress, int depth)
    {
        pulseProgress?.Invoke(path);

        // A chain of parents longer than the entries is a loop
        if(depth > _entries.Count) return ErrorNumber.InvalidArgument;

        KeyValuePair<string, Entry>[] children =
            GetDirectory(dirNo).OrderBy(static e => e.Key, StringComparer.Ordinal).ToArray();

        for(int i = 0; i < children.Length; i++)
        {
            string childPath = path == "/" ? "/" + children[i].Key : path + "/" + children[i].Key;
            Entry  child     = children[i].Value;

            updateProgress?.Invoke(childPath, i + 1, children.Length);

            if(child.IsDirectory)
            {
                ErrorNumber errno = TraverseDirectoryForAffectedSectors(childPath,
                                                                        child.DirNo,
                                                                        extents,
                                                                        files,
                                                                        updateProgress,
                                                                        pulseProgress,
                                                                        depth + 1);

                if(errno != ErrorNumber.NoError) return errno;

                continue;
            }

            DosFileRecord file = GetRecord<DosFileRecord>(child.DirNo);

            AddAffectedStream(childPath,
                              null,
                              child.DirNo,
                              file.FirstBlock,
                              file.FileSize,
                              file.FileAttributes.HasFlag(NetWareAttributes.DataStreamIsCompressed),
                              extents,
                              files);

            if(!child.Records.TryGetValue(NameSpace.Mac, out uint macRecord)) continue;

            MacRecord mac = GetRecord<MacRecord>(macRecord);

            if(mac.ResourceFork == END_OF_CHAIN || mac.ResourceForkSize == 0) continue;

            // The compressed attribute of the Macintosh record is the one of the resource fork
            AddAffectedStream(childPath,
                              Xattrs.XATTR_APPLE_RESOURCE_FORK,
                              child.DirNo,
                              mac.ResourceFork,
                              mac.ResourceForkSize,
                              mac.FileAttributes.HasFlag(NetWareAttributes.DataStreamIsCompressed),
                              extents,
                              files);
        }

        return ErrorNumber.NoError;
    }

    /// <summary>Adds a data stream of a file to the list if it uses any of the sectors</summary>
    /// <param name="path">Path of the file</param>
    /// <param name="streamName">Name of the stream, <c>null</c> for the data</param>
    /// <param name="dirNo">Directory number of the file</param>
    /// <param name="head">First cluster of the stream</param>
    /// <param name="length">Size of the stream, expanded</param>
    /// <param name="compressed">Whether the stream is compressed</param>
    /// <param name="extents">Sectors, sorted and merged</param>
    /// <param name="files">Files found</param>
    void AddAffectedStream(string path, string streamName, uint dirNo, uint head, long length, bool compressed,
                           IReadOnlyList<(ulong Start, ulong End)> extents, List<FileSectorInfo> files)
    {
        if(head == END_OF_CHAIN || length <= 0) return;

        // A broken chain is skipped, so the rest of the volume can still be analyzed
        if(GetStream(head, length, out DataStream stream) != ErrorNumber.NoError) return;

        List<(ulong Start, ulong End)> overlaps = [];
        uint                           size     = _volume.ClusterSize;

        foreach(KeyValuePair<uint, uint> cluster in stream.Clusters)
        {
            // The size of a compressed stream on disk is not known, so all of its clusters are used
            long used = compressed ? size : Math.Min(size, length - (long)cluster.Key * size);

            // Chains can have clusters past the size
            if(used <= 0) continue;

            AddClusterOverlaps(cluster.Value, 0, (uint)used, extents, overlaps);
        }

        if(stream.Tail != 0) AddSuballocatedOverlaps(stream, length, compressed, extents, overlaps);

        if(overlaps.Count == 0) return;

        files.Add(new FileSectorInfo
        {
            Path            = path,
            Stream          = streamName,
            Inode           = dirNo,
            AffectedSectors = NormalizeExtents(overlaps)
        });
    }

    /// <summary>Adds the sectors of the suballocated block that ends a stream that overlap any of the extents</summary>
    /// <param name="stream">Data stream</param>
    /// <param name="length">Size of the stream, expanded</param>
    /// <param name="compressed">Whether the stream is compressed</param>
    /// <param name="extents">Sectors, sorted and merged</param>
    /// <param name="overlaps">Sectors found</param>
    void AddSuballocatedOverlaps(DataStream                              stream, long length, bool compressed,
                                 IReadOnlyList<(ulong Start, ulong End)> extents,
                                 List<(ulong Start, ulong End)>          overlaps)
    {
        // Blocks of the same size are kept together in the chain of their bin
        uint bin    = (stream.Tail & ~SUBALLOCATED) >> 24;
        uint number = stream.Tail & 0x00FFFFFF;

        if(bin == 0 || bin >= _bins.Length || _bins[bin] == 0) return;

        if(!_binChains.TryGetValue(bin, out Dictionary<uint, uint> chain))
        {
            if(GetStream(_bins[bin], 0, out DataStream binStream) != ErrorNumber.NoError) return;

            chain           = binStream.Clusters;
            _binChains[bin] = chain;
        }

        uint size = bin * SUBALLOC_UNIT;
        long used = compressed ? size : Math.Min(size, length - (long)stream.TailIndex * _volume.ClusterSize);

        if(used <= 0) return;

        ulong offset = (ulong)number * size;
        uint  done   = 0;

        // A block can start in a cluster and end in the next one
        while(done < used)
        {
            ulong position  = offset + done;
            uint  index     = (uint)(position / _volume.ClusterSize);
            uint  inCluster = (uint)(position % _volume.ClusterSize);
            uint  piece     = Math.Min((uint)used - done, _volume.ClusterSize - inCluster);

            if(!chain.TryGetValue(index, out uint cluster)) return;

            AddClusterOverlaps(cluster, inCluster, piece, extents, overlaps);

            done += piece;
        }
    }

    /// <summary>Adds the sectors of part of a cluster that overlap any of the extents</summary>
    /// <param name="cluster">Cluster</param>
    /// <param name="offset">Offset of the part in the cluster</param>
    /// <param name="length">Size of the part</param>
    /// <param name="extents">Sectors, sorted and merged</param>
    /// <param name="overlaps">Sectors found</param>
    void AddClusterOverlaps(uint cluster, uint offset, uint length, IReadOnlyList<(ulong Start, ulong End)> extents,
                            List<(ulong Start, ulong End)> overlaps)
    {
        if(cluster >= _volume.Entry.VolumeClusters) return;

        uint sectorSize = _imagePlugin.Info.SectorSize;
        uint end        = offset + length;

        // Each block of the cluster can be in another segment or moved to the hotfix area
        while(offset < end)
        {
            uint  inBlock = offset % BLOCK_SIZE;
            uint  piece   = Math.Min(end - offset, BLOCK_SIZE - inBlock);
            ulong block   = (ulong)cluster * _volume.BlocksPerCluster + offset / BLOCK_SIZE;

            if(GetBlockSector(block, out ulong sector) == ErrorNumber.NoError)
            {
                ulong byteOffset = sector * SECTOR_SIZE + inBlock;
                ulong first      = _partition.Start     + byteOffset               / sectorSize;
                ulong last       = _partition.Start     + (byteOffset + piece - 1) / sectorSize;

                foreach((ulong Start, ulong End) extent in extents)
                {
                    if(extent.End < first || extent.Start > last) continue;

                    overlaps.Add((Math.Max(first, extent.Start), Math.Min(last, extent.End)));
                }
            }

            offset += piece;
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