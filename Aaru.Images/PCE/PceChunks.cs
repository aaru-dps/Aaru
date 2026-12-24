// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : PceChunks.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Chunk container shared by the PCE emulator's disk image formats.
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
using System.IO;
using System.Text;

namespace Aaru.Images;

/// <summary>
///     The chunk container of Hampa Hampa's PCE emulator images (PFI, PRI, PBIT, PSI and PFDC version 4): a sequence
///     of chunks, each a big-endian 32-bit ID and size, its data and a CRC-32 of the three.
/// </summary>
static class PceChunks
{
    /// <summary>Generator of the chunks' CRC (CRC-32C), taken most significant bit first, from 0, not negated</summary>
    const uint CRC_POLY = 0x1EDC6F41;

    /// <summary>ID of the end chunk</summary>
    public const uint END = 0x454E4420;
    /// <summary>ID of the comment chunk</summary>
    public const uint TEXT = 0x54455854;
    /// <summary>ID of the track header chunk of the flux and bitstream formats</summary>
    public const uint TRAK = 0x5452414B;
    /// <summary>ID of the data chunk</summary>
    public const uint DATA = 0x44415441;
    /// <summary>ID of the weak bits chunk</summary>
    public const uint WEAK = 0x5745414B;
    /// <summary>Bytes of a chunk header: ID and size</summary>
    public const int HEADER_SIZE = 8;

    static readonly uint[] _crcTable = MakeCrcTable();

    static uint[] MakeCrcTable()
    {
        uint[] table = new uint[256];

        for(uint i = 0; i < 256; i++)
        {
            uint value = i << 24;

            for(int bit = 0; bit < 8; bit++)
                value = (value & 0x80000000) != 0 ? value << 1 ^ CRC_POLY : value << 1;

            table[i] = value;
        }

        return table;
    }

    /// <summary>Continues the CRC of a chunk over more of its bytes</summary>
    /// <param name="crc">CRC so far, 0 at the start of the chunk</param>
    /// <param name="data">Bytes</param>
    /// <returns>The CRC</returns>
    public static uint Crc(uint crc, ReadOnlySpan<byte> data)
    {
        foreach(byte b in data) crc = crc << 8 ^ _crcTable[(crc >> 24 ^ b) & 0xFF];

        return crc;
    }

    /// <summary>Reads the next chunk</summary>
    /// <param name="stream">Stream, positioned at the chunk</param>
    /// <param name="id">Chunk ID</param>
    /// <param name="data">Chunk data</param>
    /// <param name="crcOk">If the chunk's CRC is right</param>
    /// <returns><c>false</c> if the stream ends before the chunk does</returns>
    public static bool Read(Stream stream, out uint id, out byte[] data, out bool crcOk)
    {
        data  = null;
        crcOk = false;
        id    = 0;

        Span<byte> header = stackalloc byte[HEADER_SIZE];

        if(stream.Length - stream.Position < HEADER_SIZE + 4) return false;

        stream.ReadExactly(header);

        id = BinaryPrimitives.ReadUInt32BigEndian(header);
        uint size = BinaryPrimitives.ReadUInt32BigEndian(header[4..]);

        if((ulong)size + 4 > (ulong)(stream.Length - stream.Position)) return false;

        data = new byte[size];
        stream.ReadExactly(data);

        Span<byte> stored = stackalloc byte[4];
        stream.ReadExactly(stored);

        crcOk = Crc(Crc(0, header), data) == BinaryPrimitives.ReadUInt32BigEndian(stored);

        return true;
    }

    /// <summary>Writes a chunk</summary>
    /// <param name="stream">Stream</param>
    /// <param name="id">Chunk ID</param>
    /// <param name="data">Chunk data</param>
    public static void Write(Stream stream, uint id, ReadOnlySpan<byte> data)
    {
        Span<byte> header = stackalloc byte[HEADER_SIZE];
        BinaryPrimitives.WriteUInt32BigEndian(header,      id);
        BinaryPrimitives.WriteUInt32BigEndian(header[4..], (uint)data.Length);

        Span<byte> crc = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(crc, Crc(Crc(0, header), data));

        stream.Write(header);
        stream.Write(data);
        stream.Write(crc);
    }

    /// <summary>
    ///     Checks the start of a file is a chunk with that ID, at least that size and a right CRC, as each format's
    ///     header chunk is
    /// </summary>
    /// <param name="stream">Stream</param>
    /// <param name="id">ID of the header chunk</param>
    /// <param name="minimumSize">Least size of its data</param>
    /// <param name="data">Its data</param>
    /// <returns><c>true</c> if the file starts with such a chunk</returns>
    public static bool ReadHeader(Stream stream, uint id, uint minimumSize, out byte[] data)
    {
        data = null;
        stream.Seek(0, SeekOrigin.Begin);

        if(stream.Length < HEADER_SIZE + 4) return false;

        Span<byte> header = stackalloc byte[HEADER_SIZE];
        stream.ReadExactly(header);

        uint size = BinaryPrimitives.ReadUInt32BigEndian(header[4..]);

        // The size is checked before reading, so a large one in a file of another format reads nothing
        if(BinaryPrimitives.ReadUInt32BigEndian(header) != id || size < minimumSize || size > 4096) return false;

        stream.Seek(0, SeekOrigin.Begin);

        return Read(stream, out _, out data, out bool crcOk) && crcOk;
    }

    /// <summary>Gets the comment of a TEXT chunk without the line feeds writers put before and after it</summary>
    /// <param name="data">Chunk data</param>
    /// <returns>The comment</returns>
    public static string Comment(byte[] data)
    {
        int start = 0;
        int end   = data.Length;

        while(start < end && data[start] is 0x0A or 0x0D or 0x00) start++;

        while(end > start && data[end - 1] is 0x0A or 0x0D or 0x00) end--;

        return Encoding.UTF8.GetString(data, start, end - start).Replace("\r\n", "\n").Replace('\r', '\n');
    }

    /// <summary>Writes a comment as a TEXT chunk, between line feeds as PCE writes it</summary>
    /// <param name="stream">Stream</param>
    /// <param name="comment">Comment, nothing is written if empty</param>
    public static void WriteComment(Stream stream, string comment)
    {
        if(string.IsNullOrWhiteSpace(comment)) return;

        byte[] text = Encoding.UTF8.GetBytes("\n" + comment.Replace("\r\n", "\n").Trim('\n') + "\n");

        Write(stream, TEXT, text);
    }
}