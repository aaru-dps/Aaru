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

    /// <summary>Cells decided before the index, in the lead-in, and dropped: cell 0 of the stream is this one of the read</summary>
    public long Skipped { get; init; }

    /// <summary>Cell where each sector hole falls, for hard-sectored media</summary>
    public uint[] SectorHoles { get; init; } = [];

    /// <summary>Average cell time over the revolution, in nanoseconds</summary>
    public double AverageCellTime { get; init; }

    /// <summary>Whether a cell is a transition</summary>
    public bool this[long cell] => (Bits[cell >> 3] & 0x80 >> (int)(cell & 7)) != 0;

    /// <summary>
    ///     Cells of one turn such that, read as a circle, the track joins its end to its start as the medium does: the
    ///     count near <see cref="Length" /> after which the cells read past the index repeat those after it. The index
    ///     falls inside a cell, so the count between index pulses may be one off, which breaks any field read across
    ///     the join. Gaps of one repeated byte match at steps of its cells too, so the count closest to
    ///     <see cref="Length" /> among the best is taken.
    /// </summary>
    /// <param name="window">Cells compared after the start</param>
    /// <param name="reach">How far from <see cref="Length" /> to look</param>
    /// <returns>The count; <see cref="Length" /> where too few cells were read past the index, or none matches</returns>
    public uint SeamlessLength(int window = 2048, int reach = 128)
    {
        if(Length <= window + reach || Available < Length + reach + window) return Length;

        int  best       = int.MaxValue;
        long bestLength = Length;

        for(long length = Length - reach; length <= Length + reach; length++)
        {
            int mismatches = 0;

            for(int i = 0; i < window && mismatches <= best; i++)
                if(this[length + i] != this[i]) mismatches++;

            if(mismatches > best ||
               mismatches == best && Math.Abs(length - Length) >= Math.Abs(bestLength - Length))
                continue;

            best       = mismatches;
            bestLength = length;
        }

        return best <= window / 64 ? (uint)bestLength : Length;
    }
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
        double[] intervals = revolution.ExtendedIntervals;

        return ToStream(Counts(intervals, cellTime, phaseGain, frequencyGain, range, longestRun), intervals, revolution,
                        cellTime);
    }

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

    /// <summary>
    ///     The cells of a revolution, index to index, from the cells each interval spans. The intervals may start before
    ///     the index, in the lead-in, and go on past the end, in the overrun: both indexes are placed by time, the cells
    ///     before the first are dropped, and those after the second are kept, past <see cref="CellStream.Length" />.
    /// </summary>
    /// <param name="counts">Cells per interval</param>
    /// <param name="timing">
    ///     Intervals the counts were decided on, from <see cref="Revolution.ExtendedOrigin" />, adding up to the times of
    ///     the transitions
    /// </param>
    /// <param name="revolution">Revolution</param>
    /// <param name="cellTime">Nominal cell time, in nanoseconds</param>
    /// <returns>Cells, one revolution from the index, and what was read after it</returns>
    public static CellStream ToStream(int[] counts, double[] timing, Revolution revolution, double cellTime)
    {
        int    n      = Math.Min(counts.Length, timing.Length);
        long[] cellAt = new long[n];
        double time   = revolution.ExtendedOrigin;
        long   cells  = 0;

        // Where an index falls, in cells: inside the interval that crosses it, in proportion to the time on each side;
        // past the last transition, at the average cell time
        double start = revolution.ExtendedFromTransition ? double.NaN : 0;
        double end   = double.NaN;

        for(int i = 0; i < n; i++)
        {
            double previous = time;
            long   before   = cells;

            time      += timing[i];
            cells     += counts[i];
            cellAt[i] =  cells - 1;

            if(double.IsNaN(start) && time >= 0)
                start = before + Math.Clamp(Math.Round((0 - previous) / timing[i] * counts[i] - 0.5), 0, counts[i] - 1);

            if(double.IsNaN(end) && time >= revolution.Duration)
            {
                end = before + Math.Clamp(Math.Round((revolution.Duration - previous) / timing[i] * counts[i] - 0.5),
                                          0,
                                          counts[i] - 1);
            }
        }

        if(double.IsNaN(start)) start = cells;

        if(double.IsNaN(end))
        {
            double rate = cells > 0 && time > revolution.ExtendedOrigin
                              ? (time - revolution.ExtendedOrigin) / (cells - 0.5)
                              : cellTime;

            end = cells + Math.Max(0, Math.Round((revolution.Duration - time) / rate - 0.5));
        }

        long skipped = (long)start;
        long length  = Math.Max(0, (long)end - skipped);
        long all     = Math.Max(length, cells - skipped);

        byte[] bits = new byte[(all + 7) / 8];

        for(int i = 0; i < n; i++)
        {
            long c = cellAt[i] - skipped;

            if(c < 0 || c >= all) continue;

            bits[c >> 3] |= (byte)(0x80 >> (int)(c & 7));
        }

        uint[] holes = new uint[revolution.SectorHoles.Length];

        for(int h = 0; h < holes.Length; h++)
            holes[h] = (uint)Math.Min(length - 1, Math.Round(revolution.SectorHoles[h] / revolution.Duration * length));

        return new CellStream
        {
            Bits            = bits,
            Length          = (uint)length,
            Available       = all,
            Skipped         = skipped,
            SectorHoles     = holes,
            AverageCellTime = length == 0 ? cellTime : revolution.Duration / length
        };
    }
}