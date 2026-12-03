// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Helpers.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Contains helpers for AFF4 images.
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
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Aaru.CommonTypes.Enums;
using Aaru.Compression;
using Aaru.Logging;

namespace Aaru.Images;

public sealed partial class Aff4
{
    /// <summary>Metadata of the container, by subject and predicate</summary>
    Dictionary<string, Dictionary<string, List<string>>> _triples;

    /// <summary>Gets the name of an AFF4 term, in either the standard or the legacy namespace</summary>
    static string LocalName(string iri)
    {
        if(iri.StartsWith(NAMESPACE_AFF4, StringComparison.Ordinal)) return iri[NAMESPACE_AFF4.Length..];

        return iri.StartsWith(NAMESPACE_AFF4_LEGACY, StringComparison.Ordinal)
                   ? iri[NAMESPACE_AFF4_LEGACY.Length..]
                   : null;
    }

    /// <summary>Gets all values of any of the named AFF4 properties of a subject</summary>
    IEnumerable<string> Values(string subject, params string[] names)
    {
        if(subject is null || !_triples.TryGetValue(subject, out Dictionary<string, List<string>> predicates))
            return [];

        return predicates.Where(p => names.Contains(LocalName(p.Key), StringComparer.OrdinalIgnoreCase))
                         .SelectMany(static p => p.Value);
    }

    /// <summary>Gets the first value of any of the named AFF4 properties of a subject</summary>
    string Value(string subject, params string[] names)
    {
        string value = Values(subject, names).FirstOrDefault();

        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    /// <summary>Gets a numeric property of a subject</summary>
    ulong? NumericValue(string subject, params string[] names) =>
        ulong.TryParse(Value(subject, names), NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong value)
            ? value
            : null;

    /// <summary>Checks if a subject has any of the named AFF4 types</summary>
    bool HasType(string subject, params string[] types) =>
        _triples.TryGetValue(subject, out Dictionary<string, List<string>> predicates) &&
        predicates.TryGetValue(RDF_TYPE, out List<string> values) &&
        values.Any(v => types.Contains(LocalName(v), StringComparer.OrdinalIgnoreCase));

    /// <summary>Gets the subjects with any of the named AFF4 types</summary>
    IEnumerable<string> SubjectsOfType(params string[] types) => _triples.Keys.Where(s => HasType(s, types));

    /// <summary>Gets the compression of an image stream from the URI naming it</summary>
    static Codec? GetCodec(string uri)
    {
        if(uri is null) return Codec.Stored;

        if(uri.Contains("snappy", StringComparison.OrdinalIgnoreCase)) return Codec.Snappy;

        if(uri.Contains("lz4", StringComparison.OrdinalIgnoreCase)) return Codec.Lz4;

        if(uri.Contains("rfc1951", StringComparison.OrdinalIgnoreCase)) return Codec.Deflate;

        if(uri.Contains("rfc1950", StringComparison.OrdinalIgnoreCase) ||
           uri.Contains("zlib", StringComparison.OrdinalIgnoreCase))
            return Codec.Zlib;

        if(uri.Contains("NullCompressor", StringComparison.OrdinalIgnoreCase) ||
           uri.Contains("stored", StringComparison.OrdinalIgnoreCase))
            return Codec.Stored;

        return null;
    }

    /// <summary>Decompresses a chunk</summary>
    /// <returns>Decompressed length, or -1 on error</returns>
    static int DecodeChunk(Codec codec, byte[] source, byte[] destination)
    {
        switch(codec)
        {
            case Codec.Snappy:
                return Snappy.DecodeBuffer(source, destination);
            case Codec.Lz4:
            {
                if(!LZ4.IsSupported) return -1;

                int decoded = LZ4.DecodeBuffer(source, destination);

                // Some writers prefix the LZ4 block with its uncompressed size
                if(decoded < 0 && source.Length > 4 && BitConverter.ToUInt32(source, 0) <= destination.Length)
                    decoded = LZ4.DecodeBuffer(source[4..], destination);

                return decoded;
            }
            case Codec.Deflate:
            case Codec.Zlib:
                try
                {
                    // Data called deflate is sometimes written with a zlib header
                    bool zlibHeader = source.Length >= 2 && (source[0] & 0x0F) == 8 &&
                                      (source[0] << 8 | source[1]) % 31 == 0;

                    using MemoryStream compressed = new(source);

                    using Stream decompressor = zlibHeader
                                                    ? new ZLibStream(compressed, CompressionMode.Decompress)
                                                    : new DeflateStream(compressed, CompressionMode.Decompress);

                    return decompressor.ReadAtLeast(destination, destination.Length, false);
                }
                catch(InvalidDataException ex)
                {
                    AaruLogging.Exception(ex, Localization.Aff4_Cannot_decompress_chunk);

                    return -1;
                }
            default:
                int length = Math.Min(source.Length, destination.Length);
                Array.Copy(source, destination, length);

                return length;
        }
    }

    /// <summary>Gets the chunk offsets and lengths of a bevy of an image stream</summary>
    /// <returns>The bevy member and its chunks, or <c>null</c> if the bevy is not in the container</returns>
    (string member, ulong[] offsets, uint[] lengths)? GetBevy(ImageStream stream, ulong bevy)
    {
        if(stream.Bevies.TryGetValue(bevy, out (string member, ulong[] offsets, uint[] lengths)? cached))
            return cached;

        string bevyName = bevy.ToString("D8", CultureInfo.InvariantCulture);
        string member   = MemberName(stream.Urn, bevyName);
        (string member, ulong[] offsets, uint[] lengths)? result = null;

        if(member is not null)
        {
            string indexMember = MemberName(stream.Urn, bevyName + ".index");

            if(indexMember is not null)
            {
                // Standard index, offset and length of each chunk
                byte[] index   = ReadMember(indexMember) ?? [];
                int    entries = index.Length / INDEX_ENTRY_SIZE;
                ulong[] offsets = new ulong[entries];
                uint[]  lengths = new uint[entries];

                for(int i = 0; i < entries; i++)
                {
                    offsets[i] = BitConverter.ToUInt64(index, i * INDEX_ENTRY_SIZE);
                    lengths[i] = BitConverter.ToUInt32(index, i * INDEX_ENTRY_SIZE + 8);
                }

                result = (member, offsets, lengths);
            }
            else
            {
                // Legacy index, where each chunk ends
                indexMember = MemberName(stream.Urn, bevyName + "/index");
                byte[] index   = indexMember is null ? [] : ReadMember(indexMember) ?? [];
                int    entries = index.Length / 4;
                ulong[] offsets = new ulong[entries];
                uint[]  lengths = new uint[entries];
                ulong   start   = 0;

                for(int i = 0; i < entries; i++)
                {
                    ulong end = BitConverter.ToUInt32(index, i * 4);

                    offsets[i] = start;
                    lengths[i] = end > start ? (uint)(end - start) : 0;
                    start      = end;
                }

                result = (member, offsets, lengths);
            }
        }

        stream.Bevies[bevy] = result;

        return result;
    }

    /// <summary>Reads and decompresses a chunk of an image stream, using the cache when possible</summary>
    /// <param name="streamIndex">Index of the image stream</param>
    /// <param name="chunkNumber">Chunk number</param>
    /// <param name="chunk">Chunk data, or <c>null</c> if the container lacks it</param>
    ErrorNumber ReadChunk(int streamIndex, ulong chunkNumber, out byte[] chunk)
    {
        if(_chunkCache.TryGetValue((streamIndex, chunkNumber), out chunk)) return ErrorNumber.NoError;

        ImageStream stream = _imageStreams[streamIndex];
        ulong       bevy   = chunkNumber / stream.ChunksInSegment;
        int         entry  = (int)(chunkNumber % stream.ChunksInSegment);

        (string member, ulong[] offsets, uint[] lengths)? bevyIndex = GetBevy(stream, bevy);

        if(bevyIndex is null || entry >= bevyIndex.Value.offsets.Length) return ErrorNumber.NoError;

        byte[] compressed = ReadMemberRange(bevyIndex.Value.member,
                                            bevyIndex.Value.offsets[entry],
                                            bevyIndex.Value.lengths[entry]);

        if(compressed is null)
        {
            AaruLogging.Error(Localization.Aff4_Cannot_read_chunk_0, chunkNumber);

            return ErrorNumber.InOutError;
        }

        chunk = new byte[stream.ChunkSize];

        // Chunks that did not compress are stored as they are
        Codec codec   = compressed.Length == stream.ChunkSize ? Codec.Stored : stream.Codec;
        int   decoded = DecodeChunk(codec, compressed, chunk);

        if(decoded < 0)
        {
            AaruLogging.Error(Localization.Aff4_Cannot_decompress_chunk);
            chunk = null;

            return ErrorNumber.InvalidArgument;
        }

        if(_chunkCache.Count >= _maxCachedChunks) _chunkCache.Clear();

        _chunkCache[(streamIndex, chunkNumber)] = chunk;

        return ErrorNumber.NoError;
    }
}