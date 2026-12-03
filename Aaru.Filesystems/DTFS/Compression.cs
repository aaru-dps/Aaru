// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Compression.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : SCO DeskTop File System plugin.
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

namespace Aaru.Filesystems;

/// <inheritdoc />
public sealed partial class DTFS
{
    /// <summary>
    ///     Expands LZW compressed data, as written by the only compression algorithm of DTFS (algorithm 1). Codes
    ///     start at 9 bits and grow up to 13 bits, packed least significant bit first, with the dictionary frozen
    ///     once full. One page is compressed at a time and its stream continues across the stored bytes of each of
    ///     its segments.
    /// </summary>
    /// <param name="streams">Compressed bytes of each segment</param>
    /// <param name="lengths">Valid bytes in each stream</param>
    /// <param name="output">Buffer to expand to</param>
    /// <param name="outputOffset">Offset in the buffer to expand to</param>
    /// <param name="expected">Bytes to expand</param>
    /// <returns>Bytes expanded</returns>
    static int Expand(byte[][] streams, int[] lengths, byte[] output, int outputOffset, int expected)
    {
        if(streams.Length == 0 || expected <= 0) return 0;

        ushort[] prefix = new ushort[LZW_MAX_CODES];
        byte[]   suffix = new byte[LZW_MAX_CODES];
        byte[]   stack  = new byte[LZW_MAX_CODES];
        int      stream = 0;
        int      bit    = 0;
        int      bits   = LZW_INITIAL_BITS;
        int      max    = (1 << bits) - 1;
        int      next   = LZW_FIRST_CODE;
        int      end    = outputOffset + expected;
        int      pos    = outputOffset;

        if(end > output.Length) end = output.Length;

        for(int i = 0; i < 256; i++) suffix[i] = (byte)i;

        int oldCode = GetCode();

        if(oldCode < 0 || oldCode > 0xFF) return 0;

        byte finChar = (byte)oldCode;
        output[pos++] = finChar;

        while(pos < end)
        {
            if(next > max)
            {
                bits++;
                max = bits == LZW_MAX_BITS ? LZW_MAX_CODES : (1 << bits) - 1;
            }

            int code = GetCode();

            if(code < 0) break;

            int incoming = code;
            int sp       = 0;

            // The code being defined, KwKwK
            if(code >= next)
            {
                stack[sp++] = finChar;
                code        = oldCode;
            }

            while(code > 0xFF && sp < stack.Length)
            {
                stack[sp++] = suffix[code];
                code        = prefix[code];
            }

            finChar     = (byte)code;
            stack[sp++] = finChar;

            while(sp > 0 && pos < end) output[pos++] = stack[--sp];

            if(next < LZW_MAX_CODES)
            {
                prefix[next] = (ushort)oldCode;
                suffix[next] = finChar;
                next++;
            }

            oldCode = incoming;
        }

        return pos - outputOffset;

        // Gets the next code, moving to the next stream when the current one runs out of bits
        int GetCode()
        {
            while(stream < streams.Length && bit + bits > lengths[stream] * 8)
            {
                stream++;
                bit = 0;
            }

            if(stream >= streams.Length) return -1;

            byte[] data  = streams[stream];
            int    value = 0;

            for(int i = 0; i < bits; i++, bit++)
                if((data[bit >> 3] & 1 << (bit & 7)) != 0)
                    value |= 1 << i;

            return value;
        }
    }
}