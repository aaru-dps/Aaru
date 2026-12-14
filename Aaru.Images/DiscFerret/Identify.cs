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
//     Identifies DiscFerret flux images.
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
using Aaru.CommonTypes.Interfaces;
using Aaru.Helpers;

namespace Aaru.Images;

public sealed partial class DiscFerret
{
#region IMediaImage Members

    /// <inheritdoc />
    public bool Identify(IFilter imageFilter)
    {
        Stream stream = imageFilter.GetDataForkStream();

        // The magic and the first block's header
        if(stream.Length < 4 + BLOCK_HEADER_SIZE) return false;

        stream.Position = 0;
        byte[] header = new byte[4 + BLOCK_HEADER_SIZE];
        stream.EnsureRead(header, 0, header.Length);

        uint magic = BitConverter.ToUInt32(header, 0);

        if(magic != DFI_MAGIC && magic != DFI_MAGIC2) return false;

        BlockHeader block = Marshal.ByteArrayToStructureBigEndian<BlockHeader>(header, 4, BLOCK_HEADER_SIZE);

        return block.cylinder <= MAX_CYLINDER &&
               block.head     <= MAX_HEAD     &&
               block.length   <= stream.Length - 4 - BLOCK_HEADER_SIZE;
    }

#endregion
}