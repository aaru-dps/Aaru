// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FluxCodec.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Flux decoding.
//
// --[ Description ] ----------------------------------------------------------
//
//     Converts flux streams between tick counts and their representation in images.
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

namespace Aaru.Flux;

/// <summary>
///     Flux streams in images are tick counts, each written as one byte, or as bytes of 255 that add up followed by a
///     byte with the rest. Converts between that representation and tick counts.
/// </summary>
public static class FluxCodec
{
    /// <summary>Gets the tick counts of a flux or index stream</summary>
    /// <param name="stream">Stream, as an image gives it</param>
    /// <returns>Tick counts</returns>
    public static uint[] Decode(byte[] stream)
    {
        if(stream is null) return [];

        List<uint> ticks = new(stream.Length);
        uint       value = 0;

        foreach(byte b in stream)
        {
            value += b;

            if(b == 255) continue;

            ticks.Add(value);
            value = 0;
        }

        return ticks.ToArray();
    }

    /// <summary>Writes tick counts as a flux or index stream</summary>
    /// <param name="ticks">Tick counts</param>
    /// <returns>Stream, as images store it</returns>
    public static byte[] Encode(IEnumerable<uint> ticks)
    {
        List<byte> stream = [];

        foreach(uint t in ticks)
        {
            uint value = t;

            while(value >= 255)
            {
                stream.Add(255);
                value -= 255;
            }

            stream.Add((byte)value);
        }

        return stream.ToArray();
    }
}