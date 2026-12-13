// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FluxStream.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Greaseweazle protocol.
//
// --[ Description ] ----------------------------------------------------------
//
//     Decodes the flux stream of READ_FLUX.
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

using System.Collections.Generic;

namespace Aaru.Devices.Greaseweazle;

/// <summary>
///     The flux stream READ_FLUX sends: intervals between flux transitions and the times of index pulses, in sample
///     ticks (Ma'at spec 05-flux-capture.md, 5.3; Greaseweazle's own encoding)
/// </summary>
public static class FluxStream
{
    const byte OPCODE      = 0xFF;
    const byte OP_INDEX    = 1;
    const byte OP_SPACE    = 2;
    const byte OP_ASTABLE  = 3;
    const byte END         = 0;
    const int  SHORT_LIMIT = 250;

    /// <summary>Decodes a stream</summary>
    /// <param name="stream">The stream, its end byte optional</param>
    /// <param name="intervals">Ticks between consecutive flux transitions, the first from the start of the read</param>
    /// <param name="indexes">Ticks from the start of the read to each index pulse</param>
    /// <returns><c>false</c> if the stream is cut short in the middle of a value</returns>
    public static bool Decode(byte[] stream, out List<uint> intervals, out List<ulong> indexes)
    {
        intervals = [];
        indexes   = [];

        ulong cursor  = 0;
        ulong pending = 0;
        int   i       = 0;

        while(i < stream.Length && stream[i] != END)
        {
            byte b = stream[i++];

            if(b < SHORT_LIMIT)
            {
                ulong v = pending + b;
                intervals.Add((uint)v);
                cursor  += b;
                pending =  0;

                continue;
            }

            if(b < OPCODE)
            {
                if(i >= stream.Length) return false;

                ulong v = SHORT_LIMIT + (ulong)(b - SHORT_LIMIT) * 255 + (ulong)(stream[i++] - 1);
                intervals.Add((uint)(pending + v));
                cursor  += v;
                pending =  0;

                continue;
            }

            if(i + 5 > stream.Length) return false;

            byte  op = stream[i++];
            ulong n  = N28(stream, i);
            i += 4;

            switch(op)
            {
                case OP_INDEX:
                    // From the end of the last interval and any space after it; the index pulse does not move it
                    indexes.Add(cursor + n);

                    break;
                case OP_SPACE:
                    pending += n;
                    cursor  += n;

                    break;
                case OP_ASTABLE:
                    // An unreadable stretch of the given period: no transitions to report
                    break;
            }
        }

        return true;
    }

    /// <summary>A 28-bit value sent as four odd bytes</summary>
    static ulong N28(byte[] stream, int at) =>
        (ulong)(stream[at] >> 1) | (ulong)(stream[at + 1] & 0xFE) << 6 | (ulong)(stream[at + 2] & 0xFE) << 13 |
        (ulong)(stream[at + 3] & 0xFE) << 20;
}