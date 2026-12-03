// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Internal.cs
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

using System.Collections.Generic;
using Aaru.CommonTypes.Interfaces;

namespace Aaru.Filesystems;

/// <inheritdoc />
public sealed partial class DTFS
{
#region Nested type: DirectoryEntry

    /// <summary>A directory entry with its dnode</summary>
    sealed class DirectoryEntry
    {
        /// <summary>Dnode number</summary>
        public uint Dtno { get; init; }

        /// <summary>The dnode</summary>
        public Dnode Dnode { get; init; }
    }

#endregion

#region Nested type: Segment

    /// <summary>A block descriptor, <c>struct dtbd</c>, from a tree leaf</summary>
    readonly struct Segment
    {
        /// <summary>Offset in the file of the data</summary>
        public int Offset { get; init; }

        /// <summary>First block of the data</summary>
        public uint Address { get; init; }

        /// <summary>Uncompressed bytes, 0 when the blocks are stored whole</summary>
        public uint Uncompressed { get; init; }

        /// <summary>Stored bytes</summary>
        public ushort Stored { get; init; }

        /// <summary>Blocks used</summary>
        public byte Blocks { get; init; }

        /// <summary>Flags</summary>
        public byte Flags { get; init; }

        /// <summary>Whether the segment holds LZW compressed data</summary>
        public bool IsCompressed => Uncompressed != 0 && Uncompressed != Stored;
    }

#endregion

#region Nested type: DtfsDirNode

    /// <summary>An open directory</summary>
    sealed class DtfsDirNode : IDirNode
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

#region Nested type: DtfsFileNode

    /// <summary>An open file</summary>
    sealed class DtfsFileNode : IFileNode
    {
        /// <summary>Segments of the file, by the offset of the page they belong to</summary>
        public Dictionary<long, List<Segment>> Pages { get; set; }

        /// <summary>Offset of the page in <see cref="PageData" />, -1 if none</summary>
        public long CachedPage { get; set; }

        /// <summary>Contents of the page read last</summary>
        public byte[] PageData { get; set; }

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
}