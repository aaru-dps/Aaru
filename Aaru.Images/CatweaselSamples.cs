// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : CatweaselSamples.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Converts the samples of a Catweasel controller to tick counts.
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

namespace Aaru.Images;

/// <summary>Flux as a Catweasel controller samples it, in its CWF files and raw captures</summary>
static class CatweaselSamples
{
    /// <summary>Catweasel sample clock at its lowest rate, in hertz: 7.0805 MHz</summary>
    public const double CLOCK_1X = 7080500;
    /// <summary>Catweasel sample clock at its middle rate, in hertz: 14.161 MHz</summary>
    public const double CLOCK_2X = 14161000;
    /// <summary>Catweasel sample clock at its highest rate, in hertz: 28.322 MHz</summary>
    public const double CLOCK_4X = 28322000;

    /// <summary>Value of a sample that adds its count to the next one, the counter having overflowed</summary>
    const byte OVERFLOW = 0x7F;
    /// <summary>Bit of a sample holding the level of the index line</summary>
    const byte INDEX = 0x80;

    /// <summary>Gets the duration of a sample clock tick, in picoseconds, rounded to the nearest one</summary>
    public static ulong Resolution(double clock)
    {
        return (ulong)Math.Round(1e12 / clock);
    }

    /// <summary>Gets the ticks of a capture</summary>
    /// <remarks>
    ///     One byte per transition: its low seven bits count the sample clock ticks since the one before, and
    ///     <see cref="OVERFLOW" /> adds 127 to the next byte. Bit 7 is the level of the index line, the index pulse
    ///     taken where it rises, at the transition of the byte that first has it; a capture that starts with the line
    ///     high starts at an index pulse, as a capture started by the index does.
    /// </remarks>
    public static CaptureTicks Decode(ReadOnlySpan<byte> samples)
    {
        List<uint> data      = new(samples.Length);
        List<uint> index     = [];
        ulong      time      = 0;
        ulong      lastIndex = 0;
        uint       pending   = 0;

        // The line is high from the start: the capture starts at the index
        bool level = samples.Length > 0 && (samples[0] & INDEX) != 0;

        if(level) index.Add(0);

        foreach(byte sample in samples)
        {
            uint count = (uint)(sample & OVERFLOW);

            if(count == OVERFLOW)
            {
                pending += OVERFLOW;

                continue;
            }

            bool high = (sample & INDEX) != 0;

            time += pending + count;
            data.Add(pending + count);
            pending = 0;

            if(high && !level)
            {
                index.Add((uint)(time - lastIndex));
                lastIndex = time;
            }

            level = high;
        }

        return new CaptureTicks(data.ToArray(), index.ToArray());
    }

    /// <summary>
    ///     Gets the sample clock of captures that do not say it, from how long their revolutions are: the rate of the
    ///     controller that makes them nearest 300 or 360 rpm
    /// </summary>
    /// <param name="revolutionTicks">Ticks between consecutive index pulses</param>
    /// <returns>The clock in hertz, <c>null</c> if no revolution was captured</returns>
    public static double? GuessClock(IEnumerable<ulong> revolutionTicks)
    {
        List<ulong> revolutions = [.. revolutionTicks];

        if(revolutions.Count == 0) return null;

        revolutions.Sort();
        ulong  median = revolutions[revolutions.Count / 2];
        double best   = double.MaxValue;
        double clock  = CLOCK_1X;

        foreach(double candidate in (double[])[CLOCK_1X, CLOCK_2X, CLOCK_4X])
        {
            double rpm      = 60 * candidate / median;
            double distance = Math.Min(Math.Abs(Math.Log(rpm / 300)), Math.Abs(Math.Log(rpm / 360)));

            if(distance >= best) continue;

            best  = distance;
            clock = candidate;
        }

        return clock;
    }
}