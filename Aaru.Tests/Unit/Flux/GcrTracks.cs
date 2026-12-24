// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : GcrTracks.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Flux decoding.
//
// --[ Description ] ----------------------------------------------------------
//
//     Builds GCR tracks as cells and as flux for the Commodore, Victor and Brother tests.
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
using Aaru.Flux;

namespace Aaru.Tests.Unit.Flux;

/// <summary>
///     Builds GCR tracks as cells and as flux, for the Commodore, Victor and Brother tests: the encoders here are
///     written from the formats, not from the decoders
/// </summary>
internal static class GcrTracks
{
    /// <summary>Commodore and Victor 4-to-5 GCR, nibble to cells</summary>
    static readonly byte[] _nibbles =
    [
        0x0A, 0x0B, 0x12, 0x13, 0x0E, 0x0F, 0x16, 0x17, 0x09, 0x19, 0x1A, 0x1B, 0x0D, 0x1D, 0x1E, 0x15
    ];

    /// <summary>Adds the low <paramref name="count" /> bits of a value, the most significant first</summary>
    internal static void Bits(List<bool> cells, uint value, int count)
    {
        for(int i = count - 1; i >= 0; i--) cells.Add((value >> i & 1) != 0);
    }

    /// <summary>Adds ones, the sync of Commodore, Victor and Brother tracks</summary>
    internal static void Ones(List<bool> cells, int count)
    {
        for(int i = 0; i < count; i++) cells.Add(true);
    }

    /// <summary>Adds the 0101 pattern the gaps are written in</summary>
    internal static void Gap(List<bool> cells, int count)
    {
        for(int i = 0; i < count; i++) cells.Add((i & 1) != 0);
    }

    /// <summary>Adds bytes in Commodore and Victor GCR</summary>
    internal static void Bytes(List<bool> cells, IEnumerable<byte> bytes)
    {
        foreach(byte b in bytes)
        {
            Bits(cells, _nibbles[b >> 4], 5);
            Bits(cells, _nibbles[b & 15], 5);
        }
    }

    /// <summary>Pads a track with gap to a number of cells</summary>
    internal static void PadTo(List<bool> cells, int count)
    {
        while(cells.Count < count) cells.Add((cells.Count & 1) != 0);
    }

    /// <summary>The cells rotated so the track starts that many cells before its end</summary>
    internal static List<bool> Rotate(List<bool> cells, int beforeEnd)
    {
        int rotate = cells.Count - beforeEnd;

        return [..cells.GetRange(rotate, cells.Count - rotate), ..cells.GetRange(0, rotate)];
    }

    /// <summary>The cells as the bitstream stores them, most significant bit first</summary>
    internal static byte[] Pack(List<bool> cells)
    {
        byte[] bits = new byte[(cells.Count + 7) / 8];

        for(int i = 0; i < cells.Count; i++)
            if(cells[i])
                bits[i / 8] |= (byte)(0x80 >> i % 8);

        return bits;
    }

    /// <summary>One revolution of flux for the cells, a transition in each cell that is a one, with jitter</summary>
    internal static Revolution Flux(List<bool> cells, double cellTime, int seed)
    {
        Random       random      = new(seed);
        List<double> transitions = [];

        for(int i = 0; i < cells.Count; i++)
        {
            if(!cells[i]) continue;

            double u1 = 1.0 - random.NextDouble();
            double u2 = random.NextDouble();

            transitions.Add((i + 0.5) * cellTime +
                            Math.Sqrt(-2 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2) * 0.03 * cellTime);
        }

        return new Revolution { Transitions = transitions.ToArray(), Duration = cells.Count * cellTime };
    }
}