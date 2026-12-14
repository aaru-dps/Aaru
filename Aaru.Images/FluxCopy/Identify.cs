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
//     Identifies FluxCopy flux stream sets.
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
using System.Text.RegularExpressions;
using Aaru.CommonTypes.Interfaces;
using Aaru.Helpers;

namespace Aaru.Images;

public sealed partial class FluxCopy
{
    /// <summary>Name of a stream: track, and side from 1</summary>
    static readonly Regex _name = new("^@TR(?<track>\\d+)S(?<side>[12])@\\.FLX$",
                                      RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Name of a stream in a folder, compressed or not</summary>
    static readonly Regex _fileName = new("^@TR(?<track>\\d+)S(?<side>[12])@\\.FLX(\\.(gz|lz|xz|bz2|zst|zstd))?$",
                                          RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

#region IFluxImage Members

    /// <inheritdoc />
    public bool Identify(IFilter imageFilter)
    {
        if(!_name.IsMatch(imageFilter.Filename ?? "")) return false;

        Stream stream = imageFilter.GetDataForkStream();

        return HeaderLength(stream) >= 0;
    }

#endregion

    /// <summary>Gets how long the text header of a stream is, up to the byte 0 that ends it</summary>
    /// <returns>Its length, the 0 left out; -1 if the stream does not start with a text header</returns>
    static int HeaderLength(Stream stream)
    {
        int    length = (int)Math.Min(stream.Length, MAX_HEADER);
        byte[] buffer = new byte[length];
        stream.Position = 0;
        stream.EnsureRead(buffer, 0, length);

        int end = Array.IndexOf(buffer, (byte)0);

        if(end < 0) return -1;

        // Text: printable characters, tabs and line breaks
        for(int i = 0; i < end; i++)
        {
            if(buffer[i] is < 0x20 and not (0x09 or 0x0A or 0x0D) or 0x7F) return -1;
        }

        return end;
    }
}