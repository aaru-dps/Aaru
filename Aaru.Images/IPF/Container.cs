// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Container.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disc image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Reads the chunk container of SPS IPF and CT RAW files.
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
using System.IO;
using System.IO.Hashing;
using Aaru.Helpers;

namespace Aaru.Images;

/// <summary>
///     Reads the chunk container of the Software Preservation Society's files, shared by IPF and CT RAW: chunks of a
///     12-byte header (identifier, size, CRC-32) and a fixed record, all big-endian, the first one <c>CAPS</c>.
///     <c>DATA</c> chunks are followed by a data area of their own length and CRC.
/// </summary>
static class SpsContainer
{
    /// <summary>Bytes of a chunk header</summary>
    internal const int HEADER_SIZE = 12;
    /// <summary>Bytes of the fixed record of a <c>DATA</c> chunk</summary>
    internal const int DATA_RECORD_SIZE = 16;

    internal const string CAPS_ID = "CAPS";
    internal const string INFO_ID = "INFO";
    internal const string IMGE_ID = "IMGE";
    internal const string DATA_ID = "DATA";
    internal const string TRCK_ID = "TRCK";

    /// <summary>Reads a big-endian 32-bit value</summary>
    internal static uint ReadUInt32(byte[] buffer, int offset)
    {
        return BinaryPrimitives.ReadUInt32BigEndian(buffer.AsSpan(offset, 4));
    }

    /// <summary>CRC-32 of a chunk header and record, with the CRC field taken as zero</summary>
    static uint HeaderCrc(byte[] chunk)
    {
        byte[] copy = (byte[])chunk.Clone();
        copy[8]  = 0;
        copy[9]  = 0;
        copy[10] = 0;
        copy[11] = 0;

        return Crc32.HashToUInt32(copy);
    }

    /// <summary>Tells which product of the container a file is, without reading the data areas</summary>
    /// <param name="stream">The file</param>
    /// <returns>The product, <see cref="SpsProduct.None" /> if not of the container or of a known product</returns>
    internal static SpsProduct Identify(Stream stream)
    {
        if(stream.Length < HEADER_SIZE) return SpsProduct.None;

        stream.Seek(0, SeekOrigin.Begin);
        byte[] header = new byte[HEADER_SIZE];
        stream.EnsureRead(header, 0, HEADER_SIZE);

        if(header[0] != 'C' || header[1] != 'A' || header[2] != 'P' || header[3] != 'S') return SpsProduct.None;

        if(ReadUInt32(header, 4) != HEADER_SIZE || ReadUInt32(header, 8) != HeaderCrc(header)) return SpsProduct.None;

        if(!ReadChunks(stream, true, out List<SpsChunk> chunks)) return SpsProduct.None;

        foreach(SpsChunk chunk in chunks)
        {
            switch(chunk.Id)
            {
                case IMGE_ID:
                    return SpsProduct.Ipf;
                case TRCK_ID:
                    return SpsProduct.CtRaw;
            }
        }

        return SpsProduct.None;
    }

    /// <summary>Reads the chunks of a file, checking the CRC of every header and record</summary>
    /// <param name="stream">The file</param>
    /// <param name="stopAtTrack">Stop at the first <c>IMGE</c> or <c>TRCK</c> chunk</param>
    /// <param name="chunks">The chunks, in file order</param>
    /// <returns><c>true</c> if the file starts with a valid <c>CAPS</c> chunk and all chunks are valid</returns>
    internal static bool ReadChunks(Stream stream, bool stopAtTrack, out List<SpsChunk> chunks)
    {
        chunks = [];
        long position = 0;

        while(position < stream.Length)
        {
            if(position + HEADER_SIZE > stream.Length) return false;

            byte[] header = new byte[HEADER_SIZE];
            stream.Seek(position, SeekOrigin.Begin);
            stream.EnsureRead(header, 0, HEADER_SIZE);

            for(int i = 0; i < 4; i++)
                if(header[i] < 0x20 || header[i] > 0x7E)
                    return false;

            string id   = System.Text.Encoding.ASCII.GetString(header, 0, 4);
            uint   size = ReadUInt32(header, 4);

            if(size < HEADER_SIZE || position + size > stream.Length) return false;

            // The first chunk must be CAPS
            if(chunks.Count == 0 && (id != CAPS_ID || size != HEADER_SIZE)) return false;

            byte[] chunk = new byte[size];
            Array.Copy(header, chunk, HEADER_SIZE);
            stream.EnsureRead(chunk, HEADER_SIZE, (int)size - HEADER_SIZE);

            if(ReadUInt32(header, 8) != HeaderCrc(chunk)) return false;

            byte[] record = new byte[size - HEADER_SIZE];
            Array.Copy(chunk, HEADER_SIZE, record, 0, record.Length);

            SpsChunk read = new()
            {
                Id         = id,
                Offset     = position,
                Record     = record,
                DataOffset = position + size
            };

            position += size;

            if(id == DATA_ID)
            {
                if(record.Length < DATA_RECORD_SIZE) return false;

                read.DataLength = ReadUInt32(record, 0);

                if(position + read.DataLength > stream.Length) return false;

                position += read.DataLength;
            }

            chunks.Add(read);

            if(stopAtTrack && id is IMGE_ID or TRCK_ID) break;
        }

        return chunks.Count > 0;
    }

    /// <summary>Reads the data area of a <c>DATA</c> chunk and checks its CRC when it has one</summary>
    /// <param name="stream">The file</param>
    /// <param name="chunk">The <c>DATA</c> chunk</param>
    /// <returns>The data area, or <c>null</c> if its CRC is wrong</returns>
    internal static byte[] ReadDataArea(Stream stream, SpsChunk chunk)
    {
        byte[] area = new byte[chunk.DataLength];
        stream.Seek(chunk.DataOffset, SeekOrigin.Begin);
        stream.EnsureRead(area, 0, area.Length);

        uint crc = ReadUInt32(chunk.Record, 8);

        // A CRC of 0 means the area is not checked
        return crc != 0 && Crc32.HashToUInt32(area) != crc ? null : area;
    }

    /// <summary>Pairs the track records (<c>IMGE</c>, <c>TRCK</c>) with the <c>DATA</c> chunks of their key</summary>
    /// <param name="chunks">The chunks of the file</param>
    /// <param name="trackId">The identifier of the track records</param>
    /// <param name="keyOffset">Offset of the data key in the track record</param>
    /// <returns>For each track record, in file order, the <c>DATA</c> chunk with its key</returns>
    internal static List<(SpsChunk track, SpsChunk data)> PairTracks(List<SpsChunk> chunks, string trackId,
                                                                     int keyOffset)
    {
        Dictionary<uint, SpsChunk> data = [];

        foreach(SpsChunk chunk in chunks)
        {
            if(chunk.Id != DATA_ID) continue;

            uint key = ReadUInt32(chunk.Record, 12);

            if(key != 0) data[key] = chunk;
        }

        List<(SpsChunk track, SpsChunk data)> pairs = [];

        foreach(SpsChunk chunk in chunks)
        {
            if(chunk.Id != trackId || chunk.Record.Length < keyOffset + 4) continue;

            uint key = ReadUInt32(chunk.Record, keyOffset);

            if(key != 0 && data.TryGetValue(key, out SpsChunk paired)) pairs.Add((chunk, paired));
        }

        return pairs;
    }
}

/// <summary>A chunk of the container</summary>
struct SpsChunk
{
    /// <summary>Four ASCII letters</summary>
    public string Id;
    /// <summary>Offset of the chunk in the file</summary>
    public long Offset;
    /// <summary>The fixed record after the header</summary>
    public byte[] Record;
    /// <summary>Offset of the data area of a <c>DATA</c> chunk</summary>
    public long DataOffset;
    /// <summary>Bytes of the data area of a <c>DATA</c> chunk</summary>
    public uint DataLength;
}

/// <summary>Products of the container</summary>
enum SpsProduct
{
    /// <summary>Not of the container, or with neither image nor track records (IPX side files)</summary>
    None,
    /// <summary>Interchangeable Preservation Format: track descriptions</summary>
    Ipf,
    /// <summary>CT RAW: captured cells</summary>
    CtRaw
}