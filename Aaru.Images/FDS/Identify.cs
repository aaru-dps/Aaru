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
//     Identifies Famicom Disk System disk images (.fds).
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
using Aaru.CommonTypes.Interfaces;
using Aaru.Flux.Decoders;
using Aaru.Helpers;

namespace Aaru.Images;

public sealed partial class Fds
{
#region IMediaImage Members

    /// <inheritdoc />
    public bool Identify(IFilter imageFilter)
    {
        Stream stream = imageFilter.GetDataForkStream();

        if(stream.Length < SIDE_SIZE) return false;

        byte[] start = new byte[HEADER_SIZE + 1 + 14];
        stream.Seek(0, SeekOrigin.Begin);
        stream.EnsureRead(start, 0, start.Length);

        return SidesOffset(start, stream.Length) >= 0;
    }

#endregion

    /// <summary>Where the sides start: after the header, or at the start of a file without one</summary>
    /// <param name="start">The first bytes of the file, at least 31</param>
    /// <param name="length">Size of the file</param>
    /// <returns>Offset of the first side, -1 if the file is not whole sides with a disk information block</returns>
    static int SidesOffset(byte[] start, long length)
    {
        bool header = start.AsSpan(0, _signature.Length).SequenceEqual(_signature);
        int  offset = header ? HEADER_SIZE : 0;

        if((length - offset) % SIDE_SIZE != 0 || (length - offset) / SIDE_SIZE is < 1 or > MAX_SIDES) return -1;

        if(start[offset] != 1 || !start.AsSpan(offset + 1, _diskInfoMagic.Length).SequenceEqual(_diskInfoMagic))
            return -1;

        return offset;
    }

    /// <summary>The blocks of a side, as the BIOS reads them, up to the first that is not where it should be</summary>
    /// <param name="side">The side's bytes</param>
    /// <returns>The blocks, each with its type byte</returns>
    static List<byte[]> Blocks(ReadOnlySpan<byte> side)
    {
        List<byte[]> blocks = [];
        int                                     pos    = 0;
        int                                     size   = -1;

        while(pos < side.Length)
        {
            byte type     = side[pos];
            int  expected = blocks.Count switch
                            {
                                0 => FamicomDiskDecoder.DISK_INFO_BLOCK,
                                1 => FamicomDiskDecoder.FILE_AMOUNT_BLOCK,
                                _ => blocks[^1][0] == FamicomDiskDecoder.FILE_HEADER_BLOCK
                                         ? FamicomDiskDecoder.FILE_DATA_BLOCK
                                         : FamicomDiskDecoder.FILE_HEADER_BLOCK
                            };

            if(type != expected) break;

            int length = FamicomDiskDecoder.BlockSize(type, size);

            if(length < 0 || pos + length > side.Length) break;

            byte[] block = side.Slice(pos, length).ToArray();

            size =  type == FamicomDiskDecoder.FILE_HEADER_BLOCK
                        ? FamicomDiskDecoder.FileSize(block)
                        : -1;
            pos  += length;
            blocks.Add(block);
        }

        return blocks;
    }
}