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
    ///     Times of the transitions after the index pulse that ends the revolution, up to one more revolution, as the
    ///     capture went on: a field written across the index is read from them, not by joining the revolution's end to
    ///     its own start, which a track that is not a whole number of cells long would misalign
    /// </summary>
    public double[] Overrun { get; init; } = [];

    /// <summary>Intervals between consecutive transitions of the revolution and of its overrun</summary>
    public double[] ExtendedIntervals
    {
        get
        {
            double[] intervals = new double[Transitions.Length + Overrun.Length];
            double   last      = 0;

            for(int i = 0; i < intervals.Length; i++)
            {
                double t = i < Transitions.Length ? Transitions[i] : Overrun[i - Transitions.Length];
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
    /// <summary>Gets the whole revolutions of a capture: the flux between consecutive index pulses</summary>
    /// <param name="dataResolution">Duration of a tick of the flux stream, in picoseconds</param>
    /// <param name="dataTicks">Flux stream: ticks between consecutive transitions, the first from the capture start</param>
    /// <param name="indexResolution">Duration of a tick of the index stream, in picoseconds</param>
    /// <param name="indexTicks">Index stream: ticks between consecutive index pulses, the first from the capture start</param>
    /// <param name="holesPerRevolution">
    ///     Index pulses each revolution has, 1 for soft-sectored media; for hard-sectored media the track's index pulse is
    ///     taken as the one after the shortest gap, the index hole that sits between two sector holes
    /// </param>
    /// <returns>Revolutions, in the order they were captured</returns>
    public static List<Revolution> Revolutions(ulong dataResolution, uint[] dataTicks, ulong indexResolution,
                                               uint[] indexTicks, int holesPerRevolution = 1)
    {
        List<Revolution> revolutions = [];

        if(dataTicks is null || indexTicks is null || dataTicks.Length == 0 || indexTicks.Length < 2)
            return revolutions;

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

        int step  = Math.Max(1, holesPerRevolution);
        int first = step == 1 ? 0 : TrackIndexPulse(pulses, step);
        int next  = 0;

        for(int p = first; p + step < pulses.Length; p += step)
        {
            double start = pulses[p];
            double end   = pulses[p + step];

            while(next < transitions.Length && transitions[next] <= start) next++;

            int last = next;

            while(last < transitions.Length && transitions[last] <= end) last++;

            // The capture ended before this revolution did
            if(last == transitions.Length && (transitions.Length == 0 || transitions[^1] < end)) break;

            double[] revolution = new double[last - next];

            for(int i = next; i < last; i++) revolution[i - next] = transitions[i] - start;

            double[] holes = new double[step - 1];

            for(int h = 1; h < step; h++) holes[h - 1] = pulses[p + h] - start;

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
                Overrun     = overrun
            });

            next = last;
        }

        return revolutions;
    }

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