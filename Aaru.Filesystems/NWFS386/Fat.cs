// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Fat.cs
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
using Aaru.CommonTypes.Enums;
using Aaru.Helpers;
using Aaru.Logging;

namespace Aaru.Filesystems;

/// <inheritdoc />
public sealed partial class NWFS386
{
    /// <summary>Loads the file allocation table, falling back to its copy</summary>
    /// <returns>Error number</returns>
    ErrorNumber LoadFat()
    {
        ErrorNumber errno = LoadFat(_volume.Entry.FirstFat);

        if(errno == ErrorNumber.NoError) return errno;

        AaruLogging.Debug(MODULE_NAME, "Error loading the file allocation table, trying its copy: {0}", errno);

        return LoadFat(_volume.Entry.SecondFat);
    }

    /// <summary>Loads a copy of the file allocation table</summary>
    /// <param name="head">First cluster of the table</param>
    /// <returns>Error number</returns>
    ErrorNumber LoadFat(uint head)
    {
        uint clusters          = _volume.Entry.VolumeClusters;
        uint entriesPerCluster = _volume.ClusterSize / 8;

        _fatIndex = new uint[clusters];
        _fatNext  = new uint[clusters];

        // The table is a chain itself, the entry of each of its clusters is in a cluster already read
        uint cluster = head;
        uint loaded  = 0;

        while(loaded < clusters)
        {
            if(cluster >= clusters) return ErrorNumber.InvalidArgument;

            ErrorNumber errno = ReadCluster(cluster, out byte[] data);

            if(errno != ErrorNumber.NoError) return errno;

            for(uint i = 0; i < entriesPerCluster && loaded < clusters; i++, loaded++)
            {
                _fatIndex[loaded] = BitConverter.ToUInt32(data, (int)(i * 8));
                _fatNext[loaded]  = BitConverter.ToUInt32(data, (int)(i * 8 + 4));
            }

            if(loaded >= clusters) break;

            if(cluster >= loaded) return ErrorNumber.InvalidArgument;

            cluster = _fatNext[cluster];
        }

        return ErrorNumber.NoError;
    }

    /// <summary>Gets the clusters of a data stream</summary>
    /// <param name="head">First cluster, a suballocated block or <see cref="END_OF_CHAIN" /></param>
    /// <param name="length">Size of the stream</param>
    /// <param name="stream">The stream</param>
    /// <returns>Error number</returns>
    ErrorNumber GetStream(uint head, long length, out DataStream stream)
    {
        stream = null;

        Dictionary<uint, uint> clusters  = [];
        uint                   tail      = 0;
        uint                   tailIndex = 0;
        uint                   link      = head;
        uint                   last      = 0;
        bool                   any       = false;

        while(link != END_OF_CHAIN)
        {
            // The chain ends in a suballocated block that follows the last cluster
            if((link & SUBALLOCATED) != 0)
            {
                tail      = link;
                tailIndex = any ? last + 1 : 0;

                break;
            }

            if(link >= _fatNext.Length || clusters.Count >= _fatNext.Length)
            {
                AaruLogging.Debug(MODULE_NAME, "Broken chain starting at {0}", head);

                return ErrorNumber.InvalidArgument;
            }

            // Missing indexes are sparse
            last = _fatIndex[link];
            any  = true;

            clusters[last] = link;
            link           = _fatNext[link];
        }

        stream = new DataStream
        {
            Length    = length,
            Clusters  = clusters,
            Tail      = tail,
            TailIndex = tailIndex
        };

        return ErrorNumber.NoError;
    }

    /// <summary>Reads a cluster sized piece of a data stream</summary>
    /// <param name="stream">Data stream</param>
    /// <param name="index">Index of the piece</param>
    /// <param name="data">The piece, zeroes when there is no data for it</param>
    /// <returns>Error number</returns>
    ErrorNumber ReadStreamCluster(DataStream stream, uint index, out byte[] data)
    {
        if(stream.Expanded is not null)
        {
            data = new byte[_volume.ClusterSize];

            long start = (long)index * _volume.ClusterSize;

            if(start < stream.Expanded.Length)
                Array.Copy(stream.Expanded, start, data, 0, Math.Min(data.Length, stream.Expanded.Length - start));

            return ErrorNumber.NoError;
        }

        if(stream.Clusters.TryGetValue(index, out uint cluster)) return ReadCluster(cluster, out data);

        if(stream.Tail != 0 && index == stream.TailIndex)
        {
            ErrorNumber errno = ReadSuballocated(stream.Tail, out byte[] block);

            data = new byte[_volume.ClusterSize];

            if(errno != ErrorNumber.NoError) return errno;

            Array.Copy(block, 0, data, 0, Math.Min(block.Length, data.Length));

            return ErrorNumber.NoError;
        }

        data = new byte[_volume.ClusterSize];

        return ErrorNumber.NoError;
    }

    /// <summary>Reads a whole data stream</summary>
    /// <param name="stream">Data stream</param>
    /// <param name="data">The stream contents</param>
    /// <returns>Error number</returns>
    ErrorNumber ReadStream(DataStream stream, out byte[] data)
    {
        data = null;

        if(stream.Length is < 0 or > int.MaxValue) return ErrorNumber.InvalidArgument;

        data = new byte[stream.Length];

        for(long offset = 0; offset < data.Length; offset += _volume.ClusterSize)
        {
            ErrorNumber errno = ReadStreamCluster(stream, (uint)(offset / _volume.ClusterSize), out byte[] cluster);

            if(errno != ErrorNumber.NoError) return errno;

            Array.Copy(cluster, 0, data, offset, Math.Min(cluster.Length, data.Length - offset));
        }

        return ErrorNumber.NoError;
    }

    /// <summary>Reads a whole chain, such as the directory, up to the end of its last cluster</summary>
    /// <param name="head">First cluster</param>
    /// <param name="data">The chain contents</param>
    /// <returns>Error number</returns>
    ErrorNumber ReadChain(uint head, out byte[] data)
    {
        data = null;

        ErrorNumber errno = GetStream(head, 0, out DataStream stream);

        if(errno != ErrorNumber.NoError) return errno;

        uint pieces = 0;

        foreach(uint index in stream.Clusters.Keys) pieces = Math.Max(pieces, index + 1);

        if(stream.Tail != 0) pieces = Math.Max(pieces, stream.TailIndex + 1);

        if((ulong)pieces * _volume.ClusterSize > int.MaxValue) return ErrorNumber.InvalidArgument;

        stream = new DataStream
        {
            Length    = (long)pieces * _volume.ClusterSize,
            Clusters  = stream.Clusters,
            Tail      = stream.Tail,
            TailIndex = stream.TailIndex
        };

        return ReadStream(stream, out data);
    }

    /// <summary>Loads the first clusters of the chains of the suballocation bins</summary>
    void LoadBins()
    {
        _bins = new uint[_volume.ClusterSize / SUBALLOC_UNIT];
        _binChains.Clear();

        if(!_root.VolumeFlags.HasFlag(VolumeFlags.Suballocation)) return;

        uint record = _root.SubAllocationList;
        int  seen   = 0;

        while(record != 0 && seen++ < _bins.Length)
        {
            if((ulong)(record + 1) * RECORD_SIZE > (ulong)_directory.Length) break;

            SubAllocRecord subAlloc =
                Marshal.ByteArrayToStructureLittleEndian<SubAllocRecord>(_directory,
                                                                         (int)(record * RECORD_SIZE),
                                                                         RECORD_SIZE);

            if(subAlloc.Flag != SUBALLOC_NODE) break;

            for(int i = 0; i < BINS_PER_SUBALLOC_RECORD; i++)
            {
                int bin = subAlloc.SequenceNumber * BINS_PER_SUBALLOC_RECORD + i;

                if(bin < _bins.Length) _bins[bin] = subAlloc.StartingFatChain[i];
            }

            record = subAlloc.SubAllocationList;
        }
    }

    /// <summary>Reads a suballocated block</summary>
    /// <param name="link">Chain link that points to the block</param>
    /// <param name="data">The block contents</param>
    /// <returns>Error number</returns>
    ErrorNumber ReadSuballocated(uint link, out byte[] data)
    {
        data = null;

        // Blocks of the same size are kept together in the chain of their bin
        uint bin    = (link & ~SUBALLOCATED) >> 24;
        uint number = link & 0x00FFFFFF;

        if(bin == 0 || bin >= _bins.Length || _bins[bin] == 0) return ErrorNumber.InvalidArgument;

        if(!_binChains.TryGetValue(bin, out Dictionary<uint, uint> chain))
        {
            ErrorNumber errno = GetStream(_bins[bin], 0, out DataStream stream);

            if(errno != ErrorNumber.NoError) return errno;

            chain           = stream.Clusters;
            _binChains[bin] = chain;
        }

        uint  size   = bin           * SUBALLOC_UNIT;
        ulong offset = (ulong)number * size;

        data = new byte[size];

        // A block can start in a cluster and end in the next one
        uint copied = 0;

        while(copied < size)
        {
            ulong position  = offset + copied;
            uint  index     = (uint)(position / _volume.ClusterSize);
            uint  inCluster = (uint)(position % _volume.ClusterSize);
            uint  toCopy    = Math.Min(size - copied, _volume.ClusterSize - inCluster);

            if(!chain.TryGetValue(index, out uint cluster)) return ErrorNumber.InvalidArgument;

            ErrorNumber errno = ReadCluster(cluster, out byte[] clusterData);

            if(errno != ErrorNumber.NoError) return errno;

            Array.Copy(clusterData, inCluster, data, copied, toCopy);

            copied += toCopy;
        }

        return ErrorNumber.NoError;
    }

    /// <summary>Counts the free clusters</summary>
    /// <returns>Free clusters</returns>
    ulong CountFreeClusters()
    {
        ulong free = 0;

        foreach(uint next in _fatNext)
            if(next == 0)
                free++;

        return free;
    }
}