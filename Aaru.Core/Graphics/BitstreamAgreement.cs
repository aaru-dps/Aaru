// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : BitstreamAgreement.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Core algorithms.
//
// --[ Description ] ----------------------------------------------------------
//
//     Compares the cells that several revolutions decide for a track.
//
// --[ License ] --------------------------------------------------------------
//
//     This program is free software: you can redistribute it and/or modify
//     it under the terms of the GNU General public License as
//     published by the Free Software Foundation, either version 3 of the
//     License, or (at your option) any later version.
//
//     This program is distributed in the hope that it will be useful,
//     but WITHOUT ANY WARRANTY; without even the implied warranty of
//     MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
//     GNU General public License for more details.
//
//     You should have received a copy of the GNU General public License
//     along with this program.  If not, see <http://www.gnu.org/licenses/>.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/

using System;
using System.Collections.Generic;

namespace Aaru.Core.Graphics;

/// <summary>
///     Compares the cells of a track as decided on several revolutions with the cells of its bitstream. The cell clock
///     drifts and the index falls inside a cell, so revolutions are lined up in blocks, each shifted by the few cells
///     that match the bitstream best, before cells are compared.
/// </summary>
public static class BitstreamAgreement
{
    /// <summary>Cells in a block that is lined up as one</summary>
    const int BLOCK = 128;

    /// <summary>Most cells a block may be shifted</summary>
    const int REACH = 12;

    /// <summary>The value of a cell no revolution could be compared on</summary>
    public const byte UNKNOWN = 255;

    /// <summary>For each cell of a bitstream, the share of other revolutions that decided it the same</summary>
    /// <param name="reference">Cells of the bitstream, most significant bit first</param>
    /// <param name="length">Number of cells of the bitstream</param>
    /// <param name="others">Cells and number of cells of each of the other revolutions</param>
    /// <returns>For each cell 0 to 100, or <see cref="UNKNOWN" /> where no revolution reaches it</returns>
    public static byte[] Compute(byte[] reference, uint length, IReadOnlyList<(byte[] bits, long length)> others)
    {
        byte[] agreement = new byte[length];
        int[]  agree     = new int[length];
        int[]  total     = new int[length];

        foreach((byte[] bits, long count) in others)
        {
            int shift = 0;

            for(long block = 0; block < length; block += BLOCK)
            {
                long end = Math.Min(length, block + BLOCK);

                // The shift with fewest mismatches; the previous one on a tie, then the smallest
                int  best      = int.MaxValue;
                int  bestShift = shift;

                for(int s = -REACH; s <= REACH; s++)
                {
                    int  mismatches = 0;
                    long compared   = 0;

                    for(long c = block; c < end && mismatches <= best; c++)
                    {
                        long o = c + s;

                        if(o < 0 || o >= count) continue;

                        compared++;

                        if(Cell(reference, c) != Cell(bits, o)) mismatches++;
                    }

                    if(compared == 0) continue;

                    if(mismatches < best || mismatches == best && Math.Abs(s - shift) < Math.Abs(bestShift - shift))
                    {
                        best      = mismatches;
                        bestShift = s;
                    }
                }

                shift = bestShift;

                for(long c = block; c < end; c++)
                {
                    long o = c + shift;

                    if(o < 0 || o >= count) continue;

                    total[c]++;

                    if(Cell(reference, c) == Cell(bits, o)) agree[c]++;
                }
            }
        }

        for(long c = 0; c < length; c++)
            agreement[c] = total[c] == 0 ? UNKNOWN : (byte)Math.Round(100.0 * agree[c] / total[c]);

        return agreement;
    }

    static bool Cell(byte[] bits, long cell) => (bits[cell >> 3] & 0x80 >> (int)(cell & 7)) != 0;
}
