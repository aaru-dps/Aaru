// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FluxTrack.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Flux decoding.
//
// --[ Description ] ----------------------------------------------------------
//
//     Splits a flux capture in revolutions between index pulses.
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

/// <summary>One revolution of a flux capture, from one index pulse to the next</summary>
public sealed class Revolution
{
    /// <summary>Times of the flux transitions, in nanoseconds from the index pulse that starts the revolution</summary>
    public double[] Transitions { get; init; }

    /// <summary>Time from the index pulse that starts the revolution to the one that ends it, in nanoseconds</summary>
    public double Duration { get; init; }

    /// <summary>Times of the other index pulses inside the revolution, the sector holes of hard-sectored media</summary>
    public double[] SectorHoles { get; init; } = [];
    /// <summary>
    ///     If the capture missed the index pulse that starts or ends the revolution, so its place is estimated from the
    ///     pulses around it: the revolution's start and length are approximate
    /// </summary>
    public bool IndexEstimated { get; init; }

    /// <summary>
    ///     Times of the transitions after the index pulse that ends the revolution, up to one more revolution, as the
    ///     capture went on: a field written across the index is read from them, not by joining the revolution's end to
    ///     its own start, which a track that is not a whole number of cells long would misalign
    /// </summary>
    public double[] Overrun { get; init; } = [];

    /// <summary>
    ///     Times of the transitions before the index pulse that starts the revolution, negative, as the capture held them:
    ///     a decoder started there is locked by the index, and the revolution's first cells are as good as the rest
    /// </summary>
    public double[] LeadIn { get; init; } = [];

    /// <summary>
    ///     Time the intervals of <see cref="ExtendedIntervals" /> start from: the first transition of
    ///     <see cref="LeadIn" />, or the index if there is no lead-in
    /// </summary>
    public double ExtendedOrigin => LeadIn.Length >= 2 ? LeadIn[0] : 0;

    /// <summary>
    ///     Whether <see cref="ExtendedIntervals" /> start at a transition, the first of the lead-in, rather than at the
    ///     index
    /// </summary>
    public bool ExtendedFromTransition => LeadIn.Length >= 2;

    /// <summary>
    ///     Intervals between consecutive transitions of the lead-in, the revolution and its overrun, from
    ///     <see cref="ExtendedOrigin" />
    /// </summary>
    public double[] ExtendedIntervals
    {
        get
        {
            int      lead      = ExtendedFromTransition ? LeadIn.Length - 1 : 0;
            double[] intervals = new double[lead + Transitions.Length + Overrun.Length];
            double   last      = ExtendedOrigin;

            for(int i = 0; i < intervals.Length; i++)
            {
                int    j = i - lead;
                double t = j < 0                  ? LeadIn[i + 1]
                         : j < Transitions.Length ? Transitions[j]
                                                  : Overrun[j - Transitions.Length];
                intervals[i] = t - last;
                last         = t;
            }

            return intervals;
        }
    }

    /// <summary>Intervals between consecutive transitions, in nanoseconds; the first is from the index pulse</summary>
    public double[] Intervals
    {
        get
        {
            double[] intervals = new double[Transitions.Length];
            double   last      = 0;

            for(int i = 0; i < Transitions.Length; i++)
            {
                intervals[i] = Transitions[i] - last;
                last         = Transitions[i];
            }

            return intervals;
        }
    }
}

/// <summary>Splits a flux capture in revolutions</summary>
public static class FluxTrack
{
    /// <summary>
    ///     Most a gap between index pulses can be from a whole number of revolutions, as a fraction of that number, to
    ///     be taken as revolutions whose pulses were missed
    /// </summary>
    const double MISSING_PULSE_TOLERANCE = 0.02;

    /// <summary>Gets the whole revolutions of a capture: the flux between consecutive index pulses</summary>
    /// <param name="dataResolution">Duration of a tick of the flux stream, in picoseconds</param>
    /// <param name="dataTicks">Flux stream: ticks between consecutive transitions, the first from the capture start</param>
    /// <param name="indexResolution">Duration of a tick of the index stream, in picoseconds</param>
    /// <param name="indexTicks">Index stream: ticks between consecutive index pulses, the first from the capture start</param>
    /// <param name="holesPerRevolution">
    ///     Index pulses each revolution has: 1 for soft-sectored media; for hard-sectored media the track's index
    ///     pulse is
    ///     taken as the one after the shortest gap, the index hole that sits between two sector holes. 0, the default,
    ///     tells them from the spacing of the pulses (see <see cref="HolesPerRevolution" />)
    /// </param>
    /// <returns>Revolutions, in the order they were captured</returns>
    public static List<Revolution> Revolutions(ulong dataResolution, uint[] dataTicks, ulong indexResolution,
                                               uint[] indexTicks, int holesPerRevolution = 0)
    {
        List<Revolution> revolutions = [];

        if(dataTicks is null || dataTicks.Length == 0) return revolutions;

        // Without two index pulses there is no revolution to cut: the whole capture is taken as one whose index is
        // not known, as reads that start anywhere, made by drives or tools that do not wait for the index, hold them
        if(indexTicks is null || indexTicks.Length < 2) return [WholeCapture(dataResolution, dataTicks)];

        double dataTick  = dataResolution  / 1000.0;
        double indexTick = indexResolution / 1000.0;

        double[] transitions = new double[dataTicks.Length];
        double   time        = 0;

        for(int i = 0; i < dataTicks.Length; i++)
        {
            time           += dataTicks[i] * dataTick;
            transitions[i] =  time;
        }

        double[] pulses = new double[indexTicks.Length];
        time = 0;

        for(int i = 0; i < indexTicks.Length; i++)
        {
            time      += indexTicks[i] * indexTick;
            pulses[i] =  time;
        }

        int first;
        int step;

        bool   partial = false;
        double sector  = 0;

        if(holesPerRevolution <= 0)
        {
            (step, first) = HardSectored(pulses);

            // A capture with one index hole and no more than a revolution around it
            if(step == 1) (step, first, sector) = PartialHardSectored(pulses);

            partial = sector > 0;
        }
        else
        {
            step  = holesPerRevolution;
            first = step == 1 ? 0 : TrackIndexPulse(pulses, step);
        }

        HashSet<int> estimated = [];

        if(partial)
            (pulses, first) = ExtendPartial(pulses, first, step, sector, estimated);
        else if(step == 1)
            pulses = RestoreMissingPulses(pulses, estimated);

        int next  = 0;

        for(int p = first; p + step < pulses.Length; p += step)
        {
            double start = pulses[p];
            double end   = pulses[p + step];

            while(next < transitions.Length && transitions[next] <= start) next++;

            int last = next;

            while(last < transitions.Length && transitions[last] <= end) last++;

            // The capture ended before this revolution did. Formats that store whole revolutions end them at the last
            // transition before the index: a gap no longer than the revolution's own longest twice is that, not a
            // capture cut short
            if(!partial && last == transitions.Length && (transitions.Length == 0 || transitions[^1] < end))
            {
                double longest = 0;

                for(int i = Math.Max(next, 1); i < last; i++)
                    longest = Math.Max(longest, transitions[i] - transitions[i - 1]);

                if(last == next || end - transitions[^1] > 2 * longest) break;
            }

            double[] revolution = new double[last - next];

            for(int i = next; i < last; i++) revolution[i - next] = transitions[i] - start;

            double[] holes = new double[step - 1];

            for(int h = 1; h < step; h++) holes[h - 1] = pulses[p + h] - start;

            // What the capture holds before the index that starts the revolution, a sixteenth of one, for a decoder to lock
            int before = next;

            while(before > 0 && transitions[before - 1] > start - (end - start) / 16) before--;

            double[] leadIn = new double[next - before];

            for(int i = before; i < next; i++) leadIn[i - before] = transitions[i] - start;

            // What the capture holds after the index that ends the revolution, up to one more revolution
            int after = last;

            while(after < transitions.Length && transitions[after] <= end + (end - start)) after++;

            double[] overrun = new double[after - last];

            for(int i = last; i < after; i++) overrun[i - last] = transitions[i] - start;

            revolutions.Add(new Revolution
            {
                Transitions = revolution,
                Duration    = end - start,
                SectorHoles = holes,
                Overrun     = overrun,
                LeadIn      = leadIn,
                IndexEstimated = estimated.Contains(p) || estimated.Contains(p + step)
            });

            next = last;
        }

        return revolutions;
    }

    /// <summary>Takes a whole capture as one revolution, its index estimated at the capture start</summary>
    /// <param name="dataResolution">Duration of a tick of the flux stream, in picoseconds</param>
    /// <param name="dataTicks">Flux stream: ticks between transitions, the first from the capture start</param>
    static Revolution WholeCapture(ulong dataResolution, uint[] dataTicks)
    {
        double   dataTick    = dataResolution / 1000.0;
        double[] transitions = new double[dataTicks.Length];
        double   time        = 0;

        for(int i = 0; i < dataTicks.Length; i++)
        {
            time           += dataTicks[i] * dataTick;
            transitions[i] =  time;
        }

        return new Revolution
        {
            Transitions    = transitions,
            Duration       = time,
            IndexEstimated = true
        };
    }

    /// <summary>
    ///     Puts back the index pulses a capture missed: a gap between pulses that is a whole multiple, two or more, of
    ///     the shortest one is that many revolutions, so it is split evenly, the pulses in it estimated
    /// </summary>
    /// <param name="pulses">Times of the index pulses</param>
    /// <param name="estimated">Gets the positions, in the pulses returned, of the estimated ones</param>
    /// <returns>The pulses, with the estimated ones in place</returns>
    internal static double[] RestoreMissingPulses(double[] pulses, HashSet<int> estimated)
    {
        if(pulses.Length < 3) return pulses;

        // The revolution: the shortest gap, leaving out glitches shorter than half the median one
        double[] gaps = new double[pulses.Length - 1];

        for(int i = 1; i < pulses.Length; i++) gaps[i - 1] = pulses[i] - pulses[i - 1];

        double[] sorted   = gaps.Order().ToArray();
        double   median   = sorted[sorted.Length / 2];
        double   shortest = sorted.FirstOrDefault(g => g >= median / 2);

        if(shortest <= 0) return pulses;

        List<double> restored = [pulses[0]];

        for(int i = 1; i < pulses.Length; i++)
        {
            double gap   = pulses[i] - pulses[i - 1];
            double ratio = gap / shortest;
            int    turns = (int)Math.Round(ratio);

            if(turns >= 2 && Math.Abs(ratio - turns) <= turns * MISSING_PULSE_TOLERANCE)
            {
                for(int t = 1; t < turns; t++)
                {
                    estimated.Add(restored.Count);
                    restored.Add(pulses[i - 1] + gap * t / turns);
                }
            }

            restored.Add(pulses[i]);
        }

        return restored.ToArray();
    }

    /// <summary>
    ///     Tells hard-sectored media from the spacing of the index pulses. The index hole of such a disk sits half way
    ///     between two sector holes, so the pulse that has a short gap, about half a sector, on both sides is the
    ///     index,
    ///     and the pulses between two of them are the holes of one revolution. Soft-sectored media, and captures where
    ///     the
    ///     pattern does not repeat, are one pulse per revolution.
    /// </summary>
    /// <param name="pulses">Times of the index pulses</param>
    /// <returns>
    ///     The pulses each revolution has, the index hole and the sector holes (1 if soft-sectored), and the position
    ///     of
    ///     the first index hole
    /// </returns>
    public static (int pulsesPerRevolution, int first) HardSectored(double[] pulses)
    {
        if(pulses.Length < 5) return (1, 0);

        double[] gaps = new double[pulses.Length - 1];

        for(int i = 1; i < pulses.Length; i++) gaps[i - 1] = pulses[i] - pulses[i - 1];

        double median = gaps.Order().ElementAt(gaps.Length / 2);

        if(median <= 0) return (1, 0);

        // Index holes: short gaps on both sides that add up to a sector
        List<int> indexes = [];

        for(int i = 1; i < gaps.Length; i++)
        {
            double before = gaps[i - 1];
            double after  = gaps[i];

            if(before < median * HALF_GAP_MAX && after < median * HALF_GAP_MAX && before > median * HALF_GAP_MIN &&
               after  > median * HALF_GAP_MIN)
                indexes.Add(i);
        }

        if(indexes.Count < 2) return (1, 0);

        int period = indexes[1] - indexes[0];

        if(period < 3) return (1, 0);

        for(int i = 1; i < indexes.Count; i++)
        {
            if(indexes[i] - indexes[i - 1] != period) return (1, 0);
        }

        // A revolution of a drive: 100 to 500 ms
        double turn = pulses[indexes[1]] - pulses[indexes[0]];

        if(turn < MIN_TURN || turn > MAX_TURN) return (1, 0);

        return (period, indexes[0]);
    }

    /// <summary>
    ///     Tells a hard-sectored capture of less than two revolutions, with a single index hole in it, from the
    ///     spacing of
    ///     its pulses: the sector holes are one gap apart, and the revolution is the number of gaps that makes 300 or
    ///     360
    ///     rpm, if only one number does
    /// </summary>
    /// <param name="pulses">Times of the index pulses</param>
    /// <returns>
    ///     The pulses each revolution has, the position of the index hole and the gap between two sector holes; 1, 0
    ///     and 0
    ///     if it is not one
    /// </returns>
    static (int pulsesPerRevolution, int first, double sector) PartialHardSectored(double[] pulses)
    {
        if(pulses.Length < 6) return (1, 0, 0);

        double[] gaps = new double[pulses.Length - 1];

        for(int i = 1; i < pulses.Length; i++) gaps[i - 1] = pulses[i] - pulses[i - 1];

        double median = gaps.Order().ElementAt(gaps.Length / 2);

        if(median <= 0) return (1, 0, 0);

        // The index hole: two short gaps around it; every other gap is one sector
        int index = -1;

        for(int i = 1; i < gaps.Length; i++)
        {
            double before = gaps[i - 1];
            double after  = gaps[i];

            if(before >= median * HALF_GAP_MAX || after >= median * HALF_GAP_MAX || before <= median * HALF_GAP_MIN ||
               after  <= median * HALF_GAP_MIN)
                continue;

            if(index >= 0) return (1, 0, 0);

            index = i;
        }

        if(index < 0) return (1, 0, 0);

        double[] full = gaps.Where((g, i) => i != index - 1 && i != index).ToArray();

        if(full.Length < 3 || full.Any(g => Math.Abs(g - median) > median * SECTOR_GAP_TOLERANCE)) return (1, 0, 0);

        double sector = full.Average();
        int    sectors = 0;

        foreach(double turn in TURNS)
        {
            int n = (int)Math.Round(turn / sector);

            if(n >= 2 && Math.Abs(n * sector - turn) <= turn * TURN_TOLERANCE)
            {
                if(sectors != 0 && sectors != n) return (1, 0, 0);

                sectors = n;
            }
        }

        return sectors == 0 ? (1, 0, 0) : (sectors + 1, index, sector);
    }

    /// <summary>
    ///     Adds the pulses a capture of less than two revolutions lacks, at the places the sector holes should be: the
    ///     revolution before the index hole and the one after it are then both there, as far as the capture goes
    /// </summary>
    /// <param name="pulses">Times of the index pulses</param>
    /// <param name="index">Position of the index hole</param>
    /// <param name="step">Pulses a revolution has</param>
    /// <param name="sector">Time between two sector holes</param>
    /// <param name="estimated">Gets the positions, in the pulses returned, of the estimated ones</param>
    /// <returns>The pulses, and the position of the first revolution's index hole in them</returns>
    static (double[] pulses, int index) ExtendPartial(double[] pulses, int index, int step, double sector,
                                                     HashSet<int> estimated)
    {
        int      sectors = step - 1;
        double[] extended = new double[2 * step + 1];

        for(int r = -step; r <= step; r++)
        {
            int position = r + index;

            if(position >= 0 && position < pulses.Length)
            {
                extended[r + step] = pulses[position];

                continue;
            }

            // After the index hole the sector holes are half a sector, then a sector apart, the next index hole the
            // last
            // sector's end; before it, the same mirrored
            double offset = r switch
            {
                0 => 0,
                _ when r == step  => sectors * sector,
                _ when r == -step => -sectors * sector,
                > 0               => (r - 0.5) * sector,
                _                 => (r + 0.5) * sector
            };

            extended[r + step] = pulses[index] + offset;

            estimated.Add(r + step);
        }

        return (extended, 0);
    }

    /// <summary>Rotations a hard-sectored drive spins at, in nanoseconds: 300 and 360 rpm</summary>
    static readonly double[] TURNS = [200e6, 166.667e6];

    /// <summary>
    ///     Most the length of the gaps of a revolution may differ from the shortest number of them making a
    ///     turn
    /// </summary>
    const double TURN_TOLERANCE = 0.01;

    /// <summary>Most a gap between sector holes may be from the usual one, as a fraction of it</summary>
    const double SECTOR_GAP_TOLERANCE = 0.08;

    /// <summary>
    ///     Shortest gap, as a fraction of the usual one, of the two a hard-sectored disk's index hole
    ///     has
    /// </summary>
    const double HALF_GAP_MIN = 0.35;

    /// <summary>Longest gap, as a fraction of the usual one, of the two a hard-sectored disk's index hole has</summary>
    const double HALF_GAP_MAX = 0.65;

    /// <summary>Shortest revolution a hard-sectored disk is taken to have, in nanoseconds</summary>
    const double MIN_TURN = 100e6;

    /// <summary>Longest revolution a hard-sectored disk is taken to have, in nanoseconds</summary>
    const double MAX_TURN = 500e6;

    /// <summary>The index hole of hard-sectored media: the pulse that follows the shortest gap between pulses</summary>
    static int TrackIndexPulse(double[] pulses, int holesPerRevolution)
    {
        int    best     = 0;
        double shortest = double.MaxValue;

        for(int i = 1; i < Math.Min(pulses.Length, holesPerRevolution + 1); i++)
        {
            double gap = pulses[i] - pulses[i - 1];

            if(gap >= shortest) continue;

            shortest = gap;
            best     = i;
        }

        return best;
    }
}