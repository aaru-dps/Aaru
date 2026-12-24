// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Consts.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Coleco Adam Elementary Operating System filesystem plugin.
//
// --[ Description ] ----------------------------------------------------------
//
//     Constants of the Coleco Adam EOS filesystem.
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


namespace Aaru.Filesystems;

public sealed partial class EOS
{
    /// <summary>EOS reads and writes blocks of 1 KiB, two sectors of 512 bytes on disks</summary>
    const int BLOCK_SIZE = 1024;
    /// <summary>Size of the sectors of Adam disks</summary>
    const int SECTOR_SIZE = 512;
    /// <summary>The directory begins at block 1, after the boot block</summary>
    const uint DIRECTORY_BLOCK = 1;
    /// <summary>Size of the volume record and of each directory entry</summary>
    const int ENTRY_SIZE = 26;
    /// <summary>Directory entries in a block, which they do not cross</summary>
    const int ENTRIES_PER_BLOCK = 39;
    /// <summary>Length of a name, its file type and its terminator</summary>
    const int NAME_LENGTH = 12;
    /// <summary>Ends a name</summary>
    const byte NAME_TERMINATOR = 0x03;
    /// <summary>Directory check of the volume record, <c>55 AA 00 FF</c>, telling a directory exists</summary>
    const uint DIRECTORY_CHECK = 0xFF00AA55;
    /// <summary>Bits of the directory size byte of the volume record that hold the size, in blocks</summary>
    const byte DIRECTORY_SIZE_MASK = 0x7F;
    /// <summary>Bit of the directory size byte of the volume record set when the volume is delete protected</summary>
    const byte VOLUME_DELETE_PROTECTED = 0x80;
    /// <summary>
    ///     Smallest image of a Digital Data Pack, 256 blocks, whose blocks follow each other with no interleave; floppy
    ///     images are smaller (160 KiB) or larger (320 KiB and up)
    /// </summary>
    const ulong TAPE_MINIMUM_BYTES = 256 * 1024;
    /// <summary>Floppy images from this size up</summary>
    const ulong TAPE_MAXIMUM_BYTES = 320 * 1024;
    /// <summary>Filesystem type</summary>
    const string FS_TYPE = "eos";

    /// <summary>Physical sector, from 0, of each logical sector of a track of 9 sectors (Adam 3.5" 720 KiB)</summary>
    static readonly byte[] _interleave9 = [0, 4, 8, 3, 7, 2, 6, 1, 5];

    /// <summary>Physical sector, from 0, of each logical sector of a track of 18 sectors (Adam 3.5" 1.44 MiB)</summary>
    static readonly byte[] _interleave18 = [0, 4, 8, 12, 16, 2, 6, 10, 14, 1, 5, 9, 13, 17, 3, 7, 11, 15];
}