// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : GcrCells.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Flux decoding.
//
// --[ Description ] ----------------------------------------------------------
//
//     The cells of the 4-to-5 GCR Commodore and Victor drives share.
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

namespace Aaru.Flux.Decoders;

/// <summary>
///     The cells of the 4-to-5 GCR that Commodore and Victor drives share: every nibble is five cells, never more than
///     two zeros in a row, and a run of ten or more ones, which no code can make, marks the start of a block
/// </summary>
internal static class GcrCells
{
    /// <summary>Cells of a nibble</summary>
    public const int NIBBLE_CELLS = 5;

    /// <summary>Cells of a byte</summary>
    public const int BYTE_CELLS = 10;

    /// <summary>Nibble to five cells, as the Commodore 1541 documentation lists them</summary>
    static readonly byte[] _encode =
    [
        0x0A, 0x0B, 0x12, 0x13, 0x0E, 0x0F, 0x16, 0x17, 0x09, 0x19, 0x1A, 0x1B, 0x0D, 0x1D, 0x1E, 0x15
    ];

    /// <summary>Five cells to nibble, -1 for those that are no code</summary>
    static readonly sbyte[] _decode = BuildDecode();

    static sbyte[] BuildDecode()
    {
        sbyte[] table = new sbyte[32];

        for(int i = 0; i < table.Length; i++) table[i] = -1;

        for(int i = 0; i < _encode.Length; i++) table[_encode[i]] = (sbyte)i;

        return table;
    }

    /// <summary>The nibble five cells hold</summary>
    /// <param name="cells">Cells</param>
    /// <param name="cell">First of the five</param>
    /// <returns>The nibble, -1 if the cells are no code</returns>
    public static int Nibble(Cells cells, long cell)
    {
        int code = 0;

        for(int i = 0; i < NIBBLE_CELLS; i++) code = code << 1 | (cells[cell + i] ? 1 : 0);

        return _decode[code];
    }

    /// <summary>Bytes of GCR cells, each two nibbles, the first the high one</summary>
    /// <param name="cells">Cells</param>
    /// <param name="cell">First cell</param>
    /// <param name="count">Bytes to read</param>
    /// <param name="invalid">Bytes that held cells that are no code, read as zero in that nibble</param>
    /// <returns>The bytes</returns>
    public static byte[] Bytes(Cells cells, long cell, int count, out int invalid)
    {
        byte[] bytes = new byte[count];
        invalid = 0;

        for(int i = 0; i < count; i++)
        {
            int high = Nibble(cells, cell + i * BYTE_CELLS);
            int low  = Nibble(cells, cell + i * BYTE_CELLS + NIBBLE_CELLS);

            if(high < 0 || low < 0) invalid++;

            bytes[i] = (byte)((high < 0 ? 0 : high) << 4 | (low < 0 ? 0 : low));
        }

        return bytes;
    }

    /// <summary>The next run of ones long enough to be a sync, that starts before a limit</summary>
    /// <param name="cells">Cells</param>
    /// <param name="from">Cell to search from; a run is only a sync if it starts here or after a zero</param>
    /// <param name="limit">The sync must start before this cell</param>
    /// <param name="minimum">Ones that make a sync</param>
    /// <param name="start">First cell of the sync</param>
    /// <param name="end">First cell after it, the first of the zeros that follow</param>
    /// <returns><c>true</c> if there is one</returns>
    public static bool NextSync(Cells cells, long from, long limit, int minimum, out long start, out long end)
    {
        start = end = -1;

        for(long c = from; c < limit;)
        {
            if(!cells[c])
            {
                c++;

                continue;
            }

            long run = c;

            while(cells[run] && run - c < 4096) run++;

            if(run - c >= minimum && (c == from || !cells[c - 1]))
            {
                start = c;
                end   = run;

                return true;
            }

            c = run;
        }

        return false;
    }

    /// <summary>Whether any cell of a span is weak, the span wrapping at the end of the track</summary>
    public static bool Weak(byte[] mask, uint length, long from, long to)
    {
        for(long c = from; c < to; c++)
        {
            long i = c % length;

            if((mask[i >> 3] & 0x80 >> (int)(i & 7)) != 0) return true;
        }

        return false;
    }
}