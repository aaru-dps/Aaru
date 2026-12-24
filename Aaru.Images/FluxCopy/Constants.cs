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
//     Contains constants for FluxCopy flux stream sets.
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

public sealed partial class FluxCopy
{
    /// <summary>Duration of a tick, in picoseconds: 40 ns, a 25 MHz clock</summary>
    const ulong RESOLUTION = 40000;
    /// <summary>Longest text header looked for</summary>
    const int MAX_HEADER = 4096;
    /// <summary>An index or sector hole</summary>
    const byte OP_INDEX = 0x08;
    /// <summary>The end of the stream</summary>
    const byte OP_STOP = 0x0D;
    /// <summary>Shortest flux interval, in ticks: bytes below are opcodes</summary>
    const byte MIN_INTERVAL = 32;
}