// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Unpack.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disc image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Unpacks the compressed blocks of SPS CT Raw tracks.
//
// --[ License ] --------------------------------------------------------------
//
//     Permission is hereby granted, free of charge, to any person obtaining a
//     copy of this software and associated documentation files (the
//     "Software"), to deal in the Software without restriction, including
//     without limitation the rights to use, copy, modify, merge, publish,
//     distribute, sublicense, and/or sell copies of the Software, and to
//     permit persons to whom the Software is furnished to do so, subject to
//     the following conditions:
//
//     The above copyright notice and this permission notice shall be included
//     in all copies or substantial portions of the Software.
//
//     THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS
//     OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF
//     MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT.
//     IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY
//     CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT,
//     TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE
//     SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO.Hashing;

namespace Aaru.Images;

[SuppressMessage("ReSharper", "UnusedType.Global")]
public sealed partial class CTRaw
{
    /// <summary>Checks the header of a compressed block and gives its packed bytes</summary>
    /// <param name="block">The block: header and packed bytes</param>
    /// <param name="unpackedSize">Bytes it unpacks to</param>
    /// <param name="unpackedCrc">CRC-32 of the unpacked bytes</param>
    /// <param name="packed">The packed bytes</param>
    /// <returns><c>false</c> if the signature, a size or a CRC is wrong</returns>
    static bool ReadPackHeader(ReadOnlySpan<byte> block, out uint unpackedSize, out uint unpackedCrc,
                               out ReadOnlySpan<byte> packed)
    {
        unpackedSize = 0;
        unpackedCrc  = 0;
        packed       = default(ReadOnlySpan<byte>);

        if(block.Length < PACK_HEADER_SIZE || !block[..4].SequenceEqual(_packSignature)) return false;

        unpackedSize = BinaryPrimitives.ReadUInt32BigEndian(block[4..]);
        unpackedCrc  = BinaryPrimitives.ReadUInt32BigEndian(block[8..]);
        uint packedSize = BinaryPrimitives.ReadUInt32BigEndian(block[12..]);
        uint packedCrc  = BinaryPrimitives.ReadUInt32BigEndian(block[16..]);
        uint headerCrc  = BinaryPrimitives.ReadUInt32BigEndian(block[20..]);

        if(packedSize != block.Length - PACK_HEADER_SIZE || unpackedSize > MAX_UNPACKED) return false;

        byte[] header = block[..PACK_HEADER_SIZE].ToArray();
        header[20] = 0;
        header[21] = 0;
        header[22] = 0;
        header[23] = 0;

        if(Crc32.HashToUInt32(header) != headerCrc) return false;

        packed = block[PACK_HEADER_SIZE..];

        return Crc32.HashToUInt32(packed) == packedCrc;
    }

    /// <summary>
    ///     Unpacks the timing table of a track. The packed bytes are read from the last towards the first, and fill the
    ///     table from its last entry towards its first: runs of literals, or copies of entries already filled after.
    /// </summary>
    /// <param name="block">The compressed block</param>
    /// <returns>The table, null if the block is invalid</returns>
    static uint[] UnpackDensity(ReadOnlySpan<byte> block)
    {
        if(!ReadPackHeader(block, out uint unpackedSize, out uint unpackedCrc, out ReadOnlySpan<byte> packed) ||
           unpackedSize % 4 != 0)
            return null;

        uint[] table  = new uint[unpackedSize / 4];
        int    output = table.Length;
        int    input  = packed.Length;

        while(output > 0)
        {
            if(input < 1) return null;

            byte control = packed[--input];
            int  length;
            int  distance;

            switch(control & 3)
            {
                case 0:
                {
                    bool wide = (control & 4) != 0;

                    if((control & 8) != 0)
                    {
                        if(input < 1) return null;

                        length = (control >> 4) << 8 | packed[--input];
                    }
                    else
                        length = (control >> 4) + 1;

                    if(length > output || input < length * (wide ? 4 : 1)) return null;

                    for(int i = 0; i < length; i++)
                    {
                        uint value = packed[--input];

                        // The first byte read is the most significant
                        if(wide)
                            for(int b = 0; b < 3; b++)
                                value = value << 8 | packed[--input];

                        table[--output] = value;
                    }

                    continue;
                }
                case 1:
                    if(input < 1) return null;

                    length   = (control >> 2) + 1;
                    distance = packed[--input] + 1;

                    break;
                case 2:
                    if(input < 2) return null;

                    length   = (control >> 2) + 1;
                    distance = packed[input - 1] << 8 | packed[input - 2];
                    input    -= 2;

                    break;
                default:
                    if(input < 3) return null;

                    length   = (control >> 2) << 8 | packed[--input];
                    distance = packed[input - 1] << 8 | packed[input - 2];
                    input    -= 2;

                    break;
            }

            if(length > output || distance == 0) return null;

            for(int i = 0; i < length; i++)
            {
                output--;

                if(output + distance >= table.Length) return null;

                table[output] = table[output + distance];
            }
        }

        byte[] bigEndian = new byte[unpackedSize];

        for(int i = 0; i < table.Length; i++)
            BinaryPrimitives.WriteUInt32BigEndian(bigEndian.AsSpan(i * 4), table[i]);

        return Crc32.HashToUInt32(bigEndian) == unpackedCrc ? table : null;
    }

    /// <summary>
    ///     Unpacks the captured revolutions of a track: the first stored as it is, the others as copies from it, at a
    ///     bit offset if need be, and literal bytes.
    /// </summary>
    /// <param name="block">The compressed block</param>
    /// <returns>The cells of each revolution, null if the block is invalid</returns>
    static List<byte[]> UnpackRevolutions(ReadOnlySpan<byte> block)
    {
        if(!ReadPackHeader(block, out uint unpackedSize, out uint unpackedCrc, out ReadOnlySpan<byte> packed) ||
           packed.Length < 1)
            return null;

        int count    = packed[0];
        int position = 1;

        if(count == 0 || packed.Length < 1 + count * 2) return null;

        int[] lengths = new int[count];
        long  total   = 0;

        for(int r = 0; r < count; r++)
        {
            lengths[r] =  BinaryPrimitives.ReadUInt16BigEndian(packed[position..]);
            total      += lengths[r];
            position   += 2;
        }

        if(total != unpackedSize || packed.Length < position + lengths[0]) return null;

        List<byte[]> revolutions = [packed.Slice(position, lengths[0]).ToArray()];
        byte[]       first       = revolutions[0];
        position += lengths[0];

        for(int r = 1; r < count; r++)
        {
            byte[] revolution = new byte[lengths[r]];
            int    output     = 0;

            while(output < revolution.Length)
            {
                if(position >= packed.Length) return null;

                byte control = packed[position++];

                if((control & 0x80) != 0)
                {
                    // Copy from the first revolution, shifted right by some bits
                    if(position + 3 > packed.Length) return null;

                    int shift  = control >> 4 & 7;
                    int length = (control & 0x0F) << 8 | packed[position];
                    int offset = packed[position + 1] << 8 | packed[position + 2];
                    position += 3;

                    if(output + length > revolution.Length || offset + length > first.Length) return null;

                    for(int j = 0; j < length; j++)
                    {
                        if(shift == 0)
                        {
                            revolution[output++] = first[offset + j];

                            continue;
                        }

                        int high = first[offset + j];
                        int low  = offset + j + 1 < first.Length ? first[offset + j + 1] : 0;
                        revolution[output++] = (byte)((high << 8 | low) >> shift);
                    }
                }
                else
                {
                    if(position + 1 > packed.Length) return null;

                    int length = (control & 0x7F) << 8 | packed[position++];

                    if(output + length > revolution.Length || position + length > packed.Length) return null;

                    packed.Slice(position, length).CopyTo(revolution.AsSpan(output));
                    output   += length;
                    position += length;
                }
            }

            revolutions.Add(revolution);
        }

        Crc32 hasher = new();

        foreach(byte[] revolution in revolutions) hasher.Append(revolution);

        return hasher.GetCurrentHashAsUInt32() == unpackedCrc ? revolutions : null;
    }
}