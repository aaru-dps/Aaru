// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Enums.cs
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

namespace Aaru.Filesystems;

/// <inheritdoc />
public sealed partial class NWFS386
{
#region Nested type: DirectoryFlags

    /// <summary>Flags of a directory record</summary>
    [Flags]
    enum DirectoryFlags : byte
    {
        /// <summary>Deleted, as NetWare 3.x is said to mark them</summary>
        Deleted3     = 0x01,
        /// <summary>Phantom entry</summary>
        Phantom      = 0x02,
        /// <summary>Subdirectory</summary>
        Subdirectory = 0x04,
        /// <summary>Named file</summary>
        Named        = 0x08,
        /// <summary>Record of the name space the entry was created in</summary>
        Primary      = 0x10,
        /// <summary>Deleted, kept for salvaging</summary>
        Deleted      = 0x20,
        /// <summary>Hard link</summary>
        HardLink     = 0x40,
        /// <summary>Symbolic link</summary>
        SymbolicLink = 0x80
    }

#endregion

#region Nested type: NameSpace

    /// <summary>Name spaces</summary>
    enum NameSpace : byte
    {
        /// <summary>DOS</summary>
        Dos  = 0,
        /// <summary>Macintosh</summary>
        Mac  = 1,
        /// <summary>NFS</summary>
        Nfs  = 2,
        /// <summary>FTAM</summary>
        Ftam = 3,
        /// <summary>Long names, OS/2 and Windows</summary>
        Long = 4
    }

#endregion

#region Nested type: NetWareAttributes

    /// <summary>Attributes of a file or directory</summary>
    [Flags]
    enum NetWareAttributes : uint
    {
        /// <summary>Read only</summary>
        ReadOnly               = 0x01,
        /// <summary>Hidden</summary>
        Hidden                 = 0x02,
        /// <summary>System</summary>
        System                 = 0x04,
        /// <summary>Execute only</summary>
        ExecuteOnly            = 0x08,
        /// <summary>Directory</summary>
        Directory              = 0x10,
        /// <summary>Needs archiving</summary>
        Archive                = 0x20,
        /// <summary>Shareable, or hidden directory on NetWare 4.x</summary>
        Shareable              = 0x80,
        /// <summary>Do not suballocate</summary>
        NoSuballoc             = 0x800,
        /// <summary>Transactional</summary>
        Transactional          = 0x1000,
        /// <summary>Old indexed</summary>
        Indexed                = 0x2000,
        /// <summary>Read audit</summary>
        ReadAudit              = 0x4000,
        /// <summary>Write audit</summary>
        WriteAudit             = 0x8000,
        /// <summary>Purge immediately when deleted</summary>
        ImmediatePurge         = 0x10000,
        /// <summary>Cannot be renamed</summary>
        RenameInhibit          = 0x20000,
        /// <summary>Cannot be deleted</summary>
        DeleteInhibit          = 0x40000,
        /// <summary>Cannot be copied</summary>
        CopyInhibit            = 0x80000,
        /// <summary>File auditing</summary>
        FileAudit              = 0x100000,
        /// <summary>Container of a Directory Services object</summary>
        ContainerDirectory     = 0x200000,
        /// <summary>Migrated to remote storage</summary>
        RemoteDataAccess       = 0x400000,
        /// <summary>Cannot be migrated</summary>
        RemoteDataInhibit      = 0x800000,
        /// <summary>Save key</summary>
        RemoteDataSaveKey      = 0x1000000,
        /// <summary>Compress as soon as possible</summary>
        CompressImmediately    = 0x2000000,
        /// <summary>The data stream is compressed</summary>
        DataStreamIsCompressed = 0x4000000,
        /// <summary>Do not compress</summary>
        DoNotCompress          = 0x8000000,
        /// <summary>Compression could not reduce its size</summary>
        CantCompress           = 0x20000000,
        /// <summary>Archive</summary>
        ArchiveFile            = 0x40000000
    }

#endregion

#region Nested type: VolumeFlags

    /// <summary>Flags of a volume, in its root directory record</summary>
    [Flags]
    enum VolumeFlags : byte
    {
        /// <summary>Auditing</summary>
        Auditing          = 0x01,
        /// <summary>Block suballocation</summary>
        Suballocation     = 0x02,
        /// <summary>File compression</summary>
        Compression       = 0x04,
        /// <summary>Data migration</summary>
        Migration         = 0x08,
        /// <summary>New trustee count, NetWare 4.x root record</summary>
        NewTrusteeCount   = 0x10,
        /// <summary>Directory Services, NetWare 4.x root record</summary>
        DirectoryServices = 0x20
    }

#endregion
}