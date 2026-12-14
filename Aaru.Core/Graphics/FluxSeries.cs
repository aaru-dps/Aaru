// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FluxSeries.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Graphics.
//
// --[ Description ] ----------------------------------------------------------
//
//     Per-revolution series of a flux track, for the flux visualiser: intervals against time and polar rings.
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
using Aaru.Flux;

namespace Aaru.Core.Graphics;

/// <summary>Measure the radius of the polar view shows</summary>
public enum FluxPolarMeasure
{
    /// <summary>Mean length of the intervals, in nanoseconds</summary>
    Interval,
    /// <summary>Flux transitions per microsecond</summary>
    Density
}

/// <summary>Shortest and longest interval whose transition falls in a span of time</summary>
/// <param name="Minimum">Shortest interval, in nanoseconds</param>
/// <param name="Maximum">Longest interval, in nanoseconds</param>
/// <param name="Count">Number of intervals, 0 if the span is empty</param>
public readonly record struct FluxColumn(double Minimum, double Maximum, int Count);

/// <summary>The transitions of one revolution as intervals against time, ready to draw</summary>
public sealed class FluxRevolutionSeries
{
    /// <summary>Creates the series of a revolution</summary>
    /// <param name="index">Position of the revolution in the capture, 0-based</param>
    /// <param name="revolution">Revolution</param>
    public FluxRevolutionSeries(int index, Revolution revolution)
    {
        Index       = index;
        Duration    = revolution.Duration;
        Times       = revolution.Transitions;
        Intervals   = revolution.Intervals;
        SectorHoles = revolution.SectorHoles;
    }

    /// <summary>Position of the revolution in the capture, 0-based</summary>
    public int Index { get; }

    /// <summary>Time from the index pulse that starts the revolution to the one that ends it, in nanoseconds</summary>
    public double Duration { get; }

    /// <summary>Times of the transitions from the index, in nanoseconds</summary>
    public double[] Times { get; }

    /// <summary>Interval that ends at each transition, in nanoseconds; the first is from the index</summary>
    public double[] Intervals { get; }

    /// <summary>Times of the sector holes inside the revolution, in nanoseconds</summary>
    public double[] SectorHoles { get; }

    /// <summary>Index of the first transition at or after a time, <c>Times.Length</c> if none</summary>
    /// <param name="time">Time, in nanoseconds</param>
    public int LowerBound(double time)
    {
        int low = 0, high = Times.Length;

        while(low < high)
        {
            int middle = low + (high - low) / 2;

            if(Times[middle] < time)
                low = middle + 1;
            else
                high = middle;
        }

        return low;
    }

    /// <summary>Index of the transition nearest to a time, -1 if the revolution has none</summary>
    /// <param name="time">Time, in nanoseconds</param>
    public int Nearest(double time)
    {
        if(Times.Length == 0) return -1;

        int next = LowerBound(time);

        if(next == 0) return 0;

        if(next == Times.Length) return Times.Length - 1;

        return time - Times[next - 1] <= Times[next] - time ? next - 1 : next;
    }

    /// <summary>
    ///     Reduces the intervals of a span of time to the shortest and longest of each of a number of columns
    /// </summary>
    /// <remarks>
    ///     Drawing every column as the span between its extremes shows outliers however far out the view is zoomed
    /// </remarks>
    /// <param name="start">Start of the span, in nanoseconds</param>
    /// <param name="end">End of the span, in nanoseconds</param>
    /// <param name="columns">Number of columns, typically the pixels across</param>
    /// <returns>The columns</returns>
    public FluxColumn[] Columns(double start, double end, int columns)
    {
        if(columns <= 0) return [];

        FluxColumn[] result = new FluxColumn[columns];
        double[]     min    = new double[columns];
        double[]     max    = new double[columns];
        int[]        count  = new int[columns];

        Array.Fill(min, double.MaxValue);

        if(end > start)
        {
            double scale = columns / (end - start);

            for(int i = LowerBound(start); i < Times.Length && Times[i] < end; i++)
            {
                int column = Math.Min(columns - 1, (int)((Times[i] - start) * scale));

                count[column]++;
                min[column] = Math.Min(min[column], Intervals[i]);
                max[column] = Math.Max(max[column], Intervals[i]);
            }
        }

        for(int c = 0; c < columns; c++)
            result[c] = count[c] == 0 ? new FluxColumn(0, 0, 0) : new FluxColumn(min[c], max[c], count[c]);

        return result;
    }

    /// <summary>The revolution as a ring: one value for each angular sector, from the index clockwise</summary>
    /// <param name="sectors">Number of angular sectors</param>
    /// <param name="measure">Measure of every sector</param>
    /// <returns>Values, NaN for a sector that holds no transition when the measure is the interval</returns>
    public double[] Ring(int sectors, FluxPolarMeasure measure)
    {
        double[] values = new double[Math.Max(0, sectors)];

        if(values.Length == 0) return values;

        double[] sum   = new double[sectors];
        int[]    count = new int[sectors];

        if(Duration > 0)
        {
            for(int i = 0; i < Times.Length; i++)
            {
                if(Times[i] < 0 || Times[i] >= Duration) continue;

                int sector = Math.Min(sectors - 1, (int)(Times[i] / Duration * sectors));

                count[sector]++;
                sum[sector] += Intervals[i];
            }
        }

        // Transitions per microsecond: the sector lasts Duration / sectors nanoseconds
        double microseconds = Duration / sectors / 1000;

        for(int s = 0; s < sectors; s++)
        {
            values[s] = measure == FluxPolarMeasure.Interval
                            ? count[s] == 0 ? double.NaN : sum[s] / count[s]
                            : microseconds > 0 ? count[s] / microseconds : 0;
        }

        return values;
    }

    /// <summary>Upper end of the radial scale that fits the rings, ignoring the few extreme values</summary>
    /// <param name="rings">Rings, from <see cref="Ring" /></param>
    /// <returns>The 99th percentile of the finite values, 1 if there are none</returns>
    public static double RingScale(IEnumerable<double[]> rings)
    {
        List<double> all = [];

        foreach(double[] ring in rings)
        {
            foreach(double value in ring)
                if(!double.IsNaN(value) && !double.IsInfinity(value))
                    all.Add(value);
        }

        if(all.Count == 0) return 1;

        all.Sort();

        double high = all[Math.Min(all.Count - 1, (int)(all.Count * 0.99))];

        return high > 0 ? high : 1;
    }
}