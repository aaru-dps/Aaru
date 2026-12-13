// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : SignalDetector.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Flux decoding.
//
// --[ Description ] ----------------------------------------------------------
//
//     Tells recorded data from noise on a track, whatever its encoding.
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
using Aaru.Flux.Recovery;

namespace Aaru.Flux;

/// <summary>What a track holds, as far as the flux alone tells</summary>
public enum TrackContent
{
    /// <summary>No recorded data: every test says the flux is noise, or there is no flux</summary>
    NoRecordedData,
    /// <summary>Recorded data: written by a clock, or the same on every revolution</summary>
    Recorded,
    /// <summary>
    ///     Between the two: some clock or some repetition, but not enough to tell. Damaged recordings and surface defects
    ///     of blank media both land here; it is kept as if recorded, and said to be unclear.
    /// </summary>
    Unclear
}

/// <summary>What the tests of <see cref="SignalDetector" /> found</summary>
/// <param name="Content">Verdict</param>
/// <param name="CellTime">Cell time at which the flux is most coherent, in nanoseconds; 0 if it is not</param>
/// <param name="Coherence">Phase coherence of the intervals at that cell time, 0 to 1, over the whole track</param>
/// <param name="CoherentShare">Share of windows along the track whose coherence noise could not reach</param>
/// <param name="Repeatability">
///     Share of the track found again on the next revolution, 0 to 1; NaN with one revolution
/// </param>
/// <param name="Violations">Share of runs outside the code of the family, NaN if the family is not known</param>
/// <param name="Transitions">Flux transitions per revolution</param>
public readonly record struct SignalReport(
    TrackContent Content,
    double       CellTime,
    double       Coherence,
    double       CoherentShare,
    double       Repeatability,
    double       Violations,
    int          Transitions)
{
    /// <summary>
    ///     Whether the flux was written by a clock found at <see cref="CellTime" />: only then can its cells be told
    ///     without knowing the encoding
    /// </summary>
    public bool Clocked => CellTime > 0 && Coherence >= SignalDetector.CLOCKED;
}

/// <summary>
///     Tells recorded data from noise. Data is written by a clock: every interval between transitions is close to a
///     whole number of cells. The phase of each interval at the cell time, 2 pi dt / T, is then the same for all of
///     them, and the length of their mean, R, is near 1; for noise the phases are spread and R is near 1/sqrt(N). This is
///     the Fourier component of the intervals at the cell frequency. Intervals, not absolute times, so the drift of the
///     spindle does not blur it. A second test needs no clock at all: recorded data is the same on every revolution,
///     noise is not.
/// </summary>
/// <remarks>
///     "No recorded data" is said only when every test fails: a track that is unclear is recorded, its bitstream kept.
///     Plan R13.
/// </remarks>
public static class SignalDetector
{
    /// <summary>Transitions per window along the track</summary>
    const int WINDOW = 256;

    /// <summary>Chance that noise reaches the coherence of a window, below which the window is coherent</summary>
    const double FALSE_ALARM = 1e-9;

    /// <summary>Coherence above which the flux was written by a clock; noise of unformatted media reaches 0.55</summary>
    public const double CLOCKED = 0.65;

    /// <summary>Intervals in a window matched between revolutions</summary>
    const int MATCH_LENGTH = 48;

    /// <summary>Windows matched between revolutions</summary>
    const int MATCH_WINDOWS = 150;

    /// <summary>Cell times tried</summary>
    const int STEPS = 400;

    /// <summary>Examines the revolutions of a track</summary>
    /// <param name="revolutions">Revolutions</param>
    /// <param name="code">Code of the family, to count violations; <c>null</c> if not known</param>
    /// <param name="fieldsFound">
    ///     Marks or fields a decoder found on the track. Noise does not write sync marks: any of them means the track is
    ///     recorded, however poor its flux looks
    /// </param>
    /// <returns>Report</returns>
    public static SignalReport Examine(IReadOnlyList<Revolution> revolutions, CellCode code = null, int fieldsFound = 0)
    {
        if(revolutions is null || revolutions.Count == 0 ||
           revolutions.All(static r => r.Transitions.Length < 16))
            return new SignalReport(TrackContent.NoRecordedData, 0, 0, 0, double.NaN, double.NaN, 0);

        int transitions = (int)Math.Round(revolutions.Average(static r => r.Transitions.Length));

        double[] intervals = revolutions[0].Intervals.Skip(1).ToArray();

        (double cell, double coherence) = BestCellTime(intervals);

        // Coherence noise cannot reach in a window, for the number of cell times tried
        double threshold = Math.Sqrt(Math.Log(STEPS / FALSE_ALARM) / WINDOW);
        int    windows   = 0;
        int    coherent  = 0;

        if(cell > 0)
        {
            for(int start = 0; start + WINDOW <= intervals.Length; start += WINDOW)
            {
                windows++;

                if(Coherence(intervals.AsSpan(start, WINDOW), cell) >= threshold) coherent++;
            }
        }

        double share = windows == 0 ? 0 : (double)coherent / windows;

        double repeatability = revolutions.Count > 1 ? Repeatability(revolutions[0], revolutions[1]) : double.NaN;

        double violations = double.NaN;

        if(code != null && cell > 0)
        {
            int[] counts = Pll.Counts(revolutions[0].Intervals, cell);
            violations = (double)counts.Count(c => Array.IndexOf(code.Classes, c) < 0) / counts.Length;
        }

        // Measured on real media (corpus tracks 82 and 83, a blank disk, failing disks). Recorded data has a coherence
        // over 0.8 and is found again on the next revolution almost everywhere; damaged recordings are found again in
        // part. The noise of unformatted media reaches a coherence of 0.55, as the read channel spaces its pulses evenly,
        // but is never found again. Recorded if any test says so; no recorded data only if all say it is not; unclear in
        // between.
        bool hasRepeat = !double.IsNaN(repeatability);
        bool clocked   = coherence >= CLOCKED;
        bool repeats   = hasRepeat && repeatability >= 0.15;
        bool noise     = !clocked && fieldsFound == 0 && (!hasRepeat || repeatability <= 0.02);

        TrackContent content = clocked || repeats || fieldsFound > 0 ? TrackContent.Recorded
                               : noise                               ? TrackContent.NoRecordedData
                                                                     : TrackContent.Unclear;

        return new SignalReport(content, cell, coherence, share, repeatability, violations, transitions);
    }

    /// <summary>A report once a decoder has looked at the track: any mark it found makes the track recorded</summary>
    /// <param name="report">Report of <see cref="Examine" /></param>
    /// <param name="fieldsFound">Marks or fields the decoder found</param>
    /// <returns>Report</returns>
    public static SignalReport WithFields(SignalReport report, int fieldsFound) =>
        fieldsFound > 0 && report.Content != TrackContent.Recorded
            ? report with { Content = TrackContent.Recorded }
            : report;

    /// <summary>Length of the mean phase of the intervals at a cell time</summary>
    public static double Coherence(ReadOnlySpan<double> intervals, double cell)
    {
        double re = 0;
        double im = 0;

        foreach(double interval in intervals)
        {
            double phase = 2 * Math.PI * interval / cell;
            re += Math.Cos(phase);
            im += Math.Sin(phase);
        }

        return intervals.Length == 0 ? 0 : Math.Sqrt(re * re + im * im) / intervals.Length;
    }

    /// <summary>
    ///     The cell time at which the intervals are most coherent. Coherent at T means coherent at T/2, T/3… too, so of
    ///     the cell times close to the best the longest is taken: the fundamental. Cell times are tried from a quarter of
    ///     the shortest common interval up to two thirds of the median one or a little past the shortest one, as at much
    ///     longer ones any set of intervals looks coherent.
    /// </summary>
    static (double cell, double coherence) BestCellTime(double[] intervals)
    {
        if(intervals.Length < 16) return (0, 0);

        double[] sorted   = intervals.Order().ToArray();
        double   shortest = sorted[(int)(sorted.Length * 0.02)];
        double   median   = sorted[sorted.Length / 2];
        double   from     = Math.Max(50, shortest / 4);
        // FM and GCR have intervals of one cell: their cell time is the shortest interval, and must be in the scan
        double   to       = Math.Max(median / 1.5, shortest * 1.25);

        if(to <= from) return (0, 0);

        // A sample keeps the scan fast; the windows use every interval. In 64 bits: an ED track turning slowly, read
        // for several revolutions, has more intervals than i × length fits in 32
        double[] sample = intervals.Length > 8192
                              ? Enumerable.Range(0, 8192)
                                          .Select(i => intervals[(int)((long)i * intervals.Length / 8192)])
                                          .ToArray()
                              : intervals;

        double ratio = Math.Pow(to / from, 1.0 / (STEPS - 1));
        double[] cells = new double[STEPS];
        double[] values = new double[STEPS];

        for(int s = 0; s < STEPS; s++)
        {
            cells[s]  = from * Math.Pow(ratio, s);
            values[s] = Coherence(sample, cells[s]);
        }

        double best = values.Max();

        // The fundamental: of the peaks of coherence almost as high as the best, the one at the longest cell time
        int chosen = Array.IndexOf(values, best);

        for(int s = 1; s < STEPS - 1; s++)
            if(values[s] >= values[s - 1] && values[s] >= values[s + 1] && values[s] >= best * 0.9)
                chosen = s;

        // Refine around it
        double cell  = cells[chosen];
        double value = values[chosen];

        double around = cell;

        for(double c = around * 0.94; c <= around * 1.06; c += around * 0.001)
        {
            double v = Coherence(sample, c);

            if(v <= value) continue;

            value = v;
            cell  = c;
        }

        // Coherence tells the flux is clocked, but changes little with the cell time when runs are short: the cell time
        // itself is the least-squares fit of the intervals to whole runs of it
        for(int round = 0; round < 3; round++)
        {
            double sumRuns = 0;
            double sumBoth = 0;

            foreach(double interval in sample)
            {
                double run = Math.Round(interval / cell);

                if(run < 1 || Math.Abs(interval / cell - run) > 0.3) continue;

                sumRuns += run * run;
                sumBoth += run * interval;
            }

            if(sumRuns > 0) cell = sumBoth / sumRuns;
        }

        return (cell, Coherence(intervals, cell));
    }

    /// <summary>
    ///     Share of the first revolution found again in the second. The first is cut in windows of
    ///     <see cref="MATCH_LENGTH" /> intervals; a window is found again if, near the same place in the second revolution
    ///     (within 2.5%, for the index is not where the data starts and speed changes), there is a run of intervals that
    ///     agrees with it within 12% for 90% of them. Not looser: the grain of blank media reads the same on every
    ///     revolution within 30%, and would pass. Intervals, not times, so the drift of the spindle does not matter, and
    ///     no clock is needed. Flux that looks alike everywhere (evenly spaced noise, long gaps) is found anywhere, so each
    ///     window is also looked for half a revolution away, and only what is found where it should be and not there
    ///     counts.
    /// </summary>
    static double Repeatability(Revolution first, Revolution second)
    {
        double[] a = first.Intervals.Skip(1).ToArray();
        double[] b = second.Intervals.Skip(1).ToArray();

        if(a.Length < MATCH_LENGTH * 4 || b.Length < MATCH_LENGTH * 4) return double.NaN;

        int    step    = Math.Max(MATCH_LENGTH, a.Length / MATCH_WINDOWS);
        int    reach   = b.Length / 40;
        int    tried   = 0;
        int    matched = 0;
        int    chance  = 0;

        for(int start = 0; start + MATCH_LENGTH <= a.Length; start += step)
        {
            tried++;

            int centre = (int)((long)start * b.Length / a.Length);

            if(Found(a, start, b, centre, reach)) matched++;

            // The control: half a revolution away nothing should be found, unless the flux looks alike everywhere
            if(Found(a, start, b, (centre + b.Length / 2) % b.Length, reach)) chance++;
        }

        if(tried == 0) return double.NaN;

        return tried == chance ? 0 : Math.Max(0, (double)(matched - chance) / (tried - chance));
    }

    /// <summary>Whether a window of the first revolution is found in the second near a place</summary>
    static bool Found(double[] a, int start, double[] b, int centre, int reach)
    {
        int needed = (int)Math.Ceiling(MATCH_LENGTH * 0.9);
        int from   = Math.Max(0, centre - reach);
        int to     = Math.Min(b.Length - MATCH_LENGTH, centre + reach);

        for(int offset = from; offset <= to; offset++)
        {
            int agree = 0;

            for(int k = 0; k < MATCH_LENGTH; k++)
            {
                if(Math.Abs(b[offset + k] - a[start + k]) < a[start + k] * 0.12)
                    agree++;
                else if(k - agree >= MATCH_LENGTH - needed) break;
            }

            if(agree >= needed) return true;
        }

        return false;
    }
}