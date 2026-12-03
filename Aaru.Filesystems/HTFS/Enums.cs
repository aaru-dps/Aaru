// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Enums.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : SCO High Throughput File System plugin.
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

namespace Aaru.Filesystems;

/// <inheritdoc />
public sealed partial class HTFS
{
#region Nested type: FileType

    /// <summary>File type, in the upper bits of the mode</summary>
    enum FileType : ushort
    {
        /// <summary>Mask of the file type bits</summary>
        Mask = 0xF000,
        /// <summary>Named pipe</summary>
        Fifo = 0x1000,
        /// <summary>Character device</summary>
        CharDevice = 0x2000,
        /// <summary>Directory</summary>
        Directory = 0x4000,
        /// <summary>XENIX special named file, a semaphore or shared memory segment</summary>
        NamedFile = 0x5000,
        /// <summary>Block device</summary>
        BlockDevice = 0x6000,
        /// <summary>Regular file</summary>
        Regular = 0x8000,
        /// <summary>Symbolic link</summary>
        Symlink = 0xA000
    }

#endregion
}