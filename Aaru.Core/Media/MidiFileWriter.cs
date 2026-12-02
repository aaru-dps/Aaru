// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : MidiFileWriter.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Core algorithms.
//
// --[ Description ] ----------------------------------------------------------
//
//     Writes the MIDI data of Compact Disc subchannels as a Standard MIDI File.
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
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;

namespace Aaru.Core.Media;

/// <summary>Writes the MIDI bytes carried in Compact Disc subchannel packs as a Standard MIDI File</summary>
/// <remarks>
///     The file is format 0, with one track. Packs are sent at 300 per second, so the time division is 150 ticks per
///     quarter note at 500000 microseconds per quarter note, making each tick exactly one pack. Every event is written
///     with its status byte. System exclusive messages are kept, system common and real-time messages are left out,
///     as they only make sense on a live MIDI connection. The stream must be seekable.
/// </remarks>
public sealed class MidiFileWriter : IDisposable
{
    /// <summary>Ticks per quarter note</summary>
    public const ushort DIVISION = 150;
    /// <summary>Microseconds per quarter note</summary>
    public const int TEMPO = 500000;

    const byte META_EVENT    = 0xFF;
    const byte META_TEMPO    = 0x51;
    const byte META_END      = 0x2F;
    const byte SYSEX_START   = 0xF0;
    const byte SYSEX_END     = 0xF7;
    const byte REAL_TIME     = 0xF8;
    const byte STATUS_BIT    = 0x80;
    const int  HEADER_LENGTH = 6;

    readonly byte[]     _message = new byte[3];
    readonly Stream     _stream;
    readonly long       _trackLengthPosition;
    bool                _closed;
    int                 _expected;
    long                _lastTick;
    int                 _messageLength;
    byte                _runningStatus;
    int                 _skip;
    List<byte>          _sysex;
    long                _tick;

    /// <summary>Starts writing a Standard MIDI File</summary>
    /// <param name="stream">Seekable output stream</param>
    public MidiFileWriter(Stream stream)
    {
        _stream = stream;

        _stream.Write("MThd"u8);
        WriteUInt32(HEADER_LENGTH);
        WriteUInt16(0); // Format 0
        WriteUInt16(1); // One track
        WriteUInt16(DIVISION);

        _stream.Write("MTrk"u8);
        _trackLengthPosition = _stream.Position;
        WriteUInt32(0);

        WriteEvent(0, [META_EVENT, META_TEMPO, 3, TEMPO >> 16 & 0xFF, TEMPO >> 8 & 0xFF, TEMPO & 0xFF]);
    }

    /// <summary>Events written so far, not counting the tempo and end of track</summary>
    public long Events { get; private set; }

    /// <inheritdoc />
    public void Dispose() => Close(_lastTick);

    /// <summary>Adds the MIDI bytes of a pack</summary>
    /// <param name="pack">Pack number from the start of the track, that is the time in ticks</param>
    /// <param name="data">MIDI bytes</param>
    public void WritePack(long pack, ReadOnlySpan<byte> data)
    {
        _tick = pack;

        foreach(byte value in data) Process(value);
    }

    /// <summary>Ends the track and completes the file</summary>
    /// <param name="endTick">Time of the end of the track, so the file lasts as long as the audio</param>
    public void Close(long endTick)
    {
        if(_closed) return;

        _closed = true;
        _tick   = endTick;

        if(_sysex is not null) EndSysex();

        WriteEvent(Math.Max(endTick, _lastTick), [META_EVENT, META_END, 0]);

        long end = _stream.Position;
        _stream.Position = _trackLengthPosition;
        WriteUInt32((uint)(end - _trackLengthPosition - 4));
        _stream.Position = end;
        _stream.Flush();
    }

    void Process(byte value)
    {
        // Real-time messages can appear anywhere, even inside other messages
        if(value >= REAL_TIME) return;

        if((value & STATUS_BIT) != 0)
        {
            if(_sysex is not null)
            {
                if(value == SYSEX_END)
                {
                    EndSysex();

                    return;
                }

                // Any other status ends a system exclusive message that lacks its end
                EndSysex();
            }

            _messageLength = 0;

            if(value == SYSEX_START)
            {
                _runningStatus = 0;
                _sysex         = [];

                return;
            }

            if(value > SYSEX_START)
            {
                // System common messages cancel running status, their data is left out
                _runningStatus = 0;

                _skip = value switch
                        {
                            0xF1 or 0xF3 => 1,
                            0xF2         => 2,
                            _            => 0
                        };

                return;
            }

            _skip          = 0;
            _runningStatus = value;
            _expected      = DataLength(value);
            _message[0]    = value;
            _messageLength = 1;

            return;
        }

        if(_sysex is not null)
        {
            _sysex.Add(value);

            return;
        }

        if(_skip > 0)
        {
            _skip--;

            return;
        }

        // Data without a status to apply to is left out
        if(_runningStatus == 0) return;

        if(_messageLength == 0)
        {
            _message[0]    = _runningStatus;
            _messageLength = 1;
            _expected      = DataLength(_runningStatus);
        }

        _message[_messageLength++] = value;

        if(_messageLength <= _expected) return;

        WriteEvent(_tick, _message.AsSpan(0, _messageLength));
        Events++;
        _messageLength = 0;
    }

    void EndSysex()
    {
        // Written as an event starting with F0, its length, and the data including the closing F7
        var sysex = new List<byte>
        {
            SYSEX_START
        };

        sysex.AddRange(VariableLength(_sysex.Count + 1));
        sysex.AddRange(_sysex);
        sysex.Add(SYSEX_END);

        WriteEvent(_tick, sysex.ToArray());
        Events++;
        _sysex = null;
    }

    static int DataLength(byte status) => (status & 0xF0) is 0xC0 or 0xD0 ? 1 : 2;

    void WriteEvent(long tick, ReadOnlySpan<byte> data)
    {
        _stream.Write(VariableLength(tick - _lastTick));
        _stream.Write(data);
        _lastTick = tick;
    }

    static byte[] VariableLength(long value)
    {
        Span<byte> buffer = stackalloc byte[5];
        var        length = 0;

        do
        {
            buffer[length++] =   (byte)(value & 0x7F);
            value            >>= 7;
        } while(value > 0);

        var result = new byte[length];

        // Most significant group first, all but the last with the continuation bit
        for(var i = 0; i < length; i++)
            result[i] = (byte)(buffer[length - 1 - i] | (i < length - 1 ? STATUS_BIT : 0));

        return result;
    }

    void WriteUInt32(uint value)
    {
        Span<byte> buffer = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(buffer, value);
        _stream.Write(buffer);
    }

    void WriteUInt16(ushort value)
    {
        Span<byte> buffer = stackalloc byte[2];
        BinaryPrimitives.WriteUInt16BigEndian(buffer, value);
        _stream.Write(buffer);
    }
}