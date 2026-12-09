// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : CisCopyLzw.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Compression algorithms.
//
// --[ Description ] ----------------------------------------------------------
//
//     Decompresses the LZW variant used by CisCopy's "normal" compression of
//     DC-File disk images, reverse engineered from CCOPY.EXE.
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
///     Implements the LZW decompression used by CisCopy's "normal" compression. Codes are 9 to 12 bits long, read
///     most significant bit first. There is no clear code: once the dictionary is full it starts again from code 256.
/// </summary>
public static class CisCopyLzw
{
    const int DICT_SIZE  = 4096;
    const int FIRST_CODE = 0x100;
    const int LAST_CODE  = 0xFFF;

    /// <summary>Set to <c>true</c> if this algorithm is supported, <c>false</c> otherwise.</summary>
    public static bool IsSupported => true;

    /// <summary>Decodes a buffer compressed with CisCopy's LZW.</summary>
    /// <param name="source">Encoded buffer.</param>
    /// <param name="sourceLength">Number of valid bytes in <paramref name="source" />.</param>
    /// <param name="destination">Buffer where to write the decoded data.</param>
    /// <returns>
    ///     The number of decoded bytes written to <paramref name="destination" />, or <c>-1</c> on decompression
    ///     failure.
    /// </returns>
    public static int DecodeBuffer(byte[] source, int sourceLength, byte[] destination)
    {
        if(source == null || destination == null || sourceLength < 0 || sourceLength > source.Length) return -1;

        if(sourceLength == 0) return 0;

        ushort[] prefix = new ushort[DICT_SIZE];
        byte[]   suffix = new byte[DICT_SIZE];
        byte[]   stack  = new byte[DICT_SIZE];

        int inPos    = 0;
        int bitsLeft = 8;
        int width    = 9;
        int next     = FIRST_CODE;
        int outPos   = 0;
        int first;

        int ReadCode()
        {
            switch(next)
            {
                case 0x100:
                    width = 9;

                    break;
                case 0x200:
                    width = 10;

                    break;
                case 0x400:
                    width = 11;

                    break;
                case 0x800:
                    width = 12;

                    break;
            }

            int value = 0;

            for(int i = 0; i < width; i++)
            {
                if(bitsLeft == 0)
                {
                    bitsLeft = 8;
                    inPos++;
                }

                bitsLeft--;

                // CCOPY reads past the end of the data while fetching the last code, use zeros
                int b = inPos < sourceLength ? source[inPos] : 0;
                value = value << 1 | b >> bitsLeft & 1;
            }

            return value;
        }

        // Outputs the string for a code and returns its first character, or -1 if the chain loops
        int Output(int code)
        {
            int depth = 0;

            while(code >= FIRST_CODE)
            {
                // A corrupt stream can make the chain loop
                if(depth >= DICT_SIZE - 1) return -1;

                stack[depth++] = suffix[code];
                code           = prefix[code];
            }

            stack[depth++] = (byte)code;

            int head = code;

            while(depth > 0)
            {
                depth--;

                if(outPos < destination.Length) destination[outPos] = stack[depth];

                outPos++;
            }

            return head;
        }

        int old = ReadCode();

        if(old >= FIRST_CODE) return -1;

        first = Output(old);

        while(true)
        {
            int code = ReadCode();

            if(inPos > sourceLength) break;

            if(code < next)
            {
                first          = Output(code);
                prefix[next]   = (ushort)old;
                suffix[next++] = (byte)first;
            }
            else if(code == next)
            {
                prefix[next]   = (ushort)old;
                suffix[next++] = (byte)first;
                first          = Output(code);
            }
            else
                return -1;

            if(first < 0) return -1;

            if(next > LAST_CODE) next = FIRST_CODE;

            old = code;
        }

        return outPos < destination.Length ? outPos : destination.Length;
    }
}