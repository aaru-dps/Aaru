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

/// <summary>An encoding family and cell time that explain the intervals of a track, and how well</summary>
public readonly record struct FamilyHypothesis(EncodingFamily Family, double CellTime, double Fit);

/// <summary>What the histogram of a track's intervals says</summary>
/// <param name="Family">Most likely encoding family</param>
/// <param name="CellTime">Its cell time, in nanoseconds</param>
/// <param name="BandFit">Share of the intervals within a fifth of a cell of a run of that family</param>
/// <param name="Peaks">Peaks of the histogram</param>
/// <param name="Rpm">Rotation speed</param>
/// <param name="TransitionsPerRevolution">Flux transitions per revolution</param>
/// <param name="Hypotheses">
///     Every family and cell time that explains most intervals, best first. Some look alike (an MFM track of zeros is FM
///     at twice the cell time): the decoders tell which is right.
/// </param>
public readonly record struct FluxStatistics(
    EncodingFamily     Family,
    double             CellTime,
    double             BandFit,
    IntervalPeak[]     Peaks,
    double             Rpm,
    int                TransitionsPerRevolution,
    FamilyHypothesis[] Hypotheses);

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
        if(revolutions is null || revolutions.Count == 0)
            return new FluxStatistics(EncodingFamily.None, 0, 0, [], 0, 0, []);

        int[]        histogram = new int[(int)(LONGEST / BIN)];
        List<double> intervals = [];

        foreach(Revolution revolution in revolutions)
        {
            foreach(double interval in revolution.Intervals.Skip(1))
            {
                int bin = (int)(interval / BIN);

                if(bin < 0 || bin >= histogram.Length) continue;

                histogram[bin]++;
                intervals.Add(interval);
            }
        }

        double rpm = 60e9 / revolutions.Average(static r => r.Duration);
        int    tpr = (int)Math.Round(revolutions.Average(static r => r.Transitions.Length));

        IntervalPeak[]     peaks      = FindPeaks(histogram, intervals.Count);
        FamilyHypothesis[] hypotheses = Hypotheses(peaks, histogram, intervals.Count);

        if(hypotheses.Length == 0)
            return new FluxStatistics(peaks.Length == 0 ? EncodingFamily.None : EncodingFamily.Unknown,
                                      peaks.Length == 0 ? 0 : peaks[0].Position,
                                      0,
                                      peaks,
                                      rpm,
                                      tpr,
                                      []);

        FamilyHypothesis best = hypotheses[0];

        // A weak hypothesis is still worth a decoder's try, but the track's family is not known by it
        return best.Fit >= STRONG_FIT
                   ? new FluxStatistics(best.Family, best.CellTime, best.Fit, peaks, rpm, tpr, hypotheses)
                   : new FluxStatistics(EncodingFamily.Unknown, best.CellTime, best.Fit, peaks, rpm, tpr, hypotheses);
    }

    /// <summary>
    ///     Peaks of the histogram: bins that are the highest within 15% of their position and hold a fair share of the
    ///     intervals. Each peak counts the intervals within 12% of it.
    /// </summary>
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

        double             tallest = smooth.Max();
        List<IntervalPeak> peaks   = [];

        for(int i = 1; i < smooth.Length; i++)
        {
            if(smooth[i] < tallest * 0.03) continue;

            int  reach   = Math.Max(3, (int)(i * 0.15));
            bool highest = true;

            for(int j = Math.Max(0, i - reach); j <= Math.Min(smooth.Length - 1, i + reach) && highest; j++)
                if(smooth[j] > smooth[i] || smooth[j] == smooth[i] && j < i)
                    highest = false;

            if(!highest) continue;

            int    lo       = Math.Max(0, (int)(i * 0.88));
            int    hi       = Math.Min(histogram.Length - 1, (int)Math.Ceiling(i * 1.12));
            int    count    = 0;
            double weighted = 0;

            for(int j = lo; j <= hi; j++)
            {
                count    += histogram[j];
                weighted += histogram[j] * (j + 0.5) * BIN;
            }

            if(count < total * MIN_PEAK_SHARE || count == 0) continue;

            peaks.Add(new IntervalPeak(weighted / count, count));
        }

        return peaks.ToArray();
    }

    /// <summary>Runs of each family, in cells</summary>
    static readonly (EncodingFamily family, int[] runs)[] _families =
    [
        (EncodingFamily.Fm, [1, 2]), (EncodingFamily.Mfm, [2, 3, 4]), (EncodingFamily.Gcr, [1, 2, 3])
    ];

    /// <summary>Within this share of a cell of a whole run, an interval fits it: peak shift on damaged or dense media
    /// moves long runs a quarter of a cell and more</summary>
    const double TOLERANCE = 0.3;

    /// <summary>A family that explains this share of the intervals is the track's, unless the decoders say otherwise</summary>
    const double STRONG_FIT = 0.6;

    /// <summary>
    ///     Every family and cell time that explains at least 60% of the intervals, or if none does, every one that
    ///     explains some: the cell times tried are each peak divided by each run of the family, refined to the intervals
    ///     that fit them. Detection proposes; the decoders tell which is right.
    /// </summary>
    static FamilyHypothesis[] Hypotheses(IntervalPeak[] peaks, int[] histogram, int total)
    {
        FamilyHypothesis[] strong = Hypotheses(peaks, histogram, total, STRONG_FIT);

        return strong.Length > 0 ? strong : Hypotheses(peaks, histogram, total, 0.2);
    }

    static FamilyHypothesis[] Hypotheses(IntervalPeak[] peaks, int[] histogram, int total, double minimumFit)
    {
        List<FamilyHypothesis> found = [];

        if(total == 0) return [];

        foreach((EncodingFamily family, int[] runs) in _families)
        {
            foreach(IntervalPeak peak in peaks)
            {
                foreach(int run in runs)
                {
                    double cell = Refine(peak.Position / run, runs, histogram);
                    double fit  = Fit(cell, runs, histogram, total);

                    // Enough of the family's runs must be there: a track of few patterns (zeros, gaps) lacks some, and
                    // which family it is the decoders tell. The weak pass needs one.
                    int present = runs.Count(r => Share(cell * r, histogram, total) > 0.005);

                    if(fit < minimumFit || present < (minimumFit >= STRONG_FIT ? Math.Min(2, runs.Length) : 1))
                        continue;

                    if(found.Any(h => h.Family == family && Math.Abs(h.CellTime - cell) < cell * 0.05)) continue;

                    found.Add(new FamilyHypothesis(family, cell, fit));
                }
            }
        }

        return found.OrderByDescending(static h => h.Fit).ToArray();
    }

    /// <summary>Cell time that best fits the intervals near whole runs of a family, from a first guess</summary>
    static double Refine(double cell, int[] runs, int[] histogram)
    {
        for(int round = 0; round < 3; round++)
        {
            double cells = 0;
            double time  = 0;

            for(int b = 0; b < histogram.Length; b++)
            {
                if(histogram[b] == 0) continue;

                double interval = (b + 0.5) * BIN;
                double units    = interval / cell;
                int    run      = (int)Math.Round(units);

                if(Array.IndexOf(runs, run) < 0 || Math.Abs(units - run) > TOLERANCE) continue;

                cells += histogram[b] * run;
                time  += histogram[b] * interval;
            }

            if(cells == 0) break;

            cell = time / cells;
        }

        return cell;
    }

    /// <summary>Share of the intervals within the tolerance of a run of the family</summary>
    static double Fit(double cell, int[] runs, int[] histogram, int total)
    {
        if(cell <= 0) return 0;

        int fit = 0;

        for(int b = 0; b < histogram.Length; b++)
        {
            double units = (b + 0.5) * BIN / cell;
            int    run   = (int)Math.Round(units);

            if(Array.IndexOf(runs, run) >= 0 && Math.Abs(units - run) < TOLERANCE) fit += histogram[b];
        }

        return (double)fit / total;
    }

    /// <summary>Share of the intervals within 12% of a length</summary>
    static double Share(double length, int[] histogram, int total)
    {
        int lo    = Math.Max(0, (int)(length * 0.88 / BIN));
        int hi    = Math.Min(histogram.Length - 1, (int)(length * 1.12 / BIN));
        int count = 0;

        for(int b = lo; b <= hi; b++) count += histogram[b];

        return (double)count / total;
    }
}