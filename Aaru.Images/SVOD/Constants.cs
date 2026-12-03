// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Constants.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disc image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Contains constants for Xbox 360 Secure Virtual Optical Disc (SVOD) images.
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

public sealed partial class Svod
{
    /// <summary>Descriptor type indicating a SVOD volume descriptor</summary>
    const int DESCRIPTOR_TYPE_SVOD = 1;
    /// <summary>Length of the SVOD volume descriptor</summary>
    const byte VOLUME_DESCRIPTOR_LENGTH = 0x24;
    /// <summary>Device feature flag indicating the data starts at the GDF volume descriptor</summary>
    const byte ENHANCED_GDF_LAYOUT = 0x40;
    /// <summary>Size of a data or hash block</summary>
    const int BLOCK_SIZE = 0x1000;
    /// <summary>Data blocks hashed by each level 0 hash block</summary>
    const int BLOCKS_PER_GROUP = 0xCC;
    /// <summary>Level 0 hash groups in each data file</summary>
    const int GROUPS_PER_FILE = 0xCB;
    /// <summary>Data blocks in each data file</summary>
    const int BLOCKS_PER_FILE = BLOCKS_PER_GROUP * GROUPS_PER_FILE;
    /// <summary>Size of a level 0 hash block and the data blocks it hashes</summary>
    const int GROUP_SIZE = BLOCK_SIZE * (BLOCKS_PER_GROUP + 1);
    /// <summary>Size of a SHA-1 hash</summary>
    const int HASH_SIZE = 20;
    /// <summary>Size of a GDF sector</summary>
    const uint SECTOR_SIZE = 2048;
    /// <summary>GDF sectors in each data block</summary>
    const uint SECTORS_PER_BLOCK = BLOCK_SIZE / SECTOR_SIZE;
    /// <summary>Data block, in GDF terms, holding the GDF volume descriptor</summary>
    const uint VD_BLOCK = 32 / SECTORS_PER_BLOCK;
    /// <summary>Name of the folder holding the data files, appended to the header filename</summary>
    const string DATA_FOLDER_SUFFIX = ".data";
    /// <summary>Format of the data file names</summary>
    const string DATA_FILE_FORMAT = "Data{0:D4}";
}