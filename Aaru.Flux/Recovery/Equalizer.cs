// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Equalizer.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Flux decoding.
//
// --[ Description ] ----------------------------------------------------------
//
//     Learns and removes the peak shift of a revolution.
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

/// <summary>
///     Peak shift moves a transition by an amount that depends on its neighbours: the read head sees the fields of the
///     transitions around it. The equalizer learns, for each context of three intervals (the one before, this one, the
///     one after), how far intervals of that context are from their nominal length, and divides it out. The table is
///     learned from the revolution itself, so it fits that drive, that disk and that track.
/// </summary>
/// <remarks>Measured on real disks it explains 44 to 92% of the timing error (recovery design §1.1).</remarks>
public static class Equalizer
{
    /// <summary>Intervals further than this share from their nominal length are left out of the learning</summary>
    const double OUTLIER = 0.3;
    /// <summary>A context needs this many intervals to be learned</summary>
    const int MIN_SAMPLES = 20;

    /// <summary>Equalizes a revolution</summary>
    /// <param name="intervals">Intervals of the revolution, in nanoseconds</param>
    /// <param name="cellTime">Nominal cell time, in nanoseconds</param>
    /// <param name="code">Code of the encoding</param>
    /// <param name="iterations">Rounds of learning, each with the cells the previous round recovers</param>
    /// <returns>Equalized intervals, and the cells the PLL recovers from them</returns>
    public static (double[] intervals, int[] counts) Equalize(double[] intervals, double cellTime, CellCode code,
                                                             int iterations = 2)
    {
        double[] current = (double[])intervals.Clone();
        int[]    counts  = Pll.Counts(current, cellTime);
        int      n       = code.Classes.Length;

        for(int round = 0; round < iterations; round++)
        {
            int[]    keys   = Keys(counts, code);
            double[] shifts = new double[n * n * n];

            for(int c = 0; c < shifts.Length; c++)
            {
                List<double> samples = [];

                for(int i = 1; i < intervals.Length; i++)
                {
                    if(keys[i] != c) continue;

                    double relative = intervals[i] / (counts[i] * cellTime) - 1;

                    if(Math.Abs(relative) < OUTLIER) samples.Add(relative);
                }

                if(samples.Count > MIN_SAMPLES) shifts[c] = Median(samples);
            }

            for(int i = 1; i < intervals.Length; i++) current[i] = intervals[i] / (1 + shifts[keys[i]]);

            counts = Pll.Counts(current, cellTime);
        }

        return (current, counts);
    }

    /// <summary>Context of each interval: the classes of the one before, itself and the one after</summary>
    static int[] Keys(int[] counts, CellCode code)
    {
        int   n    = code.Classes.Length;
        int[] keys = new int[counts.Length];

        for(int i = 0; i < counts.Length; i++)
        {
            int previous = i > 0 ? code.ClassOf(counts[i - 1]) : n / 2;
            int next     = i < counts.Length - 1 ? code.ClassOf(counts[i + 1]) : n / 2;

            keys[i] = (previous * n + code.ClassOf(counts[i])) * n + next;
        }

        return keys;
    }

    static double Median(List<double> values)
    {
        double[] sorted = values.ToArray();
        Array.Sort(sorted);

        int mid = sorted.Length / 2;

        return sorted.Length % 2 == 1 ? sorted[mid] : (sorted[mid - 1] + sorted[mid]) / 2;
    }
}