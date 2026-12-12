// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : WriteSplices.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Flux decoding.
//
// --[ Description ] ----------------------------------------------------------
//
//     Finds where writes of a track ended over others.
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
using System.Linq;

namespace Aaru.Flux.Recovery;

/// <summary>A write splice: where one write of the track ended over another, the cell clock jumping</summary>
/// <param name="Cell">Cell of the bitstream where it is</param>
/// <param name="Step">How far the clock jumps there, as a share of a cell, the median of the revolutions</param>
public readonly record struct WriteSplice(long Cell, double Step);

/// <summary>
///     Finds the write splice of a track: where the write that formatted it started and ended, at its index. Where a
///     write ended over another, the cells after it are on a clock grid of their own: fitting the cell clock on the
///     transitions before a place, those after it fall a fraction of a cell off. A dropout or noise moves a transition,
///     not the grid. A splice is written once, so it is at the same place on every revolution. Only the index is looked
///     at: elsewhere, how the read channel shifts transitions by the patterns around them moves the grid as much on some
///     media, and a splice inside a field's data can only be the index's, as rewriting a sector starts and ends in gaps.
/// </summary>
public static class WriteSplices
{
    /// <summary>Transitions the clock is fitted on, on each side</summary>
    const int WINDOW = 64;

    /// <summary>Share of a cell the clock must jump by</summary>
    const double STEP = 0.35;

    /// <summary>Share of the track, on each side of the index, that is looked at</summary>
    const double NEAR_INDEX = 0.02;

    /// <summary>Cells apart the same splice may be on two revolutions</summary>
    const long SAME_PLACE = 24;

    /// <summary>Finds where the clock jumps on one revolution, near its index</summary>
    /// <param name="counts">Cells of each interval</param>
    /// <param name="timing">The intervals, in nanoseconds, adding up to the times of the transitions</param>
    /// <param name="skipped">Cells before the bitstream starts, those of the lead-in</param>
    /// <param name="length">Cells of the revolution</param>
    /// <returns>Cell of each jump in the bitstream, and its size as a share of a cell</returns>
    public static List<(long cell, double step)> Jumps(int[] counts, double[] timing, long skipped, long length)
    {
        int n = Math.Min(counts.Length, timing.Length);
        List<(long cell, double step)> jumps = [];

        if(n < WINDOW * 3) return jumps;

        // Cell and time of each transition
        double[] cells = new double[n];
        double[] times = new double[n];
        double   cell  = 0;
        double   time  = 0;

        for(int i = 0; i < n; i++)
        {
            cell     += counts[i];
            time     += timing[i];
            cells[i] =  cell;
            times[i] =  time;
        }

        double[] step = new double[n];

        long near = (long)(length * NEAR_INDEX);

        bool NearIndex(int i)
        {
            long at = (long)cells[i - 1] - skipped;

            return Math.Abs(at) <= near || Math.Abs(at - length) <= near;
        }

        for(int i = WINDOW; i + WINDOW <= n; i++)
        {
            if(!NearIndex(i)) continue;

            // The clock over the transitions before i, fitted on cells and times from transition i, to keep the sums
            // small enough to be exact
            double c0  = cells[i];
            double t0  = times[i];
            double sc  = 0;
            double st  = 0;
            double scc = 0;
            double sct = 0;

            for(int k = i - WINDOW; k < i; k++)
            {
                double x = cells[k] - c0;
                double y = times[k] - t0;
                sc  += x;
                st  += y;
                scc += x * x;
                sct += x * y;
            }

            double den = WINDOW * scc - sc * sc;

            if(den <= 0) continue;

            double period = (WINDOW * sct - sc * st) / den;
            double origin = (st - period * sc) / WINDOW;

            if(period <= 0) continue;

            // Where the transitions after it fall on that clock, as a share of a cell
            double after = 0;

            for(int k = i; k < i + WINDOW; k++) after += times[k] - t0 - origin - period * (cells[k] - c0);

            after /= WINDOW * period;

            step[i] = after - Math.Round(after);
        }

        // The places where the jump is largest, a window apart at least
        for(int i = WINDOW; i + WINDOW <= n; i++)
        {
            if(!NearIndex(i)) continue;

            double size = Math.Abs(step[i]);

            if(size < STEP) continue;

            bool largest = true;

            for(int j = Math.Max(WINDOW, i - WINDOW); j < Math.Min(n - WINDOW + 1, i + WINDOW) && largest; j++)
                if(Math.Abs(step[j]) > size || Math.Abs(step[j]) == size && j < i)
                    largest = false;

            if(!largest) continue;

            // Before the index, in the lead-in, or past it, in the overrun, it is the same place of the track
            long at = (long)cells[i - 1] - skipped;

            if(length > 0) at = (at % length + length) % length;

            jumps.Add((at, step[i]));
        }

        return jumps;
    }

    /// <summary>The splices of a track: the jumps at the same place on most revolutions</summary>
    /// <param name="revolutions">Jumps of each revolution</param>
    /// <param name="length">Cells of the track</param>
    /// <returns>Splices, in order from the index</returns>
    public static List<WriteSplice> Find(IReadOnlyList<List<(long cell, double step)>> revolutions, long length)
    {
        List<WriteSplice> splices = [];

        if(revolutions.Count == 0 || length <= 0) return splices;

        int needed = Math.Max(1, (int)Math.Ceiling(revolutions.Count * 2.0 / 3));

        // Right before the index is right before its start again: those places are taken as negative, to be near them
        List<(long cell, double step, int revolution)> all = revolutions
                                                            .SelectMany((jumps, r) => jumps.Select(j => (
                                                                cell: j.cell > length - SAME_PLACE
                                                                          ? j.cell - length
                                                                          : j.cell,
                                                                j.step, revolution: r)))
                                                            .OrderBy(static j => j.cell)
                                                            .ToList();

        bool[] used = new bool[all.Count];

        for(int i = 0; i < all.Count; i++)
        {
            if(used[i]) continue;

            List<int> group = [];

            for(int j = i; j < all.Count && all[j].cell - all[i].cell <= SAME_PLACE; j++)
                if(!used[j])
                    group.Add(j);

            if(group.Select(g => all[g].revolution).Distinct().Count() < needed) continue;

            foreach(int g in group) used[g] = true;

            long[]   cells = group.Select(g => all[g].cell).Order().ToArray();
            double[] steps = group.Select(g => Math.Abs(all[g].step)).Order().ToArray();

            long middle = cells[cells.Length / 2];

            splices.Add(new WriteSplice(middle < 0 ? middle + length : middle, steps[steps.Length / 2]));
        }

        return splices.OrderBy(static s => s.Cell).ToList();
    }

    /// <summary>The splice of the track: of those at its index, where the clock jumps most</summary>
    /// <param name="splices">Splices found</param>
    /// <returns>The splice, or <c>null</c> if there is none</returns>
    public static WriteSplice? OfTrack(IReadOnlyList<WriteSplice> splices) =>
        splices.Count == 0 ? null : splices.MaxBy(static s => s.Step);
}