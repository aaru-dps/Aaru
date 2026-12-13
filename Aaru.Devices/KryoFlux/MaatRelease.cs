// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : MaatRelease.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : KryoFlux boards.
//
// --[ Description ] ----------------------------------------------------------
//
//     The Ma'at release Aaru carries. Written by firmware/maat/update.sh.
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

namespace Aaru.Devices.KryoFlux;

/// <summary>The Ma'at release embedded in Aaru, as firmware/maat/update.sh built it</summary>
static class MaatRelease
{
    /// <summary>Major version, as its image header says</summary>
    internal const byte MAJOR = 1;
    /// <summary>Minor version, as its image header says</summary>
    internal const byte MINOR = 0;
    /// <summary>Release tag in Ma'at's repository</summary>
    internal const string TAG = "20261212-3";
    /// <summary>Commit of the release in Ma'at's repository, where its source is</summary>
    internal const string COMMIT = "fb6a1c8c14fc010561712c28ca0afafece42ab50";
    /// <summary>Size of the image, in bytes</summary>
    internal const int SIZE = 18667;
    /// <summary>SHA-256 of the image, before any serial number is written into it</summary>
    internal const string SHA256 = "d000dd3e71640a7a3b9cc5ec1f14ed666c65b933c3762e504f00927dea1d7868";
}