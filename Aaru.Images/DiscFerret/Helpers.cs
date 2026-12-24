// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Helpers.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Contains helpers for DiscFerret flux images.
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

namespace Aaru.Images;

public sealed partial class DiscFerret
{
    /// <summary>Decodes the samples of a block</summary>
    /// <param name="samples">The block's samples</param>
    /// <param name="newStyle">The image is a DFE2 one, whose samples also tell the index pulses</param>
    /// <param name="flux">
    ///     Gets the ticks between consecutive transitions, the first from the start of the capture
    /// </param>
    /// <param name="indexPositions">Gets the times of the index pulses, in ticks from the start of the capture</param>
    /// <returns>Length of the capture, in ticks</returns>
    static ulong DecodeSamples(byte[] samples, bool newStyle, List<uint> flux, List<ulong> indexPositions)
    {
        ulong position = 0;
        uint  carry    = 0;

        foreach(byte sample in samples)
        {
            if(newStyle)
            {
                uint value = (uint)(sample & DFE2_CARRY);

                position += value;

                // A carry: 127 ticks without a transition, whether the index bit is set or not
                if(value == DFE2_CARRY)
                {
                    carry += value;

                    continue;
                }

                // An index pulse, at the time after its ticks; the next transition counts them too
                if((sample & DFE2_INDEX) != 0)
                {
                    carry += value;
                    indexPositions?.Add(position);

                    continue;
                }

                flux?.Add(carry + value);
                carry = 0;

                continue;
            }

            // Old style images have no index pulses and carry on a zero
            if((sample & 0x7F) == 0)
            {
                carry    += DFER_CARRY;
                position += DFER_CARRY;

                continue;
            }

            position += (uint)(sample & 0x7F);
            flux?.Add(carry + (uint)(sample & 0x7F));
            carry = 0;
        }

        // What is left after the last transition is no transition, but it is part of the capture
        return position;
    }

    /// <summary>Middle value of a list of values</summary>
    static double Median(List<double> values)
    {
        if(values.Count == 0) return 0;

        values.Sort();

        return values[values.Count / 2];
    }

    /// <summary>
    ///     The rotation period of the disk, in ticks: the distance between consecutive index pulses of a capture;
    ///     with no two in any, the time to the first pulse, as captures start at an index pulse; with no pulses, the
    ///     length of the captures, taken each as a revolution
    /// </summary>
    static double RevolutionPeriod(List<Capture> captures)
    {
        List<double> gaps = [];

        foreach(Capture capture in captures)
        {
            for(int i = 1; i < capture.StoredIndexPositions.Length; i++)
            {
                ulong gap = capture.StoredIndexPositions[i] - capture.StoredIndexPositions[i - 1];

                if(gap > 0) gaps.Add(gap);
            }
        }

        if(gaps.Count > 0) return Median(gaps);

        List<double> firsts = captures.Where(static c => c.StoredIndexPositions.Length > 0 &&
                                                         c.StoredIndexPositions[0] > 0)
                                      .Select(static c => (double)c.StoredIndexPositions[0])
                                      .ToList();

        if(firsts.Count > 0) return Median(firsts);

        return Median(captures.Where(static c => c.Ticks > 0).Select(static c => (double)c.Ticks).ToList());
    }

    /// <summary>Whether a time is a whole number of revolutions, one or more</summary>
    static bool IsWholeRevolutions(double ticks, double period)
    {
        if(period <= 0) return false;

        double revolutions = Math.Round(ticks / period);

        return revolutions >= 1 && Math.Abs(ticks - revolutions * period) <= period * REVOLUTION_TOLERANCE;
    }

    /// <summary>
    ///     The index pulses of a capture: those stored, and those the capture starts and stops at. A DiscFerret starts
    ///     acquiring at an index pulse and stops at one, which it seldom stores: a capture whose first stored pulse, or
    ///     whose length with none, is a whole number of revolutions started at one, and one whose length after its last
    ///     pulse is a whole number of revolutions ended at one.
    /// </summary>
    static ulong[] CaptureIndexPositions(Capture capture, double period)
    {
        List<ulong> positions = capture.StoredIndexPositions.Distinct().ToList();

        if(period <= 0) return positions.ToArray();

        double tolerance = period * REVOLUTION_TOLERANCE;

        if(positions.Count == 0 || positions[0] > tolerance)
        {
            double first = positions.Count > 0 ? positions[0] : capture.Ticks;

            if(IsWholeRevolutions(first, period)) positions.Insert(0, 0);
        }

        if(positions.Count > 0                         &&
           capture.Ticks - positions[^1] > tolerance   &&
           IsWholeRevolutions(capture.Ticks - positions[^1], period))
            positions.Add(capture.Ticks);

        return positions.ToArray();
    }

    /// <summary>
    ///     The sample clock a rotation period was measured at: the one that makes it nearest to a speed drives spin
    ///     at
    /// </summary>
    /// <param name="period">Rotation period, in ticks</param>
    /// <returns>Sample clock, in hertz</returns>
    static ulong InferSampleClock(double period)
    {
        if(period <= 0) return DEFAULT_SAMPLE_CLOCK;

        ulong  best     = DEFAULT_SAMPLE_CLOCK;
        double distance = double.MaxValue;

        foreach(ulong clock in _sampleClocks)
        {
            double rpm = 60.0 * clock / period;

            foreach(double speed in _driveSpeeds)
            {
                double d = Math.Abs(Math.Log(rpm / speed));

                if(d >= distance) continue;

                distance = d;
                best     = clock;
            }
        }

        return best;
    }
}