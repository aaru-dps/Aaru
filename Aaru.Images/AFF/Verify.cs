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
//     Verifies Advanced Forensic Format (AFF) images.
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
using System.Linq;
using Aaru.Checksums;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.Logging;

namespace Aaru.Images;

public sealed partial class Aff
{
    const uint SECTORS_TO_HASH = 256;

#region IVerifiableImage Members

    /// <inheritdoc />
    public bool? VerifyMediaImage()
    {
        List<(string name, byte[] expected, IChecksum context)> hashes = [];

        byte[] md5    = ReadSegmentData(SEGMENT_MD5);
        byte[] sha1   = ReadSegmentData(SEGMENT_SHA1);
        byte[] sha256 = ReadSegmentData(SEGMENT_SHA256);

        if(md5 is { Length: 16 }) hashes.Add((SEGMENT_MD5, md5, new Md5Context()));

        if(sha1 is { Length: 20 }) hashes.Add((SEGMENT_SHA1, sha1, new Sha1Context()));

        if(sha256 is { Length: 32 }) hashes.Add((SEGMENT_SHA256, sha256, new Sha256Context()));

        if(hashes.Count == 0) return null;

        ulong remaining = _imageSize;

        for(ulong sector = 0; sector < _imageInfo.Sectors; sector += SECTORS_TO_HASH)
        {
            uint count = (uint)Math.Min(SECTORS_TO_HASH, _imageInfo.Sectors - sector);

            ErrorNumber errno = ReadSectors(sector, false, count, out byte[] buffer, out _);

            if(errno != ErrorNumber.NoError) return null;

            // The hashes cover the image size, not a whole last sector
            uint toHash = (uint)Math.Min((ulong)buffer.Length, remaining);
            remaining -= toHash;

            foreach((string _, byte[] _, IChecksum context) in hashes) context.Update(buffer, toHash);
        }

        bool result = true;

        foreach((string name, byte[] expected, IChecksum context) in hashes)
        {
            bool matches = context.Final().SequenceEqual(expected);

            AaruLogging.Debug(MODULE_NAME, "{0} {1}", name, matches ? "matches" : "does not match");

            result &= matches;
        }

        return result;
    }

#endregion
}