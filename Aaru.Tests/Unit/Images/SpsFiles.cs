// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : SpsFiles.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Aaru unit testing.
//
// --[ License ] --------------------------------------------------------------
//
//     This program is free software: you can redistribute it and/or modify
//     it under the terms of the GNU General Public License as
//     published by the Free Software Foundation, either version 3 of the
//     License, or (at your option) any later version.
//
//     This program is distributed in the hope that it will be useful,
//     but WITHOUT ANY WARRANTY; without even the implied warranty of
//     MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
//     GNU General Public License for more details.
//
//     You should have received a copy of the GNU General Public License
//     along with this program.  If not, see <http://www.gnu.org/licenses/>.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO.Hashing;
using System.Text;

namespace Aaru.Tests.Unit.Images;

/// <summary>Builds files of the SPS chunk container (IPF, CT RAW) in memory, for the IPF and CT RAW tests</summary>
static class SpsFiles
{
    /// <summary>Big-endian 32-bit words</summary>
    internal static byte[] Words(params uint[] words)
    {
        byte[] bytes = new byte[words.Length * 4];

        for(int i = 0; i < words.Length; i++) BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(i * 4), words[i]);

        return bytes;
    }

    /// <summary>A chunk: its header with the right CRC, then its record</summary>
    internal static byte[] Chunk(string id, byte[] record)
    {
        byte[] chunk = new byte[12 + record.Length];
        Encoding.ASCII.GetBytes(id).CopyTo(chunk, 0);
        BinaryPrimitives.WriteUInt32BigEndian(chunk.AsSpan(4), (uint)chunk.Length);
        record.CopyTo(chunk, 12);
        BinaryPrimitives.WriteUInt32BigEndian(chunk.AsSpan(8), Crc32.HashToUInt32(chunk));

        return chunk;
    }

    /// <summary>The CAPS chunk every file starts with</summary>
    internal static byte[] Caps()
    {
        return Chunk("CAPS", []);
    }

    /// <summary>A DATA chunk and its data area</summary>
    internal static byte[] Data(uint key, byte[] area, bool withCrc = true)
    {
        byte[] chunk = Chunk("DATA",
                             Words((uint)area.Length, (uint)area.Length * 8,
                                   withCrc && area.Length > 0 ? Crc32.HashToUInt32(area) : 0, key));

        return Concat(chunk, area);
    }

    /// <summary>Concatenates byte arrays</summary>
    internal static byte[] Concat(params byte[][] parts)
    {
        List<byte> all = [];

        foreach(byte[] part in parts) all.AddRange(part);

        return all.ToArray();
    }
}