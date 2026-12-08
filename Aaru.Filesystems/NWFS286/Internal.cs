// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Internal.cs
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

using System.Collections.Generic;
using Aaru.CommonTypes.Interfaces;

namespace Aaru.Filesystems;

/// <inheritdoc />
public sealed partial class NWFS286
{
#region Nested type: DataStream

    /// <summary>The blocks of a file</summary>
    sealed class DataStream
    {
        /// <summary>Size of the file</summary>
        public long Length { get; init; }

        /// <summary>Blocks of the file, by their position in it</summary>
        public Dictionary<uint, ushort> Blocks { get; init; }
    }

#endregion

#region Nested type: DiskInfo

    /// <summary>The structures that describe a disk</summary>
    sealed class DiskInfo
    {
        /// <summary>Image sector that is NetWare sector 0</summary>
        public ulong Base { get; init; }

        /// <summary>Whether the control sector has the drive stamp</summary>
        public bool Stamped { get; init; }

        /// <summary>Whether the volume information table is in the new format</summary>
        public bool NewVit { get; init; }

        /// <summary>First block of the hot fix area, 0 if the disk has no hot fix header</summary>
        public uint HotFixStart { get; init; }

        /// <summary>Blocks in the hot fix area</summary>
        public ushort HotFixBlocks { get; init; }

        /// <summary>Blocks moved to the hot fix area, by the physical block they replace</summary>
        public Dictionary<uint, uint> Redirections { get; init; }

        /// <summary>Volumes on the disk</summary>
        public List<VolumeInfo> Volumes { get; init; }
    }

#endregion

#region Nested type: Entry

    /// <summary>A file or directory</summary>
    sealed class Entry
    {
        /// <summary>Entry number in the directory</summary>
        public uint Number { get; init; }

        /// <summary>Entry number of the directory that holds it</summary>
        public uint Parent { get; init; }

        /// <summary>Whether it is a directory</summary>
        public bool IsDirectory { get; init; }

        /// <summary>DOS name</summary>
        public string DosName { get; init; }

        /// <summary>Macintosh name, <c>null</c> if it has none</summary>
        public string MacName { get; set; }

        /// <summary>Entry number of the entry with its resource fork and Macintosh name, 0 if none</summary>
        public uint ResourceForkEntry { get; set; }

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
        /// <summary>The blocks of the file</summary>
        public DataStream Stream { get; set; }

        /// <summary>Position of the block in <see cref="BlockData" />, -1 if none</summary>
        public long CachedBlock { get; set; }

        /// <summary>Contents of the block read last</summary>
        public byte[] BlockData { get; set; }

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

#region Nested type: VolumeInfo

    /// <summary>A volume of the disk</summary>
    sealed class VolumeInfo
    {
        /// <summary>Name</summary>
        public string Name { get; init; }

        /// <summary>First physical block</summary>
        public uint Start { get; init; }

        /// <summary>Blocks in the volume</summary>
        public ushort Blocks { get; init; }

        /// <summary>Volume blocks of the directory, copy 0</summary>
        public ushort[] Directory { get; init; }

        /// <summary>Volume blocks of the directory, copy 1</summary>
        public ushort[] DirectoryCopy { get; init; }

        /// <summary>Volume blocks of the FAT, copy 0</summary>
        public ushort[] Fat { get; init; }

        /// <summary>Volume blocks of the FAT, copy 1</summary>
        public ushort[] FatCopy { get; init; }
    }

#endregion
}