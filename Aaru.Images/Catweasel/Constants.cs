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
//     Contains constants for Catweasel flux files.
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

public sealed partial class Catweasel
{
    /// <summary>Clock rate of a file sampled at 14.161 MHz</summary>
    const byte CLOCK_14MHZ = 1;
    /// <summary>Clock rate of a file sampled at 28.322 MHz</summary>
    const byte CLOCK_28MHZ = 2;

    /// <summary>Size of the header</summary>
    const int HEADER_SIZE = 128;
    /// <summary>Size of the header of a track</summary>
    const int TRACK_HEADER_SIZE = 8;

    /// <summary>"CWSF"</summary>
    static readonly byte[] _magic = "CWSF"u8.ToArray();
}