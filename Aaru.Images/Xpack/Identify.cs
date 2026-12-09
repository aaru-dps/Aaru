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
//     Identifies XPACK compressed diskette images.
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


using System.IO;
using Aaru.CommonTypes.Interfaces;
using Aaru.Helpers;

namespace Aaru.Images;

public sealed partial class Xpack
{
#region IMediaImage Members

    /// <inheritdoc />
    public bool Identify(IFilter imageFilter)
    {
        Stream stream = imageFilter.GetDataForkStream();

        if(stream.Length < HEADER_SIZE + BLOCK_HEADER_SIZE) return false;

        stream.Seek(0, SeekOrigin.Begin);

        byte[] buffer = new byte[HEADER_SIZE + BLOCK_HEADER_SIZE];
        stream.EnsureRead(buffer, 0, buffer.Length);

        Header      header      = Marshal.ByteArrayToStructureLittleEndian<Header>(buffer);
        BlockHeader systemBlock = Marshal.ByteArrayToStructureLittleEndian<BlockHeader>(buffer, HEADER_SIZE,
                                                                                            BLOCK_HEADER_SIZE);

        // The system area holds at least the boot sector and is whole sectors
        return header.magic == MAGIC                                          &&
               header.type  == DISKETTE_IMAGE                                 &&
               header.sectors > 0                                             &&
               systemBlock.uncompressedLength >= SECTOR_SIZE                  &&
               systemBlock.uncompressedLength % SECTOR_SIZE == 0              &&
               systemBlock.uncompressedLength <= header.sectors * SECTOR_SIZE &&
               systemBlock.compressedLength > 0                               &&
               HEADER_SIZE + BLOCK_HEADER_SIZE + systemBlock.compressedLength <= stream.Length;
    }

#endregion
}