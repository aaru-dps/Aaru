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
//     Contains constants for Famicom Disk System disk images (.fds).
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

public sealed partial class Fds
{
    /// <summary>Bytes of the header</summary>
    const int HEADER_SIZE = 16;
    /// <summary>Bytes of a side</summary>
    const int SIDE_SIZE = 65500;
    /// <summary>Most sides an image holds: 26 letters</summary>
    const int MAX_SIDES = 26;
    /// <summary>Name of the option that writes the header</summary>
    const string HEADER_OPTION = "header";

    /// <summary>The header's signature</summary>
    static readonly byte[] _signature = "FDS\u001A"u8.ToArray();

    /// <summary>What the disk information block holds after its type byte</summary>
    static readonly byte[] _diskInfoMagic = "*NINTENDO-HVC*"u8.ToArray();
}