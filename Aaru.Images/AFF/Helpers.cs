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
//     Contains helpers for Advanced Forensic Format (AFF) images.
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
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using Aaru.CommonTypes.Enums;
using Aaru.Compression;
using Aaru.Helpers;
using Aaru.Logging;

namespace Aaru.Images;

public sealed partial class Aff
{
    /// <summary>Walks all segments of an AFF file, adding them to the segment and page tables</summary>
    /// <param name="stream">AFF file</param>
    /// <param name="fileIndex">Index of the file in <see cref="_streams" /></param>
    /// <param name="encrypted">Set when an encrypted segment is found</param>
    void ScanSegments(Stream stream, int fileIndex, ref bool encrypted)
    {
        long   position = _fileMagic.Length;
        byte[] head     = new byte[SEGMENT_HEAD_SIZE];
        byte[] tail     = new byte[SEGMENT_TAIL_SIZE];

        while(position + SEGMENT_HEAD_SIZE + SEGMENT_TAIL_SIZE <= stream.Length)
        {
            stream.Seek(position, SeekOrigin.Begin);
            stream.EnsureRead(head, 0, SEGMENT_HEAD_SIZE);

            if(!head.AsSpan(0, 4).SequenceEqual(_segmentHeadMagic))
            {
                AaruLogging.Debug(MODULE_NAME, "Segment head magic not found at {0}, stopping", position);

                break;
            }

            uint nameLength = BigEndianBitConverter.ToUInt32(head, 4);
            uint dataLength = BigEndianBitConverter.ToUInt32(head, 8);
            uint argument   = BigEndianBitConverter.ToUInt32(head, 12);

            long dataOffset = position + SEGMENT_HEAD_SIZE + nameLength;
            long tailOffset = dataOffset + dataLength;

            if(nameLength > MAX_NAME_LENGTH || tailOffset + SEGMENT_TAIL_SIZE > stream.Length)
            {
                AaruLogging.Debug(MODULE_NAME, "Truncated or invalid segment at {0}, stopping", position);

                break;
            }

            byte[] nameBytes = new byte[nameLength];
            stream.EnsureRead(nameBytes, 0, (int)nameLength);

            stream.Seek(tailOffset, SeekOrigin.Begin);
            stream.EnsureRead(tail, 0, SEGMENT_TAIL_SIZE);

            uint segmentLength = BigEndianBitConverter.ToUInt32(tail, 4);

            if(!tail.AsSpan(0, 4).SequenceEqual(_segmentTailMagic) ||
               segmentLength != SEGMENT_HEAD_SIZE + nameLength + dataLength + SEGMENT_TAIL_SIZE)
            {
                AaruLogging.Debug(MODULE_NAME, "Segment tail does not match its head at {0}, stopping", position);

                break;
            }

            position = tailOffset + SEGMENT_TAIL_SIZE;

            // Unnamed segments are free space
            if(nameLength == 0) continue;

            string name    = Encoding.ASCII.GetString(nameBytes);
            Segment segment = new(fileIndex, dataOffset, dataLength, argument);

            if(name == SEGMENT_ENCRYPTION_KEY                          ||
               name.StartsWith(SEGMENT_ENCRYPTION_KEY_PREFIX, StringComparison.Ordinal) ||
               name.EndsWith(SEGMENT_ENCRYPTED_SUFFIX, StringComparison.Ordinal))
                encrypted = true;

            // AFD files may each carry an image size, the largest one is the image's
            if(name == SEGMENT_IMAGE_SIZE && dataLength == 8)
            {
                byte[] quad = new byte[8];
                stream.Seek(dataOffset, SeekOrigin.Begin);
                stream.EnsureRead(quad, 0, 8);

                ulong size = (ulong)BigEndianBitConverter.ToUInt32(quad, 4) << 32 |
                             BigEndianBitConverter.ToUInt32(quad, 0);

                if(size > _imageSize) _imageSize = size;
            }

            if(TryGetPageNumber(name, out ulong pageNumber))
            {
                _pages.TryAdd(pageNumber, segment);

                continue;
            }

            _segments.TryAdd(name, segment);
        }
    }

    /// <summary>Gets the page number from a page segment name, "page%d" or the older "seg%d"</summary>
    static bool TryGetPageNumber(string name, out ulong pageNumber)
    {
        pageNumber = 0;

        string number;

        if(name.StartsWith(PAGE_PREFIX, StringComparison.Ordinal))
            number = name[PAGE_PREFIX.Length..];
        else if(name.StartsWith(PAGE_PREFIX_OLD, StringComparison.Ordinal))
            number = name[PAGE_PREFIX_OLD.Length..];
        else
            return false;

        // Only names that are exactly a prefix and a number, so "page5_md5" is not a page
        return number.Length > 0 && number.All(char.IsAsciiDigit) &&
               ulong.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out pageNumber);
    }

    /// <summary>Reads the data of a segment</summary>
    byte[] ReadSegmentData(Segment segment)
    {
        byte[] data   = new byte[segment.DataLength];
        Stream stream = _streams[segment.File];
        stream.Seek(segment.DataOffset, SeekOrigin.Begin);
        stream.EnsureRead(data, 0, data.Length);

        return data;
    }

    /// <summary>Reads the data of a named segment</summary>
    byte[] ReadSegmentData(string name) =>
        _segments.TryGetValue(name, out Segment segment) ? ReadSegmentData(segment) : null;

    /// <summary>Reads a named segment holding text</summary>
    string ReadStringSegment(string name)
    {
        byte[] data = ReadSegmentData(name);

        if(data is null) return null;

        string value = Encoding.UTF8.GetString(data).TrimEnd('\0', '\n', '\r', ' ');

        return string.IsNullOrEmpty(value) ? null : value;
    }

    /// <summary>Reads a named segment holding a 64-bit value, stored as low and high big-endian halves</summary>
    ulong? ReadQuadSegment(string name)
    {
        if(!_segments.TryGetValue(name, out Segment segment) || segment.DataLength != 8) return null;

        byte[] data = ReadSegmentData(segment);

        return (ulong)BigEndianBitConverter.ToUInt32(data, 4) << 32 | BigEndianBitConverter.ToUInt32(data, 0);
    }

    /// <summary>Reads and decompresses a page</summary>
    /// <param name="pageNumber">Page number</param>
    /// <param name="page">
    ///     Page data, can be shorter than the page size, or <c>null</c> if the image lacks the page
    /// </param>
    ErrorNumber ReadPage(ulong pageNumber, out byte[] page)
    {
        if(_pageCache.TryGetValue(pageNumber, out page)) return ErrorNumber.NoError;

        if(!_pages.TryGetValue(pageNumber, out Segment segment))
        {
            page = null;

            return ErrorNumber.NoError;
        }

        ErrorNumber errno = DecodePage(segment, out page);

        if(errno != ErrorNumber.NoError) return errno;

        if(_pageCache.Count >= _maxCachedPages) _pageCache.Clear();

        _pageCache[pageNumber] = page;

        return ErrorNumber.NoError;
    }

    /// <summary>Decompresses the data of a page segment</summary>
    ErrorNumber DecodePage(Segment segment, out byte[] page)
    {
        page = null;

        byte[] data = ReadSegmentData(segment);

        if((segment.Argument & PAGE_COMPRESSED) == 0)
        {
            page = data.Length > _pageSize ? data[..(int)_pageSize] : data;

            return ErrorNumber.NoError;
        }

        switch(segment.Argument & PAGE_COMPRESSION_MASK)
        {
            case PAGE_COMPRESSION_ZERO:
            {
                if(data.Length < 4) return ErrorNumber.InvalidArgument;

                page = new byte[Math.Min(BigEndianBitConverter.ToUInt32(data, 0), _pageSize)];

                return ErrorNumber.NoError;
            }
            case PAGE_COMPRESSION_ZLIB:
            {
                byte[] buffer = new byte[_pageSize];

                try
                {
                    using MemoryStream compressed = new(data);
                    using ZLibStream    zlib       = new(compressed, CompressionMode.Decompress);
                    int       read       = zlib.ReadAtLeast(buffer, buffer.Length, false);

                    page = read == buffer.Length ? buffer : buffer[..read];
                }
                catch(InvalidDataException ex)
                {
                    AaruLogging.Exception(ex, Localization.Aff_Cannot_decompress_page);

                    return ErrorNumber.InvalidArgument;
                }

                return ErrorNumber.NoError;
            }
            case PAGE_COMPRESSION_LZMA:
            {
                if(data.Length < LZMA_HEADER_SIZE) return ErrorNumber.InvalidArgument;

                ulong size = BitConverter.ToUInt64(data, LZMA_PROPERTIES_SIZE);

                if(size > _pageSize) size = _pageSize;

                byte[] buffer = new byte[size];

                int decoded = LZMA.DecodeBuffer(data[LZMA_HEADER_SIZE..], buffer, data[..LZMA_PROPERTIES_SIZE]);

                if(decoded < 0)
                {
                    AaruLogging.Error(Localization.Aff_Cannot_decompress_page);

                    return ErrorNumber.InvalidArgument;
                }

                page = decoded == buffer.Length ? buffer : buffer[..decoded];

                return ErrorNumber.NoError;
            }
            default:
                AaruLogging.Error(Localization.Aff_Unknown_page_compression_0,
                                  segment.Argument & PAGE_COMPRESSION_MASK);

                return ErrorNumber.NotSupported;
        }
    }

    /// <summary>Gets the name of the raw file following another one, as AFFLIB names split raw files</summary>
    /// <remarks>.000 to .999, then .A00 onwards counting the last two characters in base 36</remarks>
    static string NextRawFileName(string path)
    {
        string extension = Path.GetExtension(path);

        if(extension.Length != 4) return null;

        char[] chars = extension[1..].ToUpperInvariant().ToCharArray();

        if(chars.All(char.IsAsciiDigit))
        {
            int number = int.Parse(new string(chars), CultureInfo.InvariantCulture);

            string next = number < 999 ? (number + 1).ToString("D3", CultureInfo.InvariantCulture) : "A00";

            return Path.ChangeExtension(path, next);
        }

        const string digits = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ";

        for(int i = chars.Length - 1; i >= 0; i--)
        {
            int value = digits.IndexOf(chars[i]);

            if(value < 0) return null;

            if(value < digits.Length - 1)
            {
                chars[i] = digits[value + 1];

                return Path.ChangeExtension(path, new string(chars));
            }

            chars[i] = '0';
        }

        return null;
    }
}