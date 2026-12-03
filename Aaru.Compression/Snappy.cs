// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Snappy.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Compression algorithms.
//
// --[ Description ] ----------------------------------------------------------
//
//     Decompresses data in the Snappy raw block format.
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

namespace Aaru.Compression;

/// <summary>Implements the Snappy decompression algorithm, raw block format (not the framed format)</summary>
public static class Snappy
{
    /// <summary>Set to <c>true</c> if this algorithm is supported, <c>false</c> otherwise.</summary>
    public static bool IsSupported => true;

    /// <summary>Gets the uncompressed length stored at the start of a Snappy block</summary>
    /// <param name="source">Encoded buffer</param>
    /// <returns>The uncompressed length, or -1 if the preamble is invalid</returns>
    public static long GetUncompressedLength(byte[] source)
    {
        if(source is null) return -1;

        int pos = 0;

        return ReadPreamble(source, ref pos);
    }

    /// <summary>Decodes a buffer compressed with Snappy</summary>
    /// <param name="source">Encoded buffer</param>
    /// <param name="destination">Buffer where to write the decoded data</param>
    /// <returns>The number of decoded bytes, or -1 on error</returns>
    public static int DecodeBuffer(byte[] source, byte[] destination)
    {
        if(source is null || destination is null) return -1;

        int  srcPos = 0;
        long length = ReadPreamble(source, ref srcPos);

        if(length < 0 || length > destination.Length) return -1;

        int dstPos = 0;

        while(srcPos < source.Length)
        {
            byte tag = source[srcPos++];
            int  copyLength;
            int  offset;

            switch(tag & 0x03)
            {
                // Literal
                case 0:
                    int literalLength = tag >> 2;

                    if(literalLength >= 60)
                    {
                        int extraBytes = literalLength - 59;

                        if(srcPos + extraBytes > source.Length) return -1;

                        literalLength = 0;

                        for(int i = 0; i < extraBytes; i++) literalLength |= source[srcPos++] << i * 8;

                        if(literalLength < 0) return -1;
                    }

                    literalLength++;

                    if(srcPos + literalLength > source.Length || dstPos + literalLength > length) return -1;

                    Array.Copy(source, srcPos, destination, dstPos, literalLength);
                    srcPos += literalLength;
                    dstPos += literalLength;

                    continue;

                // Copy with 1-byte offset
                case 1:
                    if(srcPos + 1 > source.Length) return -1;

                    copyLength = (tag >> 2 & 0x07) + 4;
                    offset     = (tag >> 5) << 8 | source[srcPos++];

                    break;

                // Copy with 2-byte offset
                case 2:
                    if(srcPos + 2 > source.Length) return -1;

                    copyLength =  (tag >> 2) + 1;
                    offset     =  source[srcPos] | source[srcPos + 1] << 8;
                    srcPos     += 2;

                    break;

                // Copy with 4-byte offset
                default:
                    if(srcPos + 4 > source.Length) return -1;

                    copyLength = (tag >> 2) + 1;

                    offset = source[srcPos]           | source[srcPos + 1] << 8 | source[srcPos + 2] << 16 |
                             source[srcPos + 3] << 24;

                    srcPos += 4;

                    break;
            }

            if(offset <= 0 || offset > dstPos || dstPos + copyLength > length) return -1;

            // Copies may overlap their own output, so they must go byte by byte when they do
            if(offset >= copyLength)
                Array.Copy(destination, dstPos - offset, destination, dstPos, copyLength);
            else
            {
                for(int i = 0; i < copyLength; i++) destination[dstPos + i] = destination[dstPos - offset + i];
            }

            dstPos += copyLength;
        }

        return dstPos == length ? dstPos : -1;
    }

    static long ReadPreamble(byte[] source, ref int pos)
    {
        long value = 0;

        for(int shift = 0; shift < 35; shift += 7)
        {
            if(pos >= source.Length) return -1;

            byte b = source[pos++];
            value |= (long)(b & 0x7F) << shift;

            if((b & 0x80) == 0) return value > int.MaxValue ? -1 : value;
        }

        return -1;
    }
}