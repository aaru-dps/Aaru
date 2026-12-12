// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FluxAnalysis.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Flux decoding.
//
// --[ Description ] ----------------------------------------------------------
//
//     Finds the cell time and encoding family of flux from the histogram of its intervals.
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

namespace Aaru.Flux;

/// <summary>Family of encodings, as told by the lengths of the intervals between transitions</summary>
public enum EncodingFamily
{
    /// <summary>No structure: unformatted, erased or noise</summary>
    None,
    /// <summary>Intervals of 1 and 2 cells: FM</summary>
    Fm,
    /// <summary>Intervals of 2, 3 and 4 cells: MFM and its variants</summary>
    Mfm,
    /// <summary>Intervals of 1, 2 and 3 cells: GCR</summary>
    Gcr,
    /// <summary>Structured, but none of the above</summary>
    Unknown
}

/// <summary>A peak of the histogram of intervals</summary>
public readonly record struct IntervalPeak(double Position, int Count);

/// <summary>What the histogram of a track's intervals says</summary>
public readonly record struct FluxStatistics(
    EncodingFamily Family,
    double         CellTime,
    double         BandFit,
    IntervalPeak[] Peaks,
    double         Rpm,
    int            TransitionsPerRevolution);

/// <summary>Finds the cell time and encoding family of flux from the histogram of its intervals</summary>
public static class FluxAnalysis
{
    /// <summary>Width of a histogram bin, in nanoseconds</summary>
    const double BIN = 10;
    /// <summary>Longest interval in the histogram, in nanoseconds</summary>
    const double LONGEST = 20_000;
    /// <summary>A peak has at least this share of the intervals</summary>
    const double MIN_PEAK_SHARE = 0.02;

    /// <summary>Analyzes the revolutions of a track</summary>
    /// <param name="revolutions">Revolutions</param>
    /// <returns>Statistics</returns>
    public static FluxStatistics Analyze(IReadOnlyList<Revolution> revolutions)
    {
        if(revolutions is null || revolutions.Count == 0) return new FluxStatistics(EncodingFamily.None, 0, 0, [], 0, 0);

        int[] histogram = new int[(int)(LONGEST / BIN)];
        int   total     = 0;

        foreach(Revolution revolution in revolutions)
        {
            foreach(double interval in revolution.Intervals.Skip(1))
            {
                int bin = (int)(interval / BIN);

                if(bin < 0 || bin >= histogram.Length) continue;

                histogram[bin]++;
                total++;
            }
        }

        double rpm = 60e9 / revolutions.Average(static r => r.Duration);
        int    tpr = (int)Math.Round(revolutions.Average(static r => r.Transitions.Length));

        IntervalPeak[] peaks = FindPeaks(histogram, total);

        (EncodingFamily family, double cell) = Classify(peaks);

        double fit = family is EncodingFamily.None or EncodingFamily.Unknown
                         ? 0
                         : BandFit(revolutions, cell, family);

        return new FluxStatistics(family, cell, fit, peaks, rpm, tpr);
    }

    /// <summary>Peaks of a histogram: local maxima over a small window holding enough of the intervals</summary>
    static IntervalPeak[] FindPeaks(int[] histogram, int total)
    {
        if(total == 0) return [];

        // Smooth over 5 bins (50 ns)
        double[] smooth = new double[histogram.Length];

        for(int i = 0; i < histogram.Length; i++)
        {
            int sum = 0;

            for(int j = Math.Max(0, i - 2); j <= Math.Min(histogram.Length - 1, i + 2); j++) sum += histogram[j];

            smooth[i] = sum;
        }

        List<IntervalPeak> peaks = [];

        for(int i = 1; i < smooth.Length - 1; i++)
        {
            if(smooth[i] < smooth[i - 1] || smooth[i] <= smooth[i + 1]) continue;

            // The intervals around the maximum, to the half height on each side
            double half = smooth[i] / 2;
            int    lo   = i;
            int    hi   = i;

            while(lo > 0                   && smooth[lo - 1] >= half) lo--;
            while(hi < smooth.Length - 1   && smooth[hi + 1] >= half) hi++;

            int    count    = 0;
            double weighted = 0;

            for(int j = lo; j <= hi; j++)
            {
                count    += histogram[j];
                weighted += histogram[j] * (j + 0.5) * BIN;
            }

            if(count < total * MIN_PEAK_SHARE || count == 0) continue;

            // A plateau gives one peak
            if(peaks.Count > 0 && Math.Abs(peaks[^1].Position - weighted / count) < 3 * BIN) continue;

            peaks.Add(new IntervalPeak(weighted / count, count));
        }

        return peaks.ToArray();
    }

    /// <summary>Tells the encoding family from the ratios of the peaks, and its cell time</summary>
    static (EncodingFamily family, double cell) Classify(IntervalPeak[] peaks)
    {
        if(peaks.Length == 0) return (EncodingFamily.None, 0);

        // The structure is in the strongest peaks
        IntervalPeak[] strong = peaks.OrderByDescending(static p => p.Count)
                                     .Take(4)
                                     .OrderBy(static p => p.Position)
                                     .ToArray();

        double first = strong[0].Position;

        if(strong.Length == 1) return (EncodingFamily.Unknown, first);

        double[] ratios = strong.Select(p => p.Position / first).ToArray();

        static bool Near(double value, double target) => Math.Abs(value - target) < 0.12 * target;

        bool HasRatio(double r) => ratios.Any(x => Near(x, r));

        // MFM: 2, 3 and 4 cells, 1 : 1.5 : 2
        if(HasRatio(1.5) && HasRatio(2) && ratios.All(r => Near(r, 1) || Near(r, 1.5) || Near(r, 2)))
            return (EncodingFamily.Mfm, first / 2);

        // GCR: 1, 2 and 3 cells
        if(HasRatio(2) && HasRatio(3) && ratios.All(r => Near(r, 1) || Near(r, 2) || Near(r, 3)))
            return (EncodingFamily.Gcr, first);

        // FM: 1 and 2 cells; also MFM tracks of one byte repeated (gaps, zeros), which have only 2 and 4 cells. The
        // decoders tell them apart.
        if(HasRatio(2) && ratios.All(r => Near(r, 1) || Near(r, 2))) return (EncodingFamily.Fm, first);

        return (EncodingFamily.Unknown, first);
    }

    /// <summary>Share of the intervals that are within a quarter cell of a whole number of cells</summary>
    static double BandFit(IReadOnlyList<Revolution> revolutions, double cell, EncodingFamily family)
    {
        int maxCells = family switch
                       {
                           EncodingFamily.Fm  => 2,
                           EncodingFamily.Mfm => 4,
                           EncodingFamily.Gcr => 3,
                           _                  => 8
                       };

        int fit   = 0;
        int total = 0;

        foreach(Revolution revolution in revolutions)
        {
            foreach(double interval in revolution.Intervals.Skip(1))
            {
                total++;
                double cells = interval / cell;
                double whole = Math.Round(cells);

                if(whole >= 1 && whole <= maxCells && Math.Abs(cells - whole) < 0.25) fit++;
            }
        }

        return total == 0 ? 0 : (double)fit / total;
    }
}