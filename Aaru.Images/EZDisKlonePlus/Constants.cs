// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Constants.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Contains constants for EZ-DisKlone Plus floppy disk files.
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

namespace Aaru.Images;

public sealed partial class EzDisKlonePlus
{
    const string MODULE_NAME = "EZ-DisKlone Plus plugin";
    /// <summary>"\x1AFDF"</summary>
    const uint MAGIC = 0x4644461A;
    /// <summary>Size of the file header</summary>
    const int HEADER_SIZE = 128;
    /// <summary>Bytes of the header covered by its checksum</summary>
    const int HEADER_CHECKSUMMED = 0x7E;
    /// <summary>Size of the header of each track</summary>
    const int TRACK_HEADER_SIZE = 5;
    /// <summary>The only version EZ-DisKlone Plus writes and accepts</summary>
    const byte FORMAT_VERSION = 1;
    /// <summary>EZ-DisKlone Plus only handles 512 bytes per sector</summary>
    const int SECTOR_SIZE = 512;
    /// <summary>What DOS formats diskettes with, used for the cylinders the file does not store</summary>
    const byte FORMAT_FILLER = 0xF6;
    /// <summary>Bit of a run-length code that says it is a run of the same byte instead of literal bytes</summary>
    const byte RUN_FLAG = 0x80;
    /// <summary>Bits of a run-length code that give its count</summary>
    const byte RUN_COUNT_MASK = 0x7F;

    /// <summary>Geometry of each disk type, in the order of the disk type field of the header</summary>
    static readonly DiskType[] _diskTypes =
    [
        new(40, 1, 8),  // 160K
        new(40, 1, 9),  // 180K
        new(40, 2, 8),  // 320K
        new(40, 2, 9),  // 360K
        new(80, 2, 9),  // 720K
        new(80, 2, 15), // 1200K
        new(80, 2, 18)  // 1440K
    ];
}