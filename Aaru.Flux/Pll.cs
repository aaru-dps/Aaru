// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Pll.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Flux decoding.
//
// --[ Description ] ----------------------------------------------------------
//
//     Recovers the cells of a revolution with a phase-locked loop.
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

namespace Aaru.Flux;

/// <summary>Cells of one revolution, as recovered from its flux</summary>
public sealed class CellStream
{
    /// <summary>Cells, packed most significant bit first: 1 where there is a transition</summary>
    public byte[] Bits { get; init; }

    /// <summary>Number of cells</summary>
    public uint Length { get; init; }

    /// <summary>Cell where each sector hole falls, for hard-sectored media</summary>
    public uint[] SectorHoles { get; init; } = [];

    /// <summary>Average cell time over the revolution, in nanoseconds</summary>
    public double AverageCellTime { get; init; }

    /// <summary>Whether a cell is a transition</summary>
    public bool this[long cell] => (Bits[cell >> 3] & 0x80 >> (int)(cell & 7)) != 0;
}

/// <summary>
///     A conventional digital phase-locked loop. It is the baseline the recovery decoders are measured against, and
///     what is used where they do not apply.
/// </summary>
public static class Pll
{
    /// <summary>Recovers the cells of a revolution</summary>
    /// <param name="revolution">Revolution</param>
    /// <param name="cellTime">Nominal cell time, in nanoseconds</param>
    /// <param name="phaseGain">Share of the timing error that moves the phase</param>
    /// <param name="frequencyGain">Share of the timing error that moves the period</param>
    /// <param name="range">How far the period may move from the nominal one, as a share</param>
    /// <param name="longestRun">Most cells one interval is taken to span</param>
    /// <returns>Cells, one revolution from the index</returns>
    public static CellStream Recover(Revolution revolution, double cellTime, double phaseGain = 0.6,
                                     double frequencyGain = 0.05, double range = 0.1, int longestRun = 16)
    {
        double     period    = cellTime;
        double     minPeriod = cellTime * (1 - range);
        double     maxPeriod = cellTime * (1 + range);
        // Transitions sit in the middle of their cells: the reference starts half a cell before the index, so a transition
        // in the first cell is one cell away from it
        double     last      = -cellTime / 2;
        List<byte> bits      = new((int)(revolution.Duration / cellTime / 8) + 2);
        uint       length    = 0;
        byte       current   = 0;

        void Append(int zeros)
        {
            for(int i = 0; i <= zeros; i++)
            {
                if(i == zeros) current |= (byte)(0x80 >> (int)(length & 7));

                length++;

                if((length & 7) != 0) continue;

                bits.Add(current);
                current = 0;
            }
        }

        foreach(double t in revolution.Transitions)
        {
            double interval = t - last;
            int    cells    = (int)Math.Round(interval / period);

            cells = Math.Clamp(cells, 1, longestRun);

            double error = interval - cells * period;

            period = Math.Clamp(period + frequencyGain * error / cells, minPeriod, maxPeriod);

            // The cell ends where the transition was, less the share of the error the phase does not follow
            last = t - (1 - phaseGain) * error;

            Append(cells - 1);
        }

        // Cells without transitions to the end of the revolution, after the cell of the last transition
        int tail = Math.Max(0, (int)Math.Round((revolution.Duration - last) / period - 0.5));

        for(int i = 0; i < tail; i++)
        {
            length++;

            if((length & 7) != 0) continue;

            bits.Add(current);
            current = 0;
        }

        if((length & 7) != 0) bits.Add(current);

        uint[] holes = new uint[revolution.SectorHoles.Length];

        for(int h = 0; h < holes.Length; h++)
            holes[h] = (uint)Math.Min(length - 1, Math.Round(revolution.SectorHoles[h] / revolution.Duration * length));

        return new CellStream
        {
            Bits            = bits.ToArray(),
            Length          = length,
            SectorHoles     = holes,
            AverageCellTime = length == 0 ? cellTime : revolution.Duration / length
        };
    }
}