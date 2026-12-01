// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Constants.cs
// Author(s)      : Ricardo Escobar <348416+REscobar@users.noreply.github.com>
//
// Component      : Disc image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Contains constants for Cso and Zso compressed disc images.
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

namespace Aaru.Images;

public partial class Cso
{
    static ReadOnlySpan<byte> ISO9660_HEADER => new byte[] { 0x01, 0x43, 0x44, 0x30, 0x30, 0x31, 0x01, };
    static ReadOnlySpan<byte> PSP_GAME_SYSTEM_ID => "PSP GAME"u8;
    static ReadOnlySpan<byte> PLAYSTATION => "PLAYSTATION"u8;
    static ReadOnlySpan<byte> BeginExtendedArea => "BEA01"u8;
    static ReadOnlySpan<byte> Nsr02 => "NSR02"u8;
    static ReadOnlySpan<byte> Nsr03 => "NSR03"u8;
    static ReadOnlySpan<byte> TerminatingExtendedArea => "TEA01"u8;
    const uint CSO_MAGIC = 0x4F534943; // "CISO" little-endian
    const uint ZSO_MAGIC = 0x4F53495A; // "ZISO" little-endian
    const uint ISO_LOGICAL_SECTOR_SIZE = 2048;
    const int HEADER_LENGTH = 24;
    const uint PLAIN_FLAG = 0x8000_0000;
    const int MAX_BLOCK_SIZE = 1 << 24;
    const int BLOCK_CACHE_SIZE = 16;
}