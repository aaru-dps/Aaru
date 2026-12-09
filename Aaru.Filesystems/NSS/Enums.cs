// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Enums.cs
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
using System.Diagnostics.CodeAnalysis;

namespace Aaru.Filesystems;

/// <inheritdoc />
[SuppressMessage("ReSharper", "UnusedMember.Local")]
public sealed partial class NSS
{
#region Nested type: Attributes

    /// <summary>Attributes of a named beast, the NetWare file attributes</summary>
    [Flags]
    enum Attributes : uint
    {
        /// <summary>Read only</summary>
        ReadOnly = 0x00000001,
        /// <summary>Hidden</summary>
        Hidden = 0x00000002,
        /// <summary>System</summary>
        System = 0x00000004,
        /// <summary>Execute only</summary>
        ExecuteOnly = 0x00000008,
        /// <summary>Directory</summary>
        Directory = 0x00000010,
        /// <summary>Needs to be archived</summary>
        Archive = 0x00000020,
        /// <summary>Shareable</summary>
        Shareable = 0x00000080,
        /// <summary>Do not suballocate</summary>
        DontSuballocate = 0x00000800,
        /// <summary>Transactional</summary>
        Transactional = 0x00001000,
        /// <summary>Purge immediately when deleted</summary>
        Purge = 0x00010000,
        /// <summary>Cannot be renamed</summary>
        RenameInhibit = 0x00020000,
        /// <summary>Cannot be deleted</summary>
        DeleteInhibit = 0x00040000,
        /// <summary>Cannot be copied by Macintosh clients</summary>
        CopyInhibit = 0x00080000,
        /// <summary>Symbolic link, its data is the target</summary>
        Link = 0x00200000,
        /// <summary>Migrated to secondary storage</summary>
        Migrated = 0x00400000,
        /// <summary>Do not migrate</summary>
        DontMigrate = 0x00800000,
        /// <summary>Compress immediately</summary>
        ImmediateCompress = 0x02000000,
        /// <summary>Compressed</summary>
        Compressed = 0x04000000,
        /// <summary>Do not compress</summary>
        DontCompress = 0x08000000,
        /// <summary>Cannot be compressed</summary>
        CantCompress = 0x20000000
    }

#endregion

#region Nested type: BeastClass

    /// <summary>Classes of beasts</summary>
    enum BeastClass : uint
    {
        /// <summary>Root of every class</summary>
        Root = 0,
        /// <summary>Named beast, a data stream</summary>
        Named = 1,
        /// <summary>Named beast with authorization information</summary>
        Authenticated = 2,
        /// <summary>File or directory</summary>
        File = 3,
        /// <summary>Administration volume file</summary>
        AdminVolumeFile = 4,
        /// <summary>Hard link</summary>
        HardLink = 0x0B,
        /// <summary>Extended attribute</summary>
        ExtendedAttribute = 0x0C,
        /// <summary>Trustees that do not fit in the beast</summary>
        AclOverflow = 0x12,
        /// <summary>Visibility list that does not fit in the beast</summary>
        VisibilityOverflow = 0x13,
        /// <summary>Compressed data of a file</summary>
        Compression = 0x24,
        /// <summary>Intermediate state of a compression</summary>
        CompressionIntermediate = 0x25,
        /// <summary>Beast tree</summary>
        BeastTree = 0x2C,
        /// <summary>Name tree</summary>
        NameTree = 0x2D,
        /// <summary>Volume locator, in the internal volume of the pool</summary>
        VolumeLocator = 0x33
    }

#endregion

#region Nested type: NameSpace

    /// <summary>Name spaces, the bit numbers of the name space masks</summary>
    enum NameSpace
    {
        /// <summary>DOS, 8.3 names</summary>
        Dos = 0,
        /// <summary>Macintosh</summary>
        Mac = 1,
        /// <summary>NFS, UNIX names</summary>
        Nfs = 2,
        /// <summary>Long names</summary>
        Long = 4,
        /// <summary>Data streams</summary>
        DataStream = 6,
        /// <summary>Extended attributes</summary>
        ExtendedAttribute = 7
    }

#endregion

#region Nested type: NameType

    /// <summary>Types of names, what a name makes its beast to its parent</summary>
    enum NameType : ushort
    {
        /// <summary>A file or directory in its directory</summary>
        Normal = 0,
        /// <summary>A data stream of a file</summary>
        DataStream = 1,
        /// <summary>An extended attribute of a file or directory</summary>
        ExtendedAttribute = 2,
        /// <summary>A deleted file that can be salvaged</summary>
        Deleted = 3
    }

#endregion

#region Nested type: VariableDataType

    /// <summary>Types of the records in the variable data of a beast</summary>
    enum VariableDataType : ushort
    {
        /// <summary>Macintosh Finder and ProDOS information</summary>
        Mac = 0,
        /// <summary>UNIX mode and owners</summary>
        Unix = 1,
        /// <summary>Compression information</summary>
        Compression = 3
    }

#endregion
}