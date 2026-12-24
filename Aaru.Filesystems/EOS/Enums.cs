// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Enums.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Coleco Adam Elementary Operating System filesystem plugin.
//
// --[ Description ] ----------------------------------------------------------
//
//     Enumerations of the Coleco Adam EOS filesystem.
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
//     MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the GNU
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

public sealed partial class EOS
{
#region Nested type: BlockMapping

    /// <summary>How the 512-byte halves of the blocks are found in the image</summary>
    enum BlockMapping : byte
    {
        /// <summary>
        ///     A sector by sector image with the sectors of each track in the order of their IDs, as the disk images of
        ///     Adam emulators: the drive's 5:1 interleave puts the eight logical sectors of a track at sectors 1, 6, 3,
        ///     8, 5, 2, 7 and 4
        /// </summary>
        Interleaved,
        /// <summary>A floppy image that knows its tracks: sectors are found by side, cylinder and ID</summary>
        Physical,
        /// <summary>A Digital Data Pack, whose blocks follow each other</summary>
        Linear
    }

#endregion

#region Nested type: EntryAttributes

    /// <summary>Attributes of a directory entry</summary>
    [Flags]
    enum EntryAttributes : byte
    {
        /// <summary>Not a file: the BLOCKS LEFT entry that ends the directory</summary>
        NotAFile = 0x01,
        /// <summary>Cannot be executed</summary>
        ExecuteProtected = 0x02,
        /// <summary>Deleted</summary>
        Deleted = 0x04,
        /// <summary>System file</summary>
        SystemFile = 0x08,
        /// <summary>User file, whose name ends in its file type</summary>
        UserFile = 0x10,
        /// <summary>Cannot be read</summary>
        ReadProtected = 0x20,
        /// <summary>Cannot be written</summary>
        WriteProtected = 0x40,
        /// <summary>Cannot be deleted</summary>
        PermanentlyProtected = 0x80
    }

#endregion
}