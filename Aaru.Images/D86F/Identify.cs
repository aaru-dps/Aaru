// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Identify.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disc image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Identifies 86Box floppy images (86F).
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
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using Aaru.CommonTypes.Interfaces;
using Aaru.Helpers;

namespace Aaru.Images;

[SuppressMessage("ReSharper", "UnusedType.Global")]
public sealed partial class D86F
{
#region IWritableBitstreamImage Members

    /// <inheritdoc />
    public bool Identify(IFilter imageFilter)
    {
        Stream stream = imageFilter.GetDataForkStream();

        if(stream.Length < HEADER_SIZE + TABLE_ENTRIES * 2) return false;

        byte[] block = new byte[HEADER_SIZE + 4];
        stream.Seek(0, SeekOrigin.Begin);
        stream.EnsureRead(block, 0, block.Length);

        Header header = Marshal.ByteArrayToStructureLittleEndian<Header>(block);

        return IsValid(header, BitConverter.ToUInt32(block, HEADER_SIZE), stream.Length);
    }

#endregion

    /// <summary>
    ///     Whether a header is one 86Box loads: the signature, version 2.11 or 2.12, no flags it does not define, and a
    ///     first track after the track table and inside the file
    /// </summary>
    static bool IsValid(Header header, uint firstTrack, long length)
    {
        if(header.signature is null || !header.signature.SequenceEqual(_signature)) return false;

        if(header.version is not (VERSION_2_11 or VERSION_2_12)) return false;

        if(((ushort)header.flags & 0xC000) != 0) return false;

        int tableSize = (header.flags.HasFlag(DiskFlags.TwoSides) ? TABLE_ENTRIES : TABLE_ENTRIES / 2) * 4;

        return firstTrack >= HEADER_SIZE + tableSize && firstTrack < length;
    }
}