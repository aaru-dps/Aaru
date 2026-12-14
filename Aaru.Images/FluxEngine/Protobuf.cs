// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Protobuf.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Reads and writes the protocol buffer encoding of FL2 files.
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
using System.IO;

namespace Aaru.Images;

public sealed partial class FluxEngine
{
    /// <summary>Reads a protocol buffer varint from a stream</summary>
    /// <returns><c>false</c> if the stream ends or the varint is longer than ten bytes</returns>
    static bool TryReadVarint(Stream stream, out ulong value)
    {
        value = 0;

        for(int shift = 0; shift < 70; shift += 7)
        {
            int b = stream.ReadByte();

            if(b < 0) return false;

            value |= (ulong)(b & 0x7F) << shift;

            if((b & 0x80) == 0) return true;
        }

        return false;
    }

    /// <summary>Reads a protocol buffer varint from a buffer</summary>
    /// <returns><c>false</c> if the buffer ends or the varint is longer than ten bytes</returns>
    static bool TryReadVarint(ReadOnlySpan<byte> buffer, ref int position, out ulong value)
    {
        value = 0;

        for(int shift = 0; shift < 70; shift += 7)
        {
            if(position >= buffer.Length) return false;

            byte b = buffer[position++];
            value |= (ulong)(b & 0x7F) << shift;

            if((b & 0x80) == 0) return true;
        }

        return false;
    }

    /// <summary>Skips the value of a field of a stream</summary>
    /// <returns><c>false</c> if the wire type is not one FL2 files may hold or the stream ends</returns>
    static bool TrySkipField(Stream stream, int wireType)
    {
        switch(wireType)
        {
            case WIRE_VARINT:
                return TryReadVarint(stream, out _);
            case WIRE_FIXED64:
                stream.Position += 8;

                return stream.Position <= stream.Length;
            case WIRE_FIXED32:
                stream.Position += 4;

                return stream.Position <= stream.Length;
            case WIRE_LENGTH_DELIMITED:
                if(!TryReadVarint(stream, out ulong length) || length > (ulong)(stream.Length - stream.Position))
                    return false;

                stream.Position += (long)length;

                return true;
            default:
                return false;
        }
    }

    /// <summary>Skips the value of a field of a buffer</summary>
    /// <returns><c>false</c> if the wire type is not one FL2 files may hold or the buffer ends</returns>
    static bool TrySkipField(ReadOnlySpan<byte> buffer, ref int position, int wireType)
    {
        switch(wireType)
        {
            case WIRE_VARINT:
                return TryReadVarint(buffer, ref position, out _);
            case WIRE_FIXED64:
                position += 8;

                return position <= buffer.Length;
            case WIRE_FIXED32:
                position += 4;

                return position <= buffer.Length;
            case WIRE_LENGTH_DELIMITED:
                if(!TryReadVarint(buffer, ref position, out ulong length) ||
                   length > (ulong)(buffer.Length - position))
                    return false;

                position += (int)length;

                return true;
            default:
                return false;
        }
    }
}