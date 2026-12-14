// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Identify.cs
// Author(s)      : Rebecca Wallander <sakcheen+github@gmail.com>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Identifies HxC Stream flux images.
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
// Copyright © 2011-2026 Rebecca Wallander
// ****************************************************************************/

using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Aaru.CommonTypes.Interfaces;
using Aaru.Helpers;

namespace Aaru.Images;

[SuppressMessage("ReSharper", "UnusedType.Global")]
public sealed partial class HxCStream
{
#region IFluxImage Members

    /// <inheritdoc />
    public bool Identify(IFilter imageFilter)
    {
        // Named as the files of a set are, and starting with a whole chunk whose CRC32 is right
        if(!Regex.IsMatch(imageFilter.Filename, TRACK_FILE_PATTERN, RegexOptions.IgnoreCase)) return false;

        Stream stream = imageFilter.GetDataForkStream();
        stream.Seek(0, SeekOrigin.Begin);

        if(stream.Length < CHUNK_HEADER_SIZE + 4) return false;

        byte[] header = new byte[CHUNK_HEADER_SIZE];
        stream.EnsureRead(header, 0, CHUNK_HEADER_SIZE);

        if(!_hxcStreamSignature.SequenceEqual(header[..4])) return false;

        uint size = BitConverter.ToUInt32(header, 4);

        if(size < CHUNK_HEADER_SIZE + 4 || size > stream.Length) return false;

        byte[] chunk = new byte[size];
        stream.Seek(0, SeekOrigin.Begin);
        stream.EnsureRead(chunk, 0, (int)size);

        return ChunkCrc32(chunk, 0, (int)size - 4) == BitConverter.ToUInt32(chunk, (int)size - 4);
    }

#endregion
}