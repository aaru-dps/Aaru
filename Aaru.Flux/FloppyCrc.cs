// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FloppyCrc.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Flux decoding.
//
// --[ Description ] ----------------------------------------------------------
//
//     CRC of floppy ID and data fields.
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

namespace Aaru.Flux;

/// <summary>
///     CRC of the ID and data fields of IBM and most other floppy formats: CRC-16/CCITT, polynomial 0x1021 most
///     significant bit first, seeded with 0xFFFF, stored most significant byte first. Over a field with its CRC, it is 0.
/// </summary>
public static class FloppyCrc
{
    static readonly ushort[] _table = MakeTable();

    static ushort[] MakeTable()
    {
        ushort[] table = new ushort[256];

        for(int i = 0; i < 256; i++)
        {
            int crc = i << 8;

            for(int b = 0; b < 8; b++) crc = (crc & 0x8000) != 0 ? crc << 1 ^ 0x1021 : crc << 1;

            table[i] = (ushort)crc;
        }

        return table;
    }

    /// <summary>Continues a CRC over more bytes</summary>
    /// <param name="crc">CRC so far, 0xFFFF to start</param>
    /// <param name="bytes">Bytes</param>
    /// <returns>CRC</returns>
    public static ushort Update(ushort crc, params byte[] bytes)
    {
        foreach(byte b in bytes) crc = (ushort)(crc << 8 ^ _table[(crc >> 8 ^ b) & 0xFF]);

        return crc;
    }

    /// <summary>CRC of bytes, seeded with 0xFFFF</summary>
    public static ushort Compute(params byte[] bytes) => Update(0xFFFF, bytes);
}