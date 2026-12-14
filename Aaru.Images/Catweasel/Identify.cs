// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Identify.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Identifies Catweasel flux files.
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
using System.IO;
using Aaru.CommonTypes.Interfaces;
using Aaru.Helpers;

namespace Aaru.Images;

public sealed partial class Catweasel
{
#region IFluxImage Members

    /// <inheritdoc />
    public bool Identify(IFilter imageFilter)
    {
        Stream stream = imageFilter.GetDataForkStream();

        return ReadHeader(stream, out _);
    }

#endregion

    /// <summary>Reads the header of a CWF file and checks it, and the header of its first track</summary>
    /// <returns><c>true</c> if the stream is a CWF file this plugin can read</returns>
    static bool ReadHeader(Stream stream, out Header header)
    {
        header = default(Header);

        if(stream.Length < HEADER_SIZE + TRACK_HEADER_SIZE) return false;

        byte[] buffer = new byte[HEADER_SIZE + TRACK_HEADER_SIZE];
        stream.Position = 0;
        stream.EnsureRead(buffer, 0, buffer.Length);

        if(!buffer.AsSpan(0, 4).SequenceEqual(_magic)) return false;

        header = Marshal.ByteArrayToStructureLittleEndian<Header>(buffer, 0, HEADER_SIZE);

        TrackHeader first = Marshal.ByteArrayToStructureLittleEndian<TrackHeader>(buffer, HEADER_SIZE,
                                                                                  TRACK_HEADER_SIZE);

        // Only the two clock rates FluxEngine knows are understood; tracks are laid out cylinder by cylinder
        return header.clockRate is CLOCK_14MHZ or CLOCK_28MHZ && header.cylinders > 0 && header.heads is 1 or 2 &&
               header.step is >= 1 and <= 4 && first.length >= TRACK_HEADER_SIZE &&
               first.length <= stream.Length - HEADER_SIZE && first.head < header.heads &&
               first.cylinder < header.cylinders;
    }
}