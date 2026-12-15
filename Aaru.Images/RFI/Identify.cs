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
//     Identifies bbc-fdc Raw Flux Images.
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

using System.Collections.Generic;
using System.IO;
using Aaru.CommonTypes.Interfaces;
using Aaru.Helpers;

namespace Aaru.Images;

public sealed partial class Rfi
{
#region IFluxImage Members

    /// <inheritdoc />
    public bool Identify(IFilter imageFilter)
    {
        Stream stream = imageFilter.GetDataForkStream();

        return ReadFileMetadata(stream, out _, out _);
    }

#endregion

    /// <summary>
    ///     Checks the magic and the file metadata, which must tell a number of tracks and be followed by the end of the
    ///     file or by a track's metadata
    /// </summary>
    /// <param name="stream">The image</param>
    /// <param name="fields">Gets the file metadata</param>
    /// <param name="end">Gets where the file metadata ends</param>
    /// <returns><c>true</c> if the image is a Raw Flux Image</returns>
    static bool ReadFileMetadata(Stream stream, out Dictionary<string, string> fields, out long end)
    {
        fields = null;
        end    = 0;

        if(stream.Length < _magic.Length + 2) return false;

        byte[] magic = new byte[_magic.Length];
        stream.Position = 0;
        stream.EnsureRead(magic, 0, magic.Length);

        for(int i = 0; i < magic.Length; i++)
            if(magic[i] != _magic[i])
                return false;

        if(!TryReadMetadata(stream, _magic.Length, out fields, out int length)) return false;

        // bbc-fdc refuses images that do not say how many tracks they have
        if(!TryGetNumber(fields, KEY_TRACKS, out ulong tracks) || tracks == 0) return false;

        end = _magic.Length + length;

        if(end == stream.Length) return true;

        stream.Position = end;

        return stream.ReadByte() == '{';
    }
}