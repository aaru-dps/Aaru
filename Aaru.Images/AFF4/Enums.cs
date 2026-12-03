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
//     Contains enumerations for AFF4 images.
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

public sealed partial class Aff4
{
    /// <summary>Compression of image stream chunks</summary>
    enum Codec : byte
    {
        Stored,
        Snappy,
        Lz4,
        Deflate,
        Zlib
    }

    /// <summary>Kind of map target</summary>
    enum TargetKind : byte
    {
        /// <summary>An image stream in the container</summary>
        Stream,
        /// <summary>A symbolic stream repeating a byte</summary>
        Repeat,
        /// <summary>Data that was not acquired</summary>
        Unknown,
        /// <summary>Data that could not be read</summary>
        Unreadable
    }
}