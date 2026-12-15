// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Internal.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : HP-UX Integral PC filesystem plugin.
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

using Aaru.CommonTypes.Interfaces;

namespace Aaru.Filesystems;

/// <inheritdoc />
public sealed partial class HPUXIntegral
{
#region Nested type: DirectoryEntry

    /// <summary>A directory entry with its inode</summary>
    sealed class DirectoryEntry
    {
        /// <summary>Inode number</summary>
        public uint Number { get; init; }

        /// <summary>The inode</summary>
        public Inode Inode { get; init; }
    }

#endregion

#region Nested type: IntegralDirNode

    /// <summary>An open directory</summary>
    sealed class IntegralDirNode : IDirNode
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

#region Nested type: IntegralFileNode

    /// <summary>An open file</summary>
    sealed class IntegralFileNode : IFileNode
    {
        /// <summary>Block of each block of the file, 0 for a hole</summary>
        public uint[] Blocks { get; set; }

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