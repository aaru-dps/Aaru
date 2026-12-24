// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Bytecode.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Converts between FluxEngine flux bytecodes and tick counts.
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

public sealed partial class FluxEngine
{
    /// <summary>Gets the ticks of a read of six-bit bytecode, as FL2 and version 3 SQLite files hold it</summary>
    /// <remarks>
    ///     Each byte adds its low six bits to the time; bit 7 puts a transition at that time and bit 6 an index pulse.
    ///     Index pulses at the time of the one before are the same pulse, as FluxEngine takes them.
    /// </remarks>
    static CaptureTicks DecodeSixBit(ReadOnlySpan<byte> bytecode)
    {
        List<uint> data      = new(bytecode.Length);
        List<uint> index     = [];
        ulong      time      = 0;
        ulong      lastPulse = 0;
        ulong      lastIndex = 0;
        bool       anyIndex  = false;

        foreach(byte b in bytecode)
        {
            time += (uint)(b & TICKS_MASK);

            if((b & BIT_PULSE) != 0)
            {
                data.Add((uint)(time - lastPulse));
                lastPulse = time;
            }

            if((b & BIT_INDEX) == 0 || anyIndex && time == lastIndex) continue;

            index.Add((uint)(time - lastIndex));
            lastIndex = time;
            anyIndex  = true;
        }

        return new CaptureTicks(data.ToArray(), index.ToArray());
    }

    /// <summary>Gets the ticks of a read in the bytecode of SQLite files of version 2</summary>
    /// <remarks>
    ///     <c>0x80</c> is a transition and <c>0x81</c> an index pulse; any other byte adds its value to the time, as
    ///     FluxEngine's upgrade tool took them.
    /// </remarks>
    static CaptureTicks DecodeOpcodes(ReadOnlySpan<byte> bytecode)
    {
        List<uint> data      = new(bytecode.Length);
        List<uint> index     = [];
        ulong      time      = 0;
        ulong      lastPulse = 0;
        ulong      lastIndex = 0;
        bool       anyIndex  = false;

        foreach(byte b in bytecode)
        {
            switch(b)
            {
                case V2_PULSE:
                    data.Add((uint)(time - lastPulse));
                    lastPulse = time;

                    break;
                case V2_INDEX:
                    if(anyIndex && time == lastIndex) break;

                    index.Add((uint)(time - lastIndex));
                    lastIndex = time;
                    anyIndex  = true;

                    break;
                default:
                    time += b;

                    break;
            }
        }

        return new CaptureTicks(data.ToArray(), index.ToArray());
    }

    /// <summary>Gets the ticks of a read in the bytecode of SQLite files of versions 0 and 1, without index</summary>
    /// <remarks>
    ///     From 2019-02-22 the sampler wrote a byte below <c>0x80</c> for the ticks up to a transition, and <c>0x80</c>
    ///     for each 128 ticks with none, as FluxEngine's own upgrade from these versions takes them. Before that it
    ///     wrote one byte per transition, its interval, 0 meaning 256 ticks: bytes from <c>0x81</c> up only come from
    ///     it, so a read with any is taken as one of those.
    /// </remarks>
    static CaptureTicks DecodeIntervals(ReadOnlySpan<byte> bytecode)
    {
        List<uint> data     = new(bytecode.Length);
        bool       oneByte  = bytecode.ContainsAnyInRange((byte)0x81, (byte)0xFF);
        uint       interval = 0;

        foreach(byte b in bytecode)
        {
            if(oneByte)
            {
                data.Add(b == 0 ? 256u : b);

                continue;
            }

            if(b >= 0x80)
            {
                interval += 0x80;

                continue;
            }

            data.Add(interval + b);
            interval = 0;
        }

        return new CaptureTicks(data.ToArray(), []);
    }

    /// <summary>Splits a track's flux of an FL2 file of version 1 in its reads, separated by <see cref="DESYNC" />
    /// </summary>
    /// <returns>Start and length of each read, empty ones left out</returns>
    static List<(int start, int length)> SplitReads(ReadOnlySpan<byte> bytecode)
    {
        List<(int start, int length)> reads = [];
        int                           start = 0;

        for(int i = 0; i <= bytecode.Length; i++)
        {
            if(i < bytecode.Length && bytecode[i] != DESYNC) continue;

            if(i > start) reads.Add((start, i - start));

            start = i + 1;
        }

        return reads;
    }

    /// <summary>Gets when each interval of a stream ends, since the capture start, in FluxEngine ticks</summary>
    /// <remarks>
    ///     A stream at <see cref="TICK_RESOLUTION" /> is in FluxEngine ticks already. Other times are rounded from the
    ///     sum of the intervals, so rounding errors do not add up.
    /// </remarks>
    static ulong[] ToFluxEngineTimes(uint[] ticks, ulong resolution)
    {
        ulong[] times = new ulong[ticks.Length];
        UInt128 sum   = 0;

        for(int i = 0; i < ticks.Length; i++)
        {
            sum += ticks[i];

            times[i] = resolution == TICK_RESOLUTION
                           ? (ulong)sum
                           : (ulong)((sum * resolution * TICK_FREQUENCY + PICOSECONDS / 2) / PICOSECONDS);
        }

        return times;
    }

    /// <summary>Writes a read as six-bit bytecode</summary>
    /// <param name="transitions">Time of each transition since the capture start, in FluxEngine ticks</param>
    /// <param name="pulses">Time of each index pulse since the capture start, in FluxEngine ticks</param>
    /// <returns>Bytecode, as FL2 files store each read</returns>
    static byte[] EncodeSixBit(ulong[] transitions, ulong[] pulses)
    {
        List<byte> bytecode = new(transitions.Length + transitions.Length / 4);
        ulong      now      = 0;
        int        t        = 0;
        int        p        = 0;

        // Events in time order, a transition before an index pulse at the same time
        while(t < transitions.Length || p < pulses.Length)
        {
            bool  isPulse = t >= transitions.Length || p < pulses.Length && pulses[p] < transitions[t];
            ulong time    = isPulse ? pulses[p] : transitions[t];

            // An index pulse at the time of the byte before is marked in it; transitions always take a byte, even when
            // they come at the time of the one before
            if(!isPulse || time > now || bytecode.Count == 0)
            {
                ulong interval = time - now;

                while(interval >= TICKS_MASK)
                {
                    bytecode.Add(TICKS_MASK);
                    interval -= TICKS_MASK;
                }

                bytecode.Add((byte)interval);
                now = time;
            }

            bytecode[^1] |= isPulse ? BIT_INDEX : BIT_PULSE;

            if(isPulse)
                p++;
            else
                t++;
        }

        return bytecode.ToArray();
    }
}