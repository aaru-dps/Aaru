// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Sixpack.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Compression algorithms.
//
// --[ Description ] ----------------------------------------------------------
//
//     Decompresses Philip Gage's SIXPACK algorithm, adaptive Huffman coding of
//     literals and LZ77 copies, as used by XPACK's diskette images.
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

namespace Aaru.Compression;

/// <summary>
///     Implements the decompression of Philip Gage's SIXPACK algorithm: literals and LZ77 copies coded with an
///     adaptive Huffman tree. Copies are 3 to 64 bytes long and reach back up to 21839 bytes, in six distance ranges.
///     Huffman codes are read most significant bit first and copy distances least significant bit first.
/// </summary>
public static class Sixpack
{
    const int MIN_COPY        = 3;
    const int MAX_COPY        = 64;
    const int COPY_RANGES     = 6;
    const int CODES_PER_RANGE = MAX_COPY - MIN_COPY + 1;
    const int TERMINATE       = 256;
    const int FIRST_CODE      = 257;
    const int MAX_CHAR        = FIRST_CODE + COPY_RANGES * CODES_PER_RANGE - 1;
    const int SUCC_MAX        = MAX_CHAR + 1;
    const int TWICE_MAX       = 2 * MAX_CHAR + 1;
    const int ROOT            = 1;
    const int MAX_FREQ        = 2000;

    static readonly int[] _copyBits = [4, 6, 8, 10, 12, 14];
    static readonly int[] _copyMin  = [0, 16, 80, 336, 1360, 5456];

    /// <summary>Size of the circular history buffer, the longest distance plus the longest copy</summary>
    const int MAX_SIZE = 5456 + (1 << 14) - 1 + MAX_COPY;

    /// <summary>Set to <c>true</c> if this algorithm is supported, <c>false</c> otherwise.</summary>
    public static bool IsSupported => true;

    /// <summary>Decodes a buffer compressed with SIXPACK, up to its terminating code.</summary>
    /// <param name="source">Encoded buffer.</param>
    /// <param name="sourceLength">Number of valid bytes in <paramref name="source" />.</param>
    /// <param name="destination">Buffer where to write the decoded data.</param>
    /// <returns>
    ///     The number of decoded bytes written to <paramref name="destination" />, or <c>-1</c> on decompression
    ///     failure, including data that does not fit in <paramref name="destination" />.
    /// </returns>
    public static int DecodeBuffer(byte[] source, int sourceLength, byte[] destination)
    {
        if(source == null || destination == null || sourceLength < 0 || sourceLength > source.Length) return -1;

        if(sourceLength == 0) return 0;

        int[] left  = new int[MAX_CHAR  + 1];
        int[] right = new int[MAX_CHAR  + 1];
        int[] up    = new int[TWICE_MAX + 1];
        int[] freq  = new int[TWICE_MAX + 1];

        for(int i = 2; i <= TWICE_MAX; i++)
        {
            up[i]   = i / 2;
            freq[i] = 1;
        }

        for(int i = 1; i <= MAX_CHAR; i++)
        {
            left[i]  = 2 * i;
            right[i] = 2 * i + 1;
        }

        int inPos   = 0;
        int bitMask = 0;
        int current = 0;

        int InputBit()
        {
            if(bitMask == 0)
            {
                // The original decoders read past the end of the data, use zeros
                current = inPos < sourceLength ? source[inPos] : 0;
                inPos++;
                bitMask = 0x80;
            }

            int bit = (current & bitMask) != 0 ? 1 : 0;
            bitMask >>= 1;

            return bit;
        }

        int InputCode(int bits)
        {
            int code = 0;

            for(int i = 0; i < bits; i++)
                if(InputBit() == 1)
                    code |= 1 << i;

            return code;
        }

        void UpdateFreq(int a, int b)
        {
            do
            {
                freq[up[a]] = freq[a] + freq[b];
                a           = up[a];

                if(a == ROOT) continue;

                b = left[up[a]] == a ? right[up[a]] : left[up[a]];
            } while(a != ROOT);

            if(freq[ROOT] != MAX_FREQ) return;

            for(int i = 1; i <= TWICE_MAX; i++) freq[i] >>= 1;
        }

        void UpdateModel(int code)
        {
            int a = code + SUCC_MAX;
            freq[a]++;

            if(up[a] == ROOT) return;

            int ua = up[a];
            UpdateFreq(a, left[ua] == a ? right[ua] : left[ua]);

            do
            {
                int uua = up[ua];
                int b   = left[uua] == ua ? right[uua] : left[uua];

                if(freq[a] > freq[b])
                {
                    if(left[uua] == ua)
                        right[uua] = a;
                    else
                        left[uua] = a;

                    int c;

                    if(left[ua] == a)
                    {
                        left[ua] = b;
                        c        = right[ua];
                    }
                    else
                    {
                        right[ua] = b;
                        c         = left[ua];
                    }

                    up[b] = ua;
                    up[a] = uua;
                    UpdateFreq(b, c);
                    a = b;
                }

                a  = up[a];
                ua = up[a];
            } while(ua != ROOT);
        }

        int UncompressChar()
        {
            int a = ROOT;

            do
                a = InputBit() == 1 ? right[a] : left[a];
            while(a <= MAX_CHAR);

            a -= SUCC_MAX;
            UpdateModel(a);

            return a;
        }

        byte[] buffer = new byte[MAX_SIZE];
        int    n      = 0;
        int    outPos = 0;

        while(true)
        {
            // Data ended without a terminating code
            if(inPos > sourceLength) return -1;

            int c = UncompressChar();

            if(c == TERMINATE) break;

            if(c < 256)
            {
                if(outPos >= destination.Length) return -1;

                destination[outPos++] = (byte)c;
                buffer[n++]           = (byte)c;

                if(n == MAX_SIZE) n = 0;

                continue;
            }

            int t      = c - FIRST_CODE;
            int index  = t / CODES_PER_RANGE;
            int length = t + MIN_COPY - index * CODES_PER_RANGE;
            int dist   = InputCode(_copyBits[index]) + length + _copyMin[index];

            if(outPos + length > destination.Length) return -1;

            int j = n;
            int k = n - dist;

            if(k < 0) k += MAX_SIZE;

            for(int i = 0; i < length; i++)
            {
                buffer[j]             = buffer[k];
                destination[outPos++] = buffer[k];

                if(++j == MAX_SIZE) j = 0;
                if(++k == MAX_SIZE) k = 0;
            }

            n += length;

            if(n >= MAX_SIZE) n -= MAX_SIZE;
        }

        return outPos;
    }
}