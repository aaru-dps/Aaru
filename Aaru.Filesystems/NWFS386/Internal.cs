// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Internal.cs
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

using System.Collections.Generic;
using Aaru.CommonTypes.Interfaces;

namespace Aaru.Filesystems;

/// <inheritdoc />
public sealed partial class NWFS386
{
#region Nested type: DataStream

    /// <summary>The clusters of a data stream</summary>
    sealed class DataStream
    {
        /// <summary>Size of the stream</summary>
        public long Length { get; init; }

        /// <summary>Clusters of the stream, by their index in it</summary>
        public Dictionary<uint, uint> Clusters { get; init; }

        /// <summary>Suballocated block that ends the stream, 0 if none</summary>
        public uint Tail { get; init; }

        /// <summary>Index in the stream of <see cref="Tail" /></summary>
        public uint TailIndex { get; init; }

        /// <summary>Contents of a compressed stream once expanded, <c>null</c> for streams that are not compressed</summary>
        public byte[] Expanded { get; init; }
    }

#endregion

#region Nested type: Entry

    /// <summary>A file or directory, with the records of all its name spaces</summary>
    sealed class Entry
    {
        /// <summary>Directory number of the DOS record</summary>
        public uint DirNo { get; init; }

        /// <summary>Directory number of the directory that holds it</summary>
        public uint Parent { get; init; }

        /// <summary>Whether it is a directory</summary>
        public bool IsDirectory { get; init; }

        /// <summary>Attributes</summary>
        public NetWareAttributes Attributes { get; init; }

        /// <summary>Name in each name space it has</summary>
        public Dictionary<NameSpace, string> Names { get; } = [];

        /// <summary>Directory number of the record of each name space it has</summary>
        public Dictionary<NameSpace, uint> Records { get; } = [];

        /// <summary>Name space the entry was created in</summary>
        public NameSpace PrimaryNameSpace { get; set; }

        /// <summary>The name shown</summary>
        public string Name { get; set; }
    }

#endregion

#region Nested type: NwDirNode

    /// <summary>An open directory</summary>
    sealed class NwDirNode : IDirNode
    {
        /// <summary>Next entry to return</summary>
        public int Position { get; set; }

        /// <summary>Entry names</summary>
        public string[] Entries { get; set; }

#region IDirNode Members

        /// <inheritdoc />
        public string Path { get; set; }

#endregion
    }

#endregion

#region Nested type: NwFileNode

    /// <summary>An open file</summary>
    sealed class NwFileNode : IFileNode
    {
        /// <summary>The data stream</summary>
        public DataStream Stream { get; set; }

        /// <summary>Index of the cluster in <see cref="ClusterData" />, -1 if none</summary>
        public long CachedCluster { get; set; }

        /// <summary>Contents of the cluster read last</summary>
        public byte[] ClusterData { get; set; }

#region IFileNode Members

        /// <inheritdoc />
        public string Path { get; set; }

        /// <inheritdoc />
        public long Length { get; set; }

        /// <inheritdoc />
        public long Offset { get; set; }

#endregion
    }

#endregion

#region Nested type: Segment

    /// <summary>A segment of the volume</summary>
    readonly struct Segment
    {
        /// <summary>First volume block in the segment</summary>
        public ulong FirstBlock { get; init; }

        /// <summary>Volume blocks in the segment</summary>
        public ulong Blocks { get; init; }

        /// <summary>First block of the segment in the data area</summary>
        public ulong DataBlock { get; init; }
    }

#endregion

#region Nested type: VolumeInfo

    /// <summary>A volume of the partition</summary>
    sealed class VolumeInfo
    {
        /// <summary>Name</summary>
        public string Name { get; init; }

        /// <summary>Entry of the first segment</summary>
        public VolumeTableEntry Entry { get; init; }

        /// <summary>Segments, the ones not in this partition are missing</summary>
        public Segment?[] Segments { get; init; }

        /// <summary>Size of a cluster</summary>
        public uint ClusterSize { get; init; }

        /// <summary>Volume blocks in a cluster</summary>
        public uint BlocksPerCluster { get; init; }

        /// <summary>Whether all the segments are in this partition</summary>
        public bool Complete { get; init; }
    }

#endregion
}