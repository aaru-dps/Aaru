// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Identify.cs
// Author(s)      : Ricardo Escobar <348416+REscobar@users.noreply.github.com>
//
// Component      : Disc image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Identifies Cso and Zso compressed disc images.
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

using Aaru.CommonTypes.Interfaces;
using Aaru.Helpers;
using System.IO;

namespace Aaru.Images;

public partial class Cso
{
    #region IOpticalMediaImage Members

    /// <inheritdoc />
    public bool Identify(IFilter imageFilter)
    {
        Stream stream = imageFilter.GetDataForkStream();

        if(stream.Length < HEADER_LENGTH) return false;

        stream.Seek(0, SeekOrigin.Begin);

        var headerBytes = new byte[HEADER_LENGTH];
        stream.EnsureRead(headerBytes, 0, HEADER_LENGTH);

        CsoHeader header = Marshal.SpanToStructureLittleEndian<CsoHeader>(headerBytes);

        if((header.Magic != CSO_MAGIC && header.Magic != ZSO_MAGIC) ||
            header.Version > 1 ||
            header.HeaderSize > HEADER_LENGTH ||
            header.Align > 31 ||
            header.TotalBytes > long.MaxValue ||
            header.TotalBytes % ISO_LOGICAL_SECTOR_SIZE != 0 ||
            header.BlockSize == 0 ||
            header.BlockSize > MAX_BLOCK_SIZE ||
            header.BlockSize % ISO_LOGICAL_SECTOR_SIZE != 0) return false;

        return true;
    }
    #endregion
}