// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : TeleDiskLzw.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Compression algorithms.
//
// --[ Description ] ----------------------------------------------------------
//
//     Decompresses the LZW variant of the advanced compression of TeleDisk
//     1.x disk images.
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

namespace Aaru.Compression;

/// <summary>
///     Implements the LZW decompression of the advanced compression of TeleDisk 1.x, which TeleDisk 2.x replaced with
///     LZHUF. The data is a run of chunks, each one a 16-bit count of its bits divided by 4 and then 12-bit codes, all
///     read least significant bit first with no padding between chunks. Every chunk starts with a new dictionary, which
///     stops growing when full; there are no clear or stop codes.
/// </summary>
public static class TeleDiskLzw
{
    const int CODE_BITS   = 12;
    const int HEADER_BITS = 16;
    const int MAX_CODE    = (1 << CODE_BITS) - 1;

    /// <summary>Decompresses TeleDisk 1.x LZW data</summary>
    /// <param name="input">Compressed data, the file after its 12-byte header</param>
    /// <returns>The decompressed data, or <c>null</c> if it is not valid</returns>
    public static byte[] Decompress(byte[] input)
    {
        var  output    = new List<byte>(input.Length * 3);
        var  prefixes  = new int[MAX_CODE + 1];
        var  suffixes  = new byte[MAX_CODE + 1];
        var  firsts    = new byte[MAX_CODE + 1];
        var  stack     = new byte[MAX_CODE + 1];
        long bitOffset = 0;
        long totalBits = (long)input.Length * 8;

        int ReadBits(int count)
        {
            var value = 0;

            for(var i = 0; i < count; i++, bitOffset++)
                if((input[bitOffset >> 3] & 1 << (int)(bitOffset & 7)) != 0)
                    value |= 1 << i;

            return value;
        }

        while(bitOffset + HEADER_BITS <= totalBits)
        {
            int chunkBits = ReadBits(HEADER_BITS) * 4;
            int next      = 256;
            int previous  = -1;

            for(var used = 0; used < chunkBits; used += CODE_BITS)
            {
                // The data ends with the last whole code
                if(bitOffset + CODE_BITS > totalBits) return output.ToArray();

                int code = ReadBits(CODE_BITS);

                // A code not yet in the dictionary can only be the one about to be added: the previous string and
                // its own first byte
                int  known = code;
                var  depth = 0;
                byte first;

                if(code >= next)
                {
                    if(code != next || previous < 0) return null;

                    known = previous;
                }

                for(int c = known; c >= 256; c = prefixes[c]) stack[depth++] = suffixes[c];

                first          = (byte)(known >= 256 ? firsts[known] : known);
                stack[depth++] = first;

                for(int i = depth - 1; i >= 0; i--) output.Add(stack[i]);

                if(code >= next) output.Add(first);

                if(previous >= 0 && next <= MAX_CODE)
                {
                    prefixes[next] = previous;
                    suffixes[next] = first;
                    firsts[next]   = previous >= 256 ? firsts[previous] : (byte)previous;
                    next++;
                }

                previous = code;
            }
        }

        return output.ToArray();
    }
}
