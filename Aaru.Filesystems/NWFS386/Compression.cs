// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Compression.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : NetWare 386 file system plugin.
//
// --[ Description ] ----------------------------------------------------------
//
//     The on-disk structures follow the NetWare file system reference written
//     by Jeff V. Merkey (Copyright © 1997-2022 Jeff V. Merkey, LGPL 2.1+).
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
using Aaru.CommonTypes.Enums;
using Aaru.Logging;

namespace Aaru.Filesystems;

/// <inheritdoc />
public sealed partial class NWFS386
{
    /// <summary>Reads and expands a compressed data stream</summary>
    /// <param name="head">First cluster of the stream</param>
    /// <param name="length">Size of the expanded stream</param>
    /// <param name="data">The expanded stream</param>
    /// <returns>Error number</returns>
    ErrorNumber ReadCompressedStream(uint head, long length, out byte[] data)
    {
        data = null;

        ErrorNumber errno = ReadChain(head, out byte[] compressed);

        if(errno != ErrorNumber.NoError) return errno;

        errno = Decompress(compressed, out data);

        if(errno != ErrorNumber.NoError)
        {
            AaruLogging.Debug(MODULE_NAME, "Error expanding compressed stream at cluster {0}: {1}", head, errno);

            return errno;
        }

        if(data.Length != length)
        {
            AaruLogging.Debug(MODULE_NAME,
                              "Compressed stream at cluster {0} expands to {1} bytes instead of {2}",
                              head,
                              data.Length,
                              length);

            Array.Resize(ref data, (int)Math.Min(length, int.MaxValue));
        }

        return ErrorNumber.NoError;
    }

    /// <summary>Expands a compressed data stream</summary>
    /// <remarks>
    ///     The stream is LZ77 with an 8 KiB window, its literals, match lengths and match offsets coded with three
    ///     Huffman trees stored in the stream. Its bits are read from 32-bit words, least significant first, skipping
    ///     the checksum that ends every 4 KiB block. Holes of sparse files are listed after the header and are not
    ///     coded, the window holds the data without them.
    /// </remarks>
    /// <param name="compressed">Compressed stream, starting with its header</param>
    /// <param name="output">The expanded stream</param>
    /// <returns>Error number</returns>
    internal static ErrorNumber Decompress(byte[] compressed, out byte[] output)
    {
        output = null;

        if(compressed.Length < COMPRESSED_HEADER_SIZE) return ErrorNumber.InvalidArgument;

        // The header starts with the byte order of the stream, then the version of the format, 1.0
        if(compressed[0] > COMPRESSION_LITTLE_ENDIAN || compressed[1] != COMPRESSION_MAJOR_VERSION ||
           compressed[2] != COMPRESSION_MINOR_VERSION)
        {
            AaruLogging.Debug(MODULE_NAME,
                              "Unsupported compression format {0}.{1}, byte order {2}",
                              compressed[1],
                              compressed[2],
                              compressed[0]);

            return ErrorNumber.NotSupported;
        }

        uint expandedSize  = BitConverter.ToUInt32(compressed, 4);
        uint literalNodes  = BitConverter.ToUInt32(compressed, 12);
        uint lengthNodes   = BitConverter.ToUInt32(compressed, 16);
        uint distanceNodes = BitConverter.ToUInt32(compressed, 20);
        uint holeCount     = BitConverter.ToUInt32(compressed, 24);

        if(expandedSize > int.MaxValue) return ErrorNumber.InvalidArgument;

        // The list of holes follows the header, inside the first block before its checksum
        if(holeCount > (COMPRESSED_BLOCK_SIZE - 4 - COMPRESSED_HEADER_SIZE) / 8 ||
           COMPRESSED_HEADER_SIZE + holeCount * 8 > compressed.Length)
            return ErrorNumber.InvalidArgument;

        (long offset, long length)[] holes = new (long offset, long length)[holeCount];
        long                         end   = 0;
        long                         holed = 0;

        for(int i = 0; i < holeCount; i++)
        {
            long offset = BitConverter.ToUInt32(compressed, COMPRESSED_HEADER_SIZE + i * 8);
            long length = BitConverter.ToUInt32(compressed, COMPRESSED_HEADER_SIZE + i * 8 + 4);

            if(offset < end || offset + length > expandedSize) return ErrorNumber.InvalidArgument;

            holes[i] =  (offset, length);
            end      =  offset + length;
            holed    += length;
        }

        BitReader reader = new(compressed, COMPRESSED_HEADER_SIZE + (int)holeCount * 8);

        if(!ReadTree(ref reader, literalNodes,  out HuffmanTree literals) ||
           !ReadTree(ref reader, lengthNodes,   out HuffmanTree lengths)  ||
           !ReadTree(ref reader, distanceNodes, out HuffmanTree distances))
            return ErrorNumber.InvalidArgument;

        output = new byte[expandedSize - holed];

        int position = 0;

        while(position < output.Length)
        {
            if(reader.Overrun) return ErrorNumber.InvalidArgument;

            // A set bit is a literal, a clear one a match
            if(reader.ReadBit() != 0)
            {
                output[position++] = (byte)literals.Decode(ref reader);

                continue;
            }

            int length = lengths.Decode(ref reader);

            // Long matches give their length after an escape symbol
            if((length & 0xFF) == LONG_MATCH_ESCAPE) length = (int)reader.ReadBits(LONG_MATCH_BITS);

            int low      = (int)reader.ReadBits(DISTANCE_LOW_BITS);
            int distance = (distances.Decode(ref reader) << DISTANCE_LOW_BITS) + low;

            if(distance == 0 || distance > position) return ErrorNumber.InvalidArgument;

            length = Math.Min(length, output.Length - position);

            for(int i = 0; i < length; i++, position++) output[position] = output[position - distance];
        }

        if(reader.Overrun) return ErrorNumber.InvalidArgument;

        if(holeCount == 0) return ErrorNumber.NoError;

        // Put the data around the holes, which read as zeroes
        byte[] data = new byte[expandedSize];
        long   read = 0;
        long   at   = 0;

        foreach((long offset, long length) in holes)
        {
            Array.Copy(output, read, data, at, offset - at);
            read += offset - at;
            at   =  offset + length;
        }

        Array.Copy(output, read, data, at, expandedSize - at);

        output = data;

        return ErrorNumber.NoError;
    }

    /// <summary>
    ///     Reads a Huffman tree, stored in preorder with a clear bit for each node and a set bit followed by a byte for
    ///     each leaf
    /// </summary>
    /// <param name="reader">Bit reader</param>
    /// <param name="nodes">Nodes in the tree</param>
    /// <param name="tree">The tree</param>
    /// <returns><c>true</c> if the tree is valid</returns>
    static bool ReadTree(ref BitReader reader, uint nodes, out HuffmanTree tree)
    {
        tree = default(HuffmanTree);

        // Every symbol is a byte, so a tree has at most 256 leaves
        if(nodes is 0 or > 2 * 256 - 1) return false;

        int[] children = new int[nodes * 2];
        int[] values   = new int[nodes];

        Array.Fill(children, -1);

        // Nodes whose second child is still to be read
        Stack<int> pending = new();
        int        count   = 0;

        while(true)
        {
            if(count >= nodes || reader.Overrun) return false;

            int node = count++;

            if(node > 0)
            {
                // The new node is the first child of the last node read, or the second child of the last one waiting
                int parent = pending.Peek();

                if(children[parent * 2] < 0)
                    children[parent * 2] = node;
                else
                {
                    children[parent * 2 + 1] = node;
                    pending.Pop();
                }
            }

            if(reader.ReadBit() == 0)
            {
                pending.Push(node);

                continue;
            }

            values[node] = (int)reader.ReadBits(8);

            // A leaf that is the root, or that completes every node waiting, ends the tree
            if(pending.Count == 0) break;
        }

        if(count != nodes) return false;

        tree = new HuffmanTree(children, values);

        return true;
    }

#region Nested type: BitReader

    /// <summary>Reads the bits of a compressed stream</summary>
    struct BitReader
    {
        readonly byte[] _data;
        uint            _buffer;
        int             _available;
        int             _position;

        /// <summary>Starts reading at a position of a compressed stream</summary>
        /// <param name="data">Compressed stream</param>
        /// <param name="position">Position of the first word to read</param>
        public BitReader(byte[] data, int position)
        {
            _data      = data;
            _position  = position;
            _buffer    = 0;
            _available = 0;
            Overrun    = false;
        }

        /// <summary>Whether bits past the end of the stream were read</summary>
        public bool Overrun { get; private set; }

        /// <summary>Reads a bit</summary>
        /// <returns>The bit</returns>
        public uint ReadBit()
        {
            if(_available == 0)
            {
                // Every 4 KiB block ends with its checksum
                if(_position % COMPRESSED_BLOCK_SIZE == COMPRESSED_BLOCK_SIZE - 4) _position += 4;

                if(_position + 4 <= _data.Length)
                    _buffer = BitConverter.ToUInt32(_data, _position);
                else
                {
                    _buffer = 0;
                    Overrun = true;
                }

                _position  += 4;
                _available =  32;
            }

            uint bit = _buffer & 1;

            _buffer >>= 1;
            _available--;

            return bit;
        }

        /// <summary>Reads bits, least significant first</summary>
        /// <param name="count">Bits to read</param>
        /// <returns>The bits</returns>
        public uint ReadBits(int count)
        {
            uint value = 0;

            for(int i = 0; i < count; i++) value |= ReadBit() << i;

            return value;
        }
    }

#endregion

#region Nested type: HuffmanTree

    /// <summary>A Huffman tree read from a compressed stream</summary>
    readonly struct HuffmanTree
    {
        /// <summary>Children of each node, two per node, -1 for leaves</summary>
        readonly int[] _children;

        /// <summary>Symbol of each leaf</summary>
        readonly int[] _values;

        /// <summary>Creates a tree</summary>
        /// <param name="children">Children of each node</param>
        /// <param name="values">Symbol of each leaf</param>
        public HuffmanTree(int[] children, int[] values)
        {
            _children = children;
            _values   = values;
        }

        /// <summary>Decodes a symbol, a clear bit going to the first child and a set one to the second</summary>
        /// <param name="reader">Bit reader</param>
        /// <returns>The symbol</returns>
        public int Decode(ref BitReader reader)
        {
            int node = 0;

            while(_children[node * 2] >= 0) node = _children[node * 2 + (int)reader.ReadBit()];

            return _values[node];
        }
    }

#endregion
}