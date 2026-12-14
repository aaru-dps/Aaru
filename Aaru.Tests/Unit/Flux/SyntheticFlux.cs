// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : SyntheticFlux.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Aaru unit testing.
//
// --[ License ] --------------------------------------------------------------
//
//     This program is free software: you can redistribute it and/or modify
//     it under the terms of the GNU General Public License as
//     published by the Free Software Foundation, either version 3 of the
//     License, or (at your option) any later version.
//
//     This program is distributed in the hope that it will be useful,
//     but WITHOUT ANY WARRANTY; without even the implied warranty of
//     MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
//     GNU General Public License for more details.
//
//     You should have received a copy of the GNU General Public License
//     along with this program.  If not, see <http://www.gnu.org/licenses/>.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/

using System;
using System.Collections.Generic;
using Aaru.Flux;

namespace Aaru.Tests.Unit.Flux;

/// <summary>Flux for the tests of the format decoders: cells in, revolutions with jitter out</summary>
internal static class SyntheticFlux
{
    /// <summary>One revolution of the cells of a track, each transition a Gaussian jitter off its cell</summary>
    /// <param name="bits">Cells, most significant bit first</param>
    /// <param name="length">Number of cells</param>
    /// <param name="cellTime">Cell time in nanoseconds</param>
    /// <param name="seed">Seed of the jitter</param>
    /// <param name="jitter">Standard deviation of the jitter, as a fraction of a cell</param>
    public static Revolution Revolution(byte[] bits, uint length, double cellTime, int seed, double jitter = 0.03)
    {
        Random       random      = new(seed);
        List<double> transitions = [];

        for(int i = 0; i < length; i++)
        {
            if((bits[i >> 3] & 0x80 >> (i & 7)) == 0) continue;

            double u1 = 1.0 - random.NextDouble();
            double u2 = random.NextDouble();

            transitions.Add((i + 0.5) * cellTime +
                            Math.Sqrt(-2 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2) * jitter * cellTime);
        }

        return new Revolution { Transitions = transitions.ToArray(), Duration = length * cellTime };
    }

    /// <summary>Cells from a list of booleans, most significant bit first</summary>
    public static byte[] Pack(IReadOnlyList<bool> cells, int length)
    {
        byte[] bits = new byte[(length + 7) / 8];

        for(int i = 0; i < length && i < cells.Count; i++)
            if(cells[i])
                bits[i >> 3] |= (byte)(0x80 >> (i & 7));

        return bits;
    }
}