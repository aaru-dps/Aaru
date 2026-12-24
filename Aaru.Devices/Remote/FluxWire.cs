// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FluxWire.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Aaru Remote.
//
// --[ Description ] ----------------------------------------------------------
//
//     Flux intervals as the Aaru Remote protocol sends them.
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
using System.Buffers.Binary;
using System.Collections.Generic;

namespace Aaru.Devices.Remote;

/// <summary>
///     Flux intervals as aaruremote sends them, in ticks: <see cref="AaruFloppyFluxEncoding.Raw32" />, each a
///     little-endian 32-bit number, or <see cref="AaruFloppyFluxEncoding.Var" />, each in 1, 2 or 5 bytes
/// </summary>
public static class FluxWire
{
    /// <summary>Largest interval in one byte</summary>
    const uint ONE_BYTE_MAX = 247;
    /// <summary>Largest interval in two bytes</summary>
    const uint TWO_BYTES_MAX = 2039;
    /// <summary>First byte of a two-byte interval</summary>
    const byte TWO_BYTES = 0xF8;
    /// <summary>First byte of a five-byte interval</summary>
    const byte FIVE_BYTES = 0xFF;

    /// <summary>Encodes intervals</summary>
    /// <param name="intervals">Intervals, in ticks</param>
    /// <param name="encoding">Encoding</param>
    /// <returns>The encoded intervals</returns>
    public static byte[] Encode(IReadOnlyList<uint> intervals, AaruFloppyFluxEncoding encoding)
    {
        if(encoding == AaruFloppyFluxEncoding.Raw32)
        {
            byte[] raw = new byte[intervals.Count * 4];

            for(int i = 0; i < intervals.Count; i++)
                BinaryPrimitives.WriteUInt32LittleEndian(raw.AsSpan(i * 4), intervals[i]);

            return raw;
        }

        List<byte> data = new(intervals.Count);

        foreach(uint interval in intervals)
        {
            if(interval <= ONE_BYTE_MAX)
            {
                data.Add((byte)interval);

                continue;
            }

            if(interval <= TWO_BYTES_MAX)
            {
                uint over = interval - (ONE_BYTE_MAX + 1);
                data.Add((byte)(TWO_BYTES + (over >> 8)));
                data.Add((byte)over);

                continue;
            }

            data.Add(FIVE_BYTES);
            data.Add((byte)interval);
            data.Add((byte)(interval >> 8));
            data.Add((byte)(interval >> 16));
            data.Add((byte)(interval >> 24));
        }

        return data.ToArray();
    }

    /// <summary>Decodes intervals, which must be exactly as many as said and take every byte</summary>
    /// <param name="data">Encoded intervals</param>
    /// <param name="encoding">Encoding</param>
    /// <param name="count">How many intervals the data holds</param>
    /// <param name="intervals">The intervals, <c>null</c> if the data is not what was said</param>
    /// <returns><c>true</c> if the data held exactly <paramref name="count" /> intervals</returns>
    public static bool TryDecode(ReadOnlySpan<byte> data, AaruFloppyFluxEncoding encoding, uint count,
                                 out List<uint> intervals)
    {
        intervals = null;

        switch(encoding)
        {
            case AaruFloppyFluxEncoding.Raw32:
            {
                if((ulong)data.Length != count * 4UL) return false;

                List<uint> raw = new((int)count);

                for(int i = 0; i < data.Length; i += 4) raw.Add(BinaryPrimitives.ReadUInt32LittleEndian(data[i..]));

                intervals = raw;

                return true;
            }
            case AaruFloppyFluxEncoding.Var:
            {
                // Each interval takes a byte at least: more intervals than bytes can not be
                if(count > data.Length) return false;

                List<uint> decoded = new((int)count);
                int        offset  = 0;

                while(offset < data.Length)
                {
                    byte first = data[offset];

                    if(first < TWO_BYTES)
                    {
                        decoded.Add(first);
                        offset++;
                    }
                    else if(first < FIVE_BYTES)
                    {
                        if(offset + 2 > data.Length) return false;

                        decoded.Add(ONE_BYTE_MAX + 1 + (uint)((first - TWO_BYTES) << 8 | data[offset + 1]));
                        offset += 2;
                    }
                    else
                    {
                        if(offset + 5 > data.Length) return false;

                        decoded.Add(BinaryPrimitives.ReadUInt32LittleEndian(data[(offset + 1)..]));
                        offset += 5;
                    }

                    if(decoded.Count > count) return false;
                }

                if(decoded.Count != count) return false;

                intervals = decoded;

                return true;
            }
            default:
                return false;
        }
    }
}