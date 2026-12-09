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
//     Contains constants for XPACK compressed diskette images.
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

public sealed partial class Xpack
{
    const string MODULE_NAME = "XPACK plugin";
    /// <summary>"jm", JauMing</summary>
    const ushort MAGIC = 0x6D6A;
    /// <summary>File type of a diskette image, the only one XPACK unpacks</summary>
    const byte DISKETTE_IMAGE = 2;
    /// <summary>Size of the file header</summary>
    const int HEADER_SIZE = 6;
    /// <summary>Size of the header of each block</summary>
    const int BLOCK_HEADER_SIZE = 6;
    /// <summary>Number of sectors XPACK puts in each block of clusters</summary>
    const int SECTORS_PER_BLOCK = 124;
    /// <summary>XPACK only supports 512 bytes per sector</summary>
    const int SECTOR_SIZE = 512;
    /// <summary>What DOS FORMAT writes in every sector, used for the sectors XPACK does not store</summary>
    const byte FORMAT_FILLER = 0xF6;
    /// <summary>FAT12 bad cluster marker</summary>
    const ushort BAD_CLUSTER = 0xFF7;
}