// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Verify.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Verifies AFF4 images.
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
using System.Collections.Generic;
using Aaru.Checksums;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.Logging;

namespace Aaru.Images;

public sealed partial class Aff4
{
#region IVerifiableImage Members

    /// <inheritdoc />
    /// <remarks>The hashes AFF4 stores for the data cover each image stream, so they are checked per stream</remarks>
    public bool? VerifyMediaImage()
    {
        bool? result = null;

        for(int s = 0; s < _imageStreams.Count; s++)
        {
            ImageStream stream = _imageStreams[s];

            List<(string expected, IChecksum context)> hashes = [];

            foreach(string hash in stream.Hashes)
            {
                switch(hash.Length)
                {
                    case 32:
                        hashes.Add((hash, new Md5Context()));

                        break;
                    case 40:
                        hashes.Add((hash, new Sha1Context()));

                        break;
                }
            }

            if(hashes.Count == 0) continue;

            ulong chunks = (stream.Size + stream.ChunkSize - 1) / stream.ChunkSize;

            for(ulong c = 0; c < chunks; c++)
            {
                ErrorNumber errno = ReadChunk(s, c, out byte[] chunk);

                if(errno != ErrorNumber.NoError) return null;

                chunk ??= new byte[stream.ChunkSize];

                uint length = (uint)Math.Min(stream.ChunkSize, stream.Size - c * stream.ChunkSize);

                foreach((string _, IChecksum context) in hashes) context.Update(chunk, length);
            }

            foreach((string expected, IChecksum context) in hashes)
            {
                string computed = Convert.ToHexStringLower(context.Final());
                bool   matches  = computed.Equals(expected, StringComparison.OrdinalIgnoreCase);

                AaruLogging.Debug(MODULE_NAME,
                                  "Stream {0} hash {1} {2}",
                                  stream.Urn,
                                  expected,
                                  matches ? "matches" : "does not match");

                result = (result ?? true) && matches;
            }
        }

        return result;
    }

#endregion
}