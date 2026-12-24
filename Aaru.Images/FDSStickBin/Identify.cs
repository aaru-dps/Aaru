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
//     Identifies FDSStick controller byte dumps of Famicom Disk System disks.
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
using System.Linq;
using Aaru.CommonTypes.Interfaces;
using Aaru.Flux.Decoders;
using Aaru.Helpers;

namespace Aaru.Images;

public sealed partial class FdsStickBin
{
    /// <summary>Largest side file</summary>
    const long MAX_SIDE_SIZE = 2 * 1024 * 1024;

    /// <summary>What the disk information block holds after its type byte</summary>
    static readonly byte[] _diskInfoMagic = "*NINTENDO-HVC*"u8.ToArray();

#region IMediaImage Members

    /// <inheritdoc />
    public bool Identify(IFilter imageFilter)
    {
        if(!Path.GetExtension(imageFilter.Filename ?? "").Equals(".bin", StringComparison.OrdinalIgnoreCase))
            return false;

        Stream stream = imageFilter.GetDataForkStream();

        if(stream.Length is < 64 or > MAX_SIDE_SIZE) return false;

        byte[] side = new byte[stream.Length];
        stream.Seek(0, SeekOrigin.Begin);
        stream.EnsureRead(side, 0, side.Length);

        return IsSide(FamicomDiskSide.Blocks(side));
    }

#endregion

    /// <summary>
    ///     Whether the blocks of a file are those of a side: the first is the disk information, with its Nintendo
    ///     signature, and some block checks
    /// </summary>
    static bool IsSide(List<(int offset, byte[] bytes, bool valid)> blocks) =>
        blocks.Count > 0                                                   &&
        blocks[0].bytes[0] == FamicomDiskDecoder.DISK_INFO_BLOCK           &&
        blocks[0].bytes.AsSpan(1, _diskInfoMagic.Length).SequenceEqual(_diskInfoMagic) &&
        blocks.Any(static b => b.valid);
}