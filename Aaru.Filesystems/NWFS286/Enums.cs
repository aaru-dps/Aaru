// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Enums.cs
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

namespace Aaru.Filesystems;

/// <inheritdoc />
public sealed partial class NWFS286
{
#region Nested type: EntryType

    /// <summary>Type of a directory entry</summary>
    enum EntryType : byte
    {
        /// <summary>Free</summary>
        Free,
        /// <summary>Deleted file that can be salvaged</summary>
        Salvageable,
        /// <summary>Trustees of a directory</summary>
        Trustee,
        /// <summary>Directory</summary>
        Directory,
        /// <summary>File</summary>
        File,
        /// <summary>Macintosh resource fork of a file, and the Macintosh name of the file or directory</summary>
        ResourceFork
    }

#endregion

#region Nested type: NetWareAttributes

    /// <summary>Attributes of a file or directory, the byte at offset 0x10 of its entry</summary>
    [Flags]
    enum NetWareAttributes : byte
    {
        /// <summary>Read only</summary>
        ReadOnly    = 0x01,
        /// <summary>Hidden</summary>
        Hidden      = 0x02,
        /// <summary>System</summary>
        System      = 0x04,
        /// <summary>Execute only</summary>
        ExecuteOnly = 0x08,
        /// <summary>Directory</summary>
        Directory   = 0x10,
        /// <summary>Needs archiving</summary>
        Archive     = 0x20,
        /// <summary>Shareable</summary>
        Shareable   = 0x80
    }

#endregion

#region Nested type: NetWareExtendedAttributes

    /// <summary>Extended attributes of a file, the byte at offset 0x11 of its entry</summary>
    [Flags]
    enum NetWareExtendedAttributes : byte
    {
        /// <summary>Transactional</summary>
        Transactional = 0x10,
        /// <summary>Indexed</summary>
        Indexed       = 0x20,
        /// <summary>Read audit</summary>
        ReadAudit     = 0x40,
        /// <summary>Write audit</summary>
        WriteAudit    = 0x80
    }

#endregion
}