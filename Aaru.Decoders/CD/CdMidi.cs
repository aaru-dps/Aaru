// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : CdMidi.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Device structures decoders.
//
// --[ Description ] ----------------------------------------------------------
//
//     Decodes the MIDI data stored in Compact Disc subchannels (CD+MIDI).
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
//     MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the GNU
//     Lesser General Public License for more details.
//
//     You should have received a copy of the GNU Lesser General Public
//     License along with this library; if not, see <http://www.gnu.org/licenses/>.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/

using System;

namespace Aaru.Decoders.CD;

/// <summary>Decodes the MIDI bytes carried in de-interleaved R-W subchannel packs (CD+MIDI)</summary>
/// <remarks>
///     As defined in IEC 60908, the second symbol of a MIDI pack holds how many MIDI bytes it carries, up to 12, and
///     the 16 symbols of the data field hold those bytes as a continuous bit stream, most significant bit first.
/// </remarks>
public static class CdMidi
{
    /// <summary>Maximum MIDI bytes in a pack</summary>
    public const int MAX_BYTES = 12;

    const int DATA_OFFSET  = 4;
    const int DATA_SYMBOLS = 16;
    const int SYMBOL_BITS  = 6;
    const int SYMBOL_MASK  = 0x3F;
    const int COUNT_MASK   = 0x0F;

    /// <summary>Checks if a de-interleaved pack is a MIDI pack</summary>
    /// <param name="pack">De-interleaved pack</param>
    /// <returns><c>true</c> if it carries MIDI data</returns>
    public static bool IsMidiPack(ReadOnlySpan<byte> pack) => (pack[0] & SYMBOL_MASK) == CdGraphics.MODE_MIDI;

    /// <summary>Gets the MIDI bytes carried in a de-interleaved MIDI pack</summary>
    /// <param name="pack">De-interleaved pack</param>
    /// <param name="output">Receives up to <see cref="MAX_BYTES" /> bytes</param>
    /// <returns>How many MIDI bytes the pack carries</returns>
    public static int GetMidiBytes(ReadOnlySpan<byte> pack, Span<byte> output)
    {
        int count = Math.Min(pack[1] & COUNT_MASK, MAX_BYTES);

        // The data field is a 96-bit stream, 6 bits per symbol, bytes taken most significant bit first
        var bits      = 0;
        var bitBuffer = 0;
        var written   = 0;

        for(var symbol = 0; symbol < DATA_SYMBOLS && written < count; symbol++)
        {
            bitBuffer =  (bitBuffer << SYMBOL_BITS) | (pack[DATA_OFFSET + symbol] & SYMBOL_MASK);
            bits      += SYMBOL_BITS;

            if(bits < 8) continue;

            bits              -= 8;
            output[written++] =  (byte)(bitBuffer >> bits);
            bitBuffer         &= (1 << bits) - 1;
        }

        return written;
    }

    /// <summary>Builds a MIDI pack, for building test data</summary>
    /// <param name="data">Up to <see cref="MAX_BYTES" /> MIDI bytes</param>
    /// <returns>De-interleaved pack, with correct parity</returns>
    public static byte[] BuildPack(ReadOnlySpan<byte> data)
    {
        var pack = new byte[CdGraphics.PACK_SIZE];
        pack[0] = CdGraphics.MODE_MIDI;
        pack[1] = (byte)data.Length;

        for(var bit = 0; bit < data.Length * 8; bit++)
        {
            if((data[bit / 8] & (0x80 >> bit % 8)) == 0) continue;

            pack[DATA_OFFSET + bit / SYMBOL_BITS] |= (byte)(0x20 >> bit % SYMBOL_BITS);
        }

        CdGraphics.ComputeParity(pack);

        return pack;
    }
}