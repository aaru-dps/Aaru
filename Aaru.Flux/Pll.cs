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

    /// <summary>Number of cells of the revolution, from index to index</summary>
    public uint Length { get; init; }

    /// <summary>
    ///     Cells in <see cref="Bits" />: past <see cref="Length" />, those read after the index that ends the revolution
    ///     (<see cref="Revolution.Overrun" />), for fields written across it. Only the first <see cref="Length" /> are
    ///     the revolution's bitstream.
    /// </summary>
    public long Available { get; init; }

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
                                     double frequencyGain = 0.05, double range = 0.1, int longestRun = 16) =>
        ToStream(Counts(revolution.ExtendedIntervals, cellTime, phaseGain, frequencyGain, range, longestRun),
                 revolution,
                 cellTime);

    /// <summary>The cells each interval of a revolution spans</summary>
    /// <param name="intervals">Intervals, the first from the index</param>
    /// <param name="cellTime">Nominal cell time, in nanoseconds</param>
    /// <param name="phaseGain">Share of the timing error that moves the phase</param>
    /// <param name="frequencyGain">Share of the timing error that moves the period</param>
    /// <param name="range">How far the period may move from the nominal one, as a share</param>
    /// <param name="longestRun">Most cells one interval is taken to span</param>
    /// <returns>Cells per interval</returns>
    public static int[] Counts(double[] intervals, double cellTime, double phaseGain = 0.6,
                               double frequencyGain = 0.05, double range = 0.1, int longestRun = 16)
    {
        double period    = cellTime;
        double minPeriod = cellTime * (1 - range);
        double maxPeriod = cellTime * (1 + range);
        int[]  counts    = new int[intervals.Length];

        // Transitions sit in the middle of their cells: the reference starts half a cell before the index, so a
        // transition in the first cell is one cell away from it
        double offset = cellTime / 2;

        for(int i = 0; i < intervals.Length; i++)
        {
            double interval = intervals[i] + offset;
            int    cells    = Math.Clamp((int)Math.Round(interval / period), 1, longestRun);
            double error    = interval - cells * period;

            period = Math.Clamp(period + frequencyGain * error / cells, minPeriod, maxPeriod);

            // The next interval is measured from where the phase follows, not from the transition itself
            offset    = (1 - phaseGain) * error;
            counts[i] = cells;
        }

        return counts;
    }

    /// <summary>Builds the cells of a revolution from the cells each of its intervals spans</summary>
    /// <param name="counts">Cells per interval</param>
    /// <param name="revolution">Revolution they come from, for its length and sector holes</param>
    /// <param name="cellTime">Nominal cell time, in nanoseconds</param>
    /// <returns>Cells, one revolution from the index</returns>
    public static CellStream ToStream(int[] counts, Revolution revolution, double cellTime)
    {
        long cells = 0;

        foreach(int c in counts) cells += c;

        int    inside = revolution.Transitions.Length;
        double used   = inside > 0 ? revolution.Transitions[^1] : 0;
        long   length;
        long   all;

        if(revolution.Overrun.Length > 0 && counts.Length == inside + revolution.Overrun.Length && inside > 0)
        {
            // The index falls inside the interval that crosses it: its cells, in proportion to the time on each side
            long   before   = 0;

            for(int i = 0; i < inside; i++) before += counts[i];

            double crossing = revolution.Overrun[0] - used;
            long   tail     = Math.Clamp((long)Math.Round((revolution.Duration - used) / crossing * counts[inside] - 0.5),
                                         0,
                                         counts[inside] - 1);

            length = before + tail;
            all    = cells;
        }
        else if(counts.Length > inside && revolution.Overrun.Length > 0)
        {
            // Transitions were put back or taken out: the index where the average cell time puts it
            double end  = revolution.Overrun[^1];
            double rate = cells > 0 ? end / (cells - 0.5) : cellTime;
            length = Math.Min(cells, (long)Math.Round(revolution.Duration / rate - 0.5));
            all    = cells;
        }
        else
        {
            // The cells after the last transition, to the end of the revolution
            double rate = cells > 0 && used > 0 ? used / (cells - 0.5) : cellTime;
            long   tail = Math.Max(0, (long)Math.Round((revolution.Duration - used) / rate - 0.5));
            length = cells + tail;
            all    = length;
        }

        byte[] bits     = new byte[(all + 7) / 8];
        long   position = 0;

        foreach(int c in counts)
        {
            position += c;
            bits[(position - 1) >> 3] |= (byte)(0x80 >> (int)((position - 1) & 7));
        }

        uint[] holes = new uint[revolution.SectorHoles.Length];

        for(int h = 0; h < holes.Length; h++)
            holes[h] = (uint)Math.Min(length - 1, Math.Round(revolution.SectorHoles[h] / revolution.Duration * length));

        return new CellStream
        {
            Bits            = bits,
            Length          = (uint)length,
            Available       = all,
            SectorHoles     = holes,
            AverageCellTime = length == 0 ? cellTime : revolution.Duration / length
        };
    }
}