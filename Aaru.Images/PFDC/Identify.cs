// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Identify.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Identifies PCE floppy disk container images (PFDC).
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
using Aaru.CommonTypes.Interfaces;

namespace Aaru.Images;

public sealed partial class PFDC
{
#region IFloppyImage Members

    /// <inheritdoc />
    public bool Identify(IFilter imageFilter) => DetectVersion(imageFilter.GetDataForkStream()) >= 0;

#endregion

    /// <summary>Gets the version of a PFDC file from its header</summary>
    /// <param name="stream">Stream</param>
    /// <returns>Version (0, 1, 2 or 4), -1 if it is not a PFDC file</returns>
    static int DetectVersion(Stream stream)
    {
        if(stream.Length < OLD_HEADER_SIZE) return -1;

        Span<byte> header = stackalloc byte[OLD_HEADER_SIZE];
        stream.Seek(0, SeekOrigin.Begin);
        stream.ReadExactly(header);

        if(BinaryPrimitives.ReadUInt32BigEndian(header) != MAGIC) return -1;

        uint second = BinaryPrimitives.ReadUInt32BigEndian(header[4..]);

        // Version 4 is a chunk file: its header chunk has a right CRC and the version
        if(second is not (0 or VERSION_1 or VERSION_2))
        {
            return PceChunks.ReadHeader(stream, CHUNK_PFDC, 4, out byte[] chunk) &&
                   BinaryPrimitives.ReadUInt32BigEndian(chunk) == VERSION_4
                       ? 4
                       : -1;
        }

        uint count  = BinaryPrimitives.ReadUInt32BigEndian(header[8..]);
        uint offset = BinaryPrimitives.ReadUInt32BigEndian(header[12..]);

        // The first sector or chunk is after the header and inside the file
        if(offset < OLD_HEADER_SIZE || offset > stream.Length) return -1;

        switch(second)
        {
            // Every sector takes at least its header and one byte of data
            case 0 when count * 13UL <= (ulong)(stream.Length - offset):
                return 0;
            case VERSION_1 when count * 17UL <= (ulong)(stream.Length - offset):
                return 1;

            // Version 2 has no count, and its file ends with an end chunk and the file's CRC
            case VERSION_2 when count == 0 && stream.Length - offset >= 12:
                return 2;
            default:
                return -1;
        }
    }
}