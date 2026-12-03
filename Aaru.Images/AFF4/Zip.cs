// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Zip.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Reads the ZIP container of AFF4 images.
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
using System.IO;
using System.IO.Compression;
using System.Text;
using Aaru.Helpers;

namespace Aaru.Images;

public sealed partial class Aff4
{
    /// <summary>Reads the central directory of a ZIP file</summary>
    /// <remarks>
    ///     Local headers are not trusted, as AFF4 writers use data descriptors and leave sizes in them unset. Member
    ///     names are percent-decoded, so they can be found by the URN they hold.
    /// </remarks>
    /// <param name="stream">ZIP file</param>
    /// <param name="members">Members by decoded name</param>
    /// <param name="comment">ZIP file comment</param>
    /// <returns><c>true</c> if the central directory could be read</returns>
    static bool ReadZipDirectory(Stream stream, out Dictionary<string, ZipMember> members, out string comment)
    {
        members = null;
        comment = null;

        if(stream.Length < ZIP_END_SIZE) return false;

        // The end of central directory record is followed only by the comment
        int    searchLength = (int)Math.Min(stream.Length, ZIP_END_SIZE + ZIP_MAX_COMMENT_SIZE);
        byte[] tail         = new byte[searchLength];
        long   tailStart    = stream.Length - searchLength;
        stream.Seek(tailStart, SeekOrigin.Begin);
        stream.EnsureRead(tail, 0, searchLength);

        int endPosition = -1;

        for(int i = searchLength - ZIP_END_SIZE; i >= 0; i--)
        {
            if(BitConverter.ToUInt32(tail, i) != ZIP_END_SIGNATURE) continue;

            int commentLength = BitConverter.ToUInt16(tail, i + 20);

            if(i + ZIP_END_SIZE + commentLength > searchLength) continue;

            endPosition = i;

            break;
        }

        if(endPosition < 0) return false;

        ulong entries         = BitConverter.ToUInt16(tail, endPosition + 10);
        ulong directorySize   = BitConverter.ToUInt32(tail, endPosition + 12);
        ulong directoryOffset = BitConverter.ToUInt32(tail, endPosition + 16);
        int   commentSize     = BitConverter.ToUInt16(tail, endPosition + 20);

        comment = Encoding.UTF8.GetString(tail, endPosition + ZIP_END_SIZE, commentSize);

        // ZIP64 end of central directory, found through its locator just before the end record
        long locatorPosition = endPosition - ZIP64_END_LOCATOR_SIZE;

        if(locatorPosition >= 0 && BitConverter.ToUInt32(tail, (int)locatorPosition) == ZIP64_END_LOCATOR_SIGNATURE)
        {
            ulong  zip64EndOffset = BitConverter.ToUInt64(tail, (int)locatorPosition + 8);
            byte[] zip64End       = new byte[ZIP64_END_SIZE];

            if(zip64EndOffset + ZIP64_END_SIZE <= (ulong)stream.Length)
            {
                stream.Seek((long)zip64EndOffset, SeekOrigin.Begin);
                stream.EnsureRead(zip64End, 0, ZIP64_END_SIZE);

                if(BitConverter.ToUInt32(zip64End, 0) == ZIP64_END_SIGNATURE)
                {
                    entries         = BitConverter.ToUInt64(zip64End, 32);
                    directorySize   = BitConverter.ToUInt64(zip64End, 40);
                    directoryOffset = BitConverter.ToUInt64(zip64End, 48);
                }
            }
        }

        if(directoryOffset + directorySize > (ulong)stream.Length || directorySize > int.MaxValue) return false;

        byte[] directory = new byte[directorySize];
        stream.Seek((long)directoryOffset, SeekOrigin.Begin);
        stream.EnsureRead(directory, 0, directory.Length);

        members = new Dictionary<string, ZipMember>(StringComparer.Ordinal);
        int position = 0;

        for(ulong e = 0; e < entries; e++)
        {
            if(position + ZIP_CENTRAL_HEADER_SIZE > directory.Length ||
               BitConverter.ToUInt32(directory, position) != ZIP_CENTRAL_HEADER_SIGNATURE)
                break;

            ZipMember member = new()
            {
                Method            = BitConverter.ToUInt16(directory, position + 10),
                CompressedSize    = BitConverter.ToUInt32(directory, position + 20),
                UncompressedSize  = BitConverter.ToUInt32(directory, position + 24),
                LocalHeaderOffset = BitConverter.ToUInt32(directory, position + 42),
                DataOffset        = -1
            };

            int nameLength    = BitConverter.ToUInt16(directory, position + 28);
            int extraLength   = BitConverter.ToUInt16(directory, position + 30);
            int commentLength = BitConverter.ToUInt16(directory, position + 32);
            int namePosition  = position + ZIP_CENTRAL_HEADER_SIZE;
            int extraPosition = namePosition + nameLength;

            if(extraPosition + extraLength > directory.Length) break;

            string name = Encoding.UTF8.GetString(directory, namePosition, nameLength);

            ReadZip64Extra(directory, extraPosition, extraLength, ref member);

            // Invalid escapes are left as they are
            members.TryAdd(Uri.UnescapeDataString(name), member);

            position = extraPosition + extraLength + commentLength;
        }

        return true;
    }

    /// <summary>Takes 64-bit sizes and offset from the ZIP64 extra field, for those set to all ones</summary>
    static void ReadZip64Extra(byte[] directory, int position, int length, ref ZipMember member)
    {
        int end = position + length;

        while(position + 4 <= end)
        {
            ushort id       = BitConverter.ToUInt16(directory, position);
            ushort size     = BitConverter.ToUInt16(directory, position + 2);
            int    field    = position + 4;
            int    fieldEnd = Math.Min(field + size, end);

            if(id == ZIP64_EXTRA_FIELD)
            {
                if(member.UncompressedSize == uint.MaxValue && field + 8 <= fieldEnd)
                {
                    member.UncompressedSize =  BitConverter.ToUInt64(directory, field);
                    field                   += 8;
                }

                if(member.CompressedSize == uint.MaxValue && field + 8 <= fieldEnd)
                {
                    member.CompressedSize =  BitConverter.ToUInt64(directory, field);
                    field                 += 8;
                }

                if(member.LocalHeaderOffset == uint.MaxValue && field + 8 <= fieldEnd)
                    member.LocalHeaderOffset = BitConverter.ToUInt64(directory, field);

                return;
            }

            position += 4 + size;
        }
    }

    /// <summary>Finds where the data of a member starts, from its local header</summary>
    bool LocateMemberData(string name, out ZipMember member)
    {
        if(!_members.TryGetValue(name, out member)) return false;

        if(member.DataOffset >= 0) return true;

        if(member.LocalHeaderOffset + ZIP_LOCAL_HEADER_SIZE > (ulong)_stream.Length) return false;

        byte[] header = new byte[ZIP_LOCAL_HEADER_SIZE];
        _stream.Seek((long)member.LocalHeaderOffset, SeekOrigin.Begin);
        _stream.EnsureRead(header, 0, ZIP_LOCAL_HEADER_SIZE);

        if(BitConverter.ToUInt32(header, 0) != ZIP_LOCAL_HEADER_SIGNATURE) return false;

        member.DataOffset = (long)member.LocalHeaderOffset          + ZIP_LOCAL_HEADER_SIZE +
                            BitConverter.ToUInt16(header, 26) + BitConverter.ToUInt16(header, 28);

        if(member.DataOffset + (long)member.CompressedSize > _stream.Length) return false;

        _members[name] = member;

        return true;
    }

    /// <summary>Reads a whole member, decompressing it if needed</summary>
    /// <returns>The member contents, or <c>null</c> if it does not exist or cannot be read</returns>
    byte[] ReadMember(string name)
    {
        if(!LocateMemberData(name, out ZipMember member) || member.CompressedSize > int.MaxValue) return null;

        byte[] data = new byte[member.CompressedSize];
        _stream.Seek(member.DataOffset, SeekOrigin.Begin);
        _stream.EnsureRead(data, 0, data.Length);

        switch(member.Method)
        {
            case ZIP_METHOD_STORED:
                return data;
            case ZIP_METHOD_DEFLATE:
                if(member.UncompressedSize > int.MaxValue) return null;

                try
                {
                    byte[] output = new byte[member.UncompressedSize];

                    using MemoryStream compressed = new(data);
                    using DeflateStream deflate   = new(compressed, CompressionMode.Decompress);
                    int                 read      = deflate.ReadAtLeast(output, output.Length, false);

                    return read == output.Length ? output : output[..read];
                }
                catch(InvalidDataException)
                {
                    return null;
                }
            default:
                return null;
        }
    }

    /// <summary>Reads part of a member</summary>
    /// <returns>The data, or <c>null</c> if the member does not exist or cannot be read</returns>
    byte[] ReadMemberRange(string name, ulong offset, uint length)
    {
        if(!LocateMemberData(name, out ZipMember member)) return null;

        // Compressed members can only be read whole, they are kept for the next chunks in them
        if(member.Method != ZIP_METHOD_STORED)
        {
            if(_compressedMemberName != name)
            {
                _compressedMember     = ReadMember(name);
                _compressedMemberName = name;
            }

            if(_compressedMember is null || offset + length > (ulong)_compressedMember.Length) return null;

            return _compressedMember.AsSpan((int)offset, (int)length).ToArray();
        }

        if(offset + length > member.CompressedSize) return null;

        byte[] data = new byte[length];
        _stream.Seek(member.DataOffset + (long)offset, SeekOrigin.Begin);
        _stream.EnsureRead(data, 0, data.Length);

        return data;
    }

    /// <summary>Gets the member name holding a path under a URN</summary>
    /// <remarks>Members under the volume URN are stored relative to it, any other ones with their full URN</remarks>
    string MemberName(string urn, string path)
    {
        string name = path is null ? urn : urn + "/" + path;

        if(_members.ContainsKey(name)) return name;

        if(_volumeUrn is not null && name.StartsWith(_volumeUrn + "/", StringComparison.Ordinal))
        {
            string relative = name[(_volumeUrn.Length + 1)..];

            if(_members.ContainsKey(relative)) return relative;
        }

        return null;
    }
}