// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Enums.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Contains enumerations for FluxEngine flux files.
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

public sealed partial class FluxEngine
{
    /// <summary>Drive an FL2 file was read with (<c>DriveType</c> of <c>fl2.proto</c>)</summary>
    enum DriveType
    {
        Unknown    = 0,
        FortyTrack = 1,
        EightyTrack = 2,
        AppleII    = 3
    }

    /// <summary>Tracks of the format an FL2 file holds (<c>FormatType</c> of <c>fl2.proto</c>)</summary>
    enum FormatType
    {
        Unknown     = 0,
        FortyTrack  = 1,
        EightyTrack = 2
    }

    /// <summary>Bytecode the flux of a file is written in</summary>
    enum Bytecode
    {
        /// <summary>SQLite versions 0 and 1: intervals, no index pulses</summary>
        Intervals,
        /// <summary>SQLite version 2: tick counts and opcodes for transitions and index pulses</summary>
        Opcodes,
        /// <summary>SQLite version 3 and FL2: six-bit tick counts with transition and index bits</summary>
        SixBit
    }
}