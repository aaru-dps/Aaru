// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Helpers.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Contains helpers for Microsoft Hyper-V disk images.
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
using System.Buffers.Binary;
using System.Numerics;

namespace Aaru.Images;

public sealed partial class Vhdx
{
    /// <summary>
    ///     CRC-32C of a VHDX structure, computed with its 4 byte checksum field, at <paramref name="checksumOffset" />,
    ///     taken as zero
    /// </summary>
    static uint Crc32C(ReadOnlySpan<byte> data, int checksumOffset)
    {
        uint crc = 0xFFFFFFFF;
        int  i   = 0;

        for(; i + 8 <= data.Length; i += 8)
        {
            ulong value = BinaryPrimitives.ReadUInt64LittleEndian(data[i..]);

            if(checksumOffset >= i && checksumOffset < i + 8)
                value &= ~(0xFFFFFFFFUL << ((checksumOffset - i) * 8));

            crc = BitOperations.Crc32C(crc, value);
        }

        for(; i < data.Length; i++)
            crc = BitOperations.Crc32C(crc, i >= checksumOffset && i < checksumOffset + 4 ? (byte)0 : data[i]);

        return ~crc;
    }

    bool CheckBitmap(ulong sectorAddress)
    {
        var index = (long)(sectorAddress / 8);
        var shift = (int)(sectorAddress  % 8);
        var val   = (byte)(1 << shift);

        if(index >= _sectorBitmap.LongLength) return false;

        return (_sectorBitmap[index] & val) == val;
    }
}