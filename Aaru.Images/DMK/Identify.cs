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
//     Identifies David Keil's TRS-80 DMK disk images.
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

public sealed partial class Dmk
{
#region IMediaImage Members

    /// <inheritdoc />
    public bool Identify(IFilter imageFilter)
    {
        Stream stream = imageFilter.GetDataForkStream();

        if(stream.Length < HEADER_SIZE + TRACK_HEADER_SIZE) return false;

        byte[] header = new byte[HEADER_SIZE];
        stream.Seek(0, SeekOrigin.Begin);
        stream.EnsureRead(header, 0, HEADER_SIZE);

        if(!ValidHeader(header, stream.Length, out int tracks, out int heads, out int trackLength)) return false;

        // Every track's table of ID address marks must point, in order, to ID address marks
        byte[] track = new byte[trackLength];

        for(int i = 0; i < tracks * heads; i++)
        {
            stream.Seek(HEADER_SIZE + (long)i * trackLength, SeekOrigin.Begin);
            stream.EnsureRead(track, 0, trackLength);

            if(!ValidTrack(track)) return false;
        }

        return true;
    }

#endregion

    /// <summary>Checks a DMK header against the size of the file</summary>
    /// <param name="header">The 16 bytes of the header</param>
    /// <param name="fileLength">Size of the file</param>
    /// <param name="tracks">Tracks per side</param>
    /// <param name="heads">Sides</param>
    /// <param name="trackLength">Bytes per track, its table of pointers included</param>
    /// <returns><c>true</c> if it is the header of a DMK image of that size</returns>
    static bool ValidHeader(byte[] header, long fileLength, out int tracks, out int heads, out int trackLength)
    {
        tracks      = header[1];
        heads       = (header[4] & OPTION_SINGLE_SIDED) != 0 ? 1 : 2;
        trackLength = BitConverter.ToUInt16(header, 2);

        if(header[0] != 0 && header[0] != WRITE_PROTECTED) return false;

        if((header[4] & ~OPTIONS_MASK) != 0) return false;

        // Byte 5 is cw2dmk's quirks; 6 to 11 are reserved; 12 to 15 are 0 for an image, not a real drive's description
        for(int i = 6; i < HEADER_SIZE; i++)
            if(header[i] != 0)
                return false;

        if(tracks == 0 || trackLength <= TRACK_HEADER_SIZE || trackLength > MAX_TRACK_LENGTH) return false;

        return fileLength == HEADER_SIZE + (long)tracks * heads * trackLength;
    }

    /// <summary>Checks the table of ID address mark pointers of a track</summary>
    /// <param name="track">The track, its table included</param>
    /// <returns><c>true</c> if each pointer, up to the first empty one, points past the last to an ID mark</returns>
    static bool ValidTrack(byte[] track)
    {
        int  previous = TRACK_HEADER_SIZE - 1;
        bool ended    = false;

        for(int i = 0; i < MAX_IDAMS; i++)
        {
            ushort entry = BitConverter.ToUInt16(track, i * 2);

            if(entry == 0)
            {
                ended = true;

                continue;
            }

            int offset = entry & IDAM_OFFSET_MASK;

            if(ended || offset <= previous || offset >= track.Length || track[offset] != ID_ADDRESS_MARK) return false;

            previous = offset;
        }

        return true;
    }
}