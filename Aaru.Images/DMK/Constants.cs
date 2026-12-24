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
//     Contains constants for David Keil's TRS-80 DMK disk images.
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

public sealed partial class Dmk
{
    /// <summary>Size of the image header</summary>
    const int HEADER_SIZE = 16;
    /// <summary>Size of the table of ID address mark pointers at the start of each track</summary>
    const int TRACK_HEADER_SIZE = 0x80;
    /// <summary>Most ID address marks a track can point to</summary>
    const int MAX_IDAMS = TRACK_HEADER_SIZE / 2;
    /// <summary>Longest track: the pointers have 14 bits for the offset</summary>
    const int MAX_TRACK_LENGTH = 0x3FFF;
    /// <summary>Header byte 0 of a write protected image</summary>
    const byte WRITE_PROTECTED = 0xFF;
    /// <summary>Option: the image has one side</summary>
    const byte OPTION_SINGLE_SIDED = 0x10;
    /// <summary>Option: DEC RX02 disk (cw2dmk), FM IDs with modified MFM data</summary>
    const byte OPTION_RX02 = 0x20;
    /// <summary>Option: single density disk, its bytes stored once</summary>
    const byte OPTION_SINGLE_DENSITY = 0x40;
    /// <summary>Option: density is ignored, every byte stored once</summary>
    const byte OPTION_IGNORE_DENSITY = 0x80;
    /// <summary>Options that are defined</summary>
    const byte OPTIONS_MASK = OPTION_SINGLE_SIDED | OPTION_RX02 | OPTION_SINGLE_DENSITY | OPTION_IGNORE_DENSITY;
    /// <summary>Pointer flag: the ID address mark is in double density</summary>
    const ushort IDAM_DOUBLE_DENSITY = 0x8000;
    /// <summary>Pointer bits holding the offset of the ID address mark from the start of the track</summary>
    const ushort IDAM_OFFSET_MASK = 0x3FFF;
    /// <summary>ID address mark</summary>
    const byte ID_ADDRESS_MARK = 0xFE;
    /// <summary>Lowest data address mark, deleted data</summary>
    const byte DELETED_DATA_MARK = 0xF8;
    /// <summary>Highest data address mark, normal data</summary>
    const byte DATA_MARK = 0xFB;
    /// <summary>Sync byte, with a missing clock, before every double density mark</summary>
    const byte MFM_SYNC = 0xA1;
    /// <summary>Bytes after the ID field a single density controller looks for the data mark in (WD1771)</summary>
    const int FM_DATA_MARK_WINDOW = 30;
    /// <summary>Bytes after the ID field a double density controller looks for the data mark in (WD179x)</summary>
    const int MFM_DATA_MARK_WINDOW = 43;
}