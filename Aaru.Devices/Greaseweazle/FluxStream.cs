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

using System;
using System.Collections.Generic;

namespace Aaru.Devices.Greaseweazle;

/// <summary>
///     Decodes the flux stream READ_FLUX sends, as it arrives: intervals between flux transitions and the times of
///     index pulses, in sample ticks. Greaseweazle's own encoding (Ma'at spec 05-flux-capture.md, 5.3), or Ma'at's
///     packed one (5.6), whose end can only be told by decoding it in order.
/// </summary>
public sealed class FluxDecoder
{
    const byte OPCODE      = 0xFF;
    const byte OP_INDEX    = 1;
    const byte OP_SPACE    = 2;
    const byte END         = 0;
    const int  SHORT_LIMIT = 250;

    readonly ushort     _base;
    readonly List<byte> _buffer = [];
    readonly uint       _escape;
    readonly int        _width;

    uint  _accumulator;
    int   _bits;
    bool  _byteMode;
    ulong _cursor;
    int   _position;

    /// <summary>A decoder of Greaseweazle's encoding</summary>
    public FluxDecoder() : this(0, 0) { }

    /// <summary>A decoder of Ma'at's packed encoding, or of Greaseweazle's with a width of 0</summary>
    /// <param name="width">Bits of a code, 4 to 6; 0 for Greaseweazle's encoding</param>
    /// <param name="base">Ticks of the interval of code 0</param>
    public FluxDecoder(byte width, ushort @base)
    {
        _width    = width;
        _base     = @base;
        _escape   = width > 0 ? (1u << width) - 1 : 0;
        _byteMode = width == 0;
    }

    /// <summary>Ticks between consecutive flux transitions, the first from the start of the read</summary>
    public List<uint> Intervals { get; } = [];

    /// <summary>Ticks from the start of the read to each index pulse</summary>
    public List<ulong> Indexes { get; } = [];

    /// <summary>Whether the end of the stream has been read</summary>
    public bool Ended { get; private set; }

    /// <summary>Whether the stream broke a rule of its encoding: padding that is not zero</summary>
    public bool Invalid { get; private set; }

    /// <summary>Decodes what has arrived, as far as it goes; the rest waits for more</summary>
    /// <param name="data">Bytes received</param>
    /// <returns>Bytes taken past the end of the stream, which belong to nothing: 0 normally</returns>
    public int Feed(ReadOnlySpan<byte> data)
    {
        if(Ended) return data.Length;

        int before = _buffer.Count;
        _buffer.AddRange(data);

        while(!Ended && Step()) { }

        // What came after the end is not part of the stream
        return Ended ? Math.Max(0, _buffer.Count - Math.Max(_position, before)) : 0;
    }

    /// <summary>Decodes one item; if it is not all there yet, leaves everything as it was</summary>
    bool Step()
    {
        int  position    = _position;
        uint accumulator = _accumulator;
        int  bits        = _bits;
        bool byteMode    = _byteMode;

        if(_byteMode ? ByteItem() : Code()) return true;

        _position    = position;
        _accumulator = accumulator;
        _bits        = bits;
        _byteMode    = byteMode;

        return false;
    }

    /// <summary>A code of the packed encoding</summary>
    bool Code()
    {
        while(_bits < _width)
        {
            if(_position >= _buffer.Count) return false;

            _accumulator |= (uint)_buffer[_position++] << _bits;
            _bits        += 8;
        }

        uint code = _accumulator & _escape;
        _accumulator >>= _width;
        _bits        -=  _width;

        if(code != _escape)
        {
            Interval(_base + code);

            return true;
        }

        // An escape: the bits left of this byte are padding, then one item in Greaseweazle's encoding
        if(_accumulator != 0) Invalid = true;

        _accumulator = 0;
        _bits        = 0;
        _byteMode    = true;

        return true;
    }

    /// <summary>An item of Greaseweazle's encoding: an opcode, an interval, or the end</summary>
    bool ByteItem()
    {
        if(_position >= _buffer.Count) return false;

        byte b = _buffer[_position];

        if(b == END)
        {
            _position++;
            Ended = true;

            return true;
        }

        if(b < SHORT_LIMIT)
        {
            _position++;
            Interval(b);

            return true;
        }

        if(b < OPCODE)
        {
            if(_position + 1 >= _buffer.Count) return false;

            Interval(SHORT_LIMIT + (uint)(b - SHORT_LIMIT) * 255 + (uint)(_buffer[_position + 1] - 1));
            _position += 2;

            return true;
        }

        if(_position + 6 > _buffer.Count) return false;

        byte  op = _buffer[_position + 1];
        ulong n  = N28(_position + 2);
        _position += 6;

        switch(op)
        {
            // From the end of the last interval and any space after it; the index pulse does not move it
            case OP_INDEX:
                Indexes.Add(_cursor + n);

                break;

            // Ticks that belong to the next interval, too long for one value
            case OP_SPACE:
                _cursor  += n;
                _pending += n;

                break;
        }

        return true;
    }

    /// <summary>Ticks a SPACE opcode added to the interval that follows it</summary>
    ulong _pending;

    void Interval(ulong ticks)
    {
        Intervals.Add((uint)(_pending + ticks));
        _cursor  += ticks;
        _pending =  0;

        // A packed stream goes back to codes after the interval of an escape
        if(_width > 0) _byteMode = false;
    }

    /// <summary>A 28-bit value sent as four odd bytes</summary>
    ulong N28(int at) => (ulong)(_buffer[at] >> 1)               | (ulong)(_buffer[at + 1] & 0xFE) << 6 |
                         (ulong)(_buffer[at + 2] & 0xFE) << 13 | (ulong)(_buffer[at + 3] & 0xFE) << 20;
}

/// <summary>Decodes a whole flux stream in Greaseweazle's encoding</summary>
public static class FluxStream
{
    /// <summary>Decodes a stream</summary>
    /// <param name="stream">The stream, its end byte optional</param>
    /// <param name="intervals">Ticks between consecutive flux transitions, the first from the start of the read</param>
    /// <param name="indexes">Ticks from the start of the read to each index pulse</param>
    /// <returns><c>false</c> if the stream is cut short in the middle of a value</returns>
    public static bool Decode(byte[] stream, out List<uint> intervals, out List<ulong> indexes)
    {
        FluxDecoder decoder = new();
        decoder.Feed(stream);
        intervals = decoder.Intervals;
        indexes   = decoder.Indexes;

        return true;
    }
}