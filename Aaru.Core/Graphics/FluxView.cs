// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FluxView.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Graphics.
//
// --[ Description ] ----------------------------------------------------------
//
//     Histogram and bands of a flux track, and the track as a whole, for the flux visualiser.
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
using System.Linq;
using Aaru.Flux;
using Aaru.Flux.Recovery;

namespace Aaru.Core.Graphics;

/// <summary>Histogram of the intervals of a set of revolutions</summary>
public sealed class FluxHistogram
{
    /// <summary>Width of a bin, in nanoseconds</summary>
    public const double BIN_WIDTH = 10;

    /// <summary>Longest interval counted, in nanoseconds; as in the analysis of the track</summary>
    public const double LONGEST = 20_000;

    /// <summary>Intervals of every bin, from 0</summary>
    public int[] Counts { get; private init; }

    /// <summary>Intervals counted</summary>
    public int Total { get; private init; }

    /// <summary>Intervals longer than the longest bin</summary>
    public int Overflow { get; private init; }

    /// <summary>Count of the fullest bin</summary>
    public int Maximum { get; private init; }

    /// <summary>
    ///     Interval that ends the range worth showing, in nanoseconds: it leaves out the empty tail but not the
    ///     long intervals that matter
    /// </summary>
    public double Limit { get; private init; }

    /// <summary>Builds the histogram of the intervals of some revolutions</summary>
    /// <remarks>
    ///     The first interval of a revolution runs from the index, not from a transition, and is left out
    /// </remarks>
    /// <param name="revolutions">Revolutions</param>
    /// <returns>The histogram</returns>
    public static FluxHistogram Build(IEnumerable<FluxRevolutionSeries> revolutions)
    {
        int[] counts   = new int[(int)(LONGEST / BIN_WIDTH)];
        int   total    = 0;
        int   overflow = 0;

        foreach(FluxRevolutionSeries revolution in revolutions)
        {
            for(int i = 1; i < revolution.Intervals.Length; i++)
            {
                int bin = (int)(revolution.Intervals[i] / BIN_WIDTH);

                if(bin < 0) continue;

                if(bin >= counts.Length)
                    overflow++;
                else
                {
                    counts[bin]++;
                    total++;
                }
            }
        }

        // Limit: past the bin where 99.9% of the intervals are, with some room, rounded to 500 ns
        int    last = counts.Length - 1;
        int    seen = 0;
        double top  = 1000;

        for(int b = 0; b < counts.Length; b++)
        {
            seen += counts[b];

            if(seen < total * 0.999) continue;

            last = b;

            break;
        }

        if(total > 0) top = Math.Max(top, Math.Ceiling((last + 1) * BIN_WIDTH * 1.15 / 500) * 500);

        return new FluxHistogram
        {
            Counts   = counts,
            Total    = total,
            Overflow = overflow,
            Maximum  = counts.Max(),
            Limit    = Math.Min(top, LONGEST)
        };
    }

    /// <summary>Bin that holds an interval, -1 if it is outside the histogram</summary>
    /// <param name="interval">Interval, in nanoseconds</param>
    public int BinOf(double interval)
    {
        int bin = (int)Math.Floor(interval / BIN_WIDTH);

        return bin < 0 || bin >= Counts.Length ? -1 : bin;
    }
}

/// <summary>Where a whole run of cells falls in the histogram, as the detected family expects it</summary>
/// <param name="Run">Cells in the run</param>
/// <param name="Position">Length of the run, in nanoseconds</param>
public readonly record struct FluxBandMark(int Run, double Position);

/// <summary>What the flux of a selection of revolutions says: its histogram, its statistics and its bands</summary>
/// <param name="Histogram">Histogram of the intervals</param>
/// <param name="Statistics">Peaks, cell time, family and fit found by the flux analysis</param>
/// <param name="Family">Family the bands are of: the detected one, or the best hypothesis if none was sure</param>
/// <param name="CellTime">Cell time of the bands, in nanoseconds</param>
/// <param name="Bands">Expected position of every run of cells of the family</param>
public sealed record FluxSelection(
    FluxHistogram  Histogram,
    FluxStatistics Statistics,
    EncodingFamily Family,
    double         CellTime,
    FluxBandMark[] Bands);

/// <summary>A flux track prepared for the visualiser: series, histogram and bands, whatever the renderer</summary>
public sealed class FluxTrackView
{
    readonly List<Revolution> _revolutions;

    FluxTrackView(List<Revolution> revolutions, ulong resolution)
    {
        _revolutions = revolutions;
        Resolution   = resolution;
        Revolutions  = revolutions.Select(static (r, i) => new FluxRevolutionSeries(i, r)).ToArray();
        Duration     = Revolutions.Length == 0 ? 0 : Revolutions.Max(static r => r.Duration);
    }

    /// <summary>Series of every revolution</summary>
    public FluxRevolutionSeries[] Revolutions { get; }

    /// <summary>Duration of a tick of the capture, in picoseconds</summary>
    public ulong Resolution { get; }

    /// <summary>Longest revolution, in nanoseconds</summary>
    public double Duration { get; }

    /// <summary>Builds the view of the revolutions of a capture</summary>
    /// <param name="revolutions">Revolutions, see <see cref="FluxTrack.Revolutions" /></param>
    /// <param name="resolution">Duration of a tick of the capture, in picoseconds</param>
    public static FluxTrackView Build(List<Revolution> revolutions, ulong resolution)
    {
        return new FluxTrackView(revolutions ?? [], resolution);
    }

    /// <summary>Series of the chosen revolutions</summary>
    /// <param name="revolution">Revolution to take, or -1 for all</param>
    public IEnumerable<FluxRevolutionSeries> Select(int revolution)
    {
        return revolution < 0 || revolution >= Revolutions.Length ? Revolutions : [Revolutions[revolution]];
    }

    /// <summary>Histogram, statistics and bands of the chosen revolutions</summary>
    /// <param name="revolution">Revolution to take, or -1 for all</param>
    public FluxSelection Analyze(int revolution)
    {
        List<Revolution> chosen = revolution < 0 || revolution >= _revolutions.Count
                                      ? _revolutions
                                      : [_revolutions[revolution]];

        FluxStatistics statistics = FluxAnalysis.Analyze(chosen);
        FluxHistogram  histogram  = FluxHistogram.Build(Select(revolution));

        // A weak family is still the best the histogram offers: show its bands, the user sees the fit beside them
        EncodingFamily family = statistics.Family;
        double         cell   = statistics.CellTime;

        if(family == EncodingFamily.Unknown && statistics.Hypotheses.Length > 0)
        {
            family = statistics.Hypotheses[0].Family;
            cell   = statistics.Hypotheses[0].CellTime;
        }

        return new FluxSelection(histogram, statistics, family, cell, Bands(family, cell));
    }

    /// <summary>Position of every run of cells of a family</summary>
    /// <param name="family">Family</param>
    /// <param name="cellTime">Cell time, in nanoseconds</param>
    public static FluxBandMark[] Bands(EncodingFamily family, double cellTime)
    {
        if(cellTime <= 0) return [];

        CellCode code = CellCode.All.FirstOrDefault(c => c.Family == family);

        return code is null ? [] : code.Classes.Select(run => new FluxBandMark(run, run * cellTime)).ToArray();
    }
}