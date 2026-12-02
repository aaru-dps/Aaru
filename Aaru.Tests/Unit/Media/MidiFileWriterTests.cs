// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : MidiFileWriterTests.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Aaru unit testing.
//
// --[ License ] --------------------------------------------------------------
//
//     This program is free software: you can redistribute it and/or modify
//     it under the terms of the GNU General Public License as
//     published by the Free Software Foundation, either version 3 of the
//     License, or (at your option) any later version.
//
//     This program is distributed in the hope that it will be useful,
//     but WITHOUT ANY WARRANTY; without even the implied warranty of
//     MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
//     GNU General Public License for more details.
//
//     You should have received a copy of the GNU General Public License
//     along with this program.  If not, see <http://www.gnu.org/licenses/>.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Aaru.Core.Media;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Media;

/// <summary>Standard MIDI Files written from CD+MIDI pack data</summary>
[TestFixture]
[Category("Unit")]
public class MidiFileWriterTests
{
    /// <summary>Parses a format 0 file into its events, with absolute ticks</summary>
    static List<(long tick, byte[] data)> Parse(byte[] file)
    {
        Encoding.ASCII.GetString(file, 0, 4).Should().Be("MThd");
        BinaryPrimitives.ReadUInt32BigEndian(file.AsSpan(4)).Should().Be(6);
        BinaryPrimitives.ReadUInt16BigEndian(file.AsSpan(8)).Should().Be(0);
        BinaryPrimitives.ReadUInt16BigEndian(file.AsSpan(10)).Should().Be(1);
        BinaryPrimitives.ReadUInt16BigEndian(file.AsSpan(12)).Should().Be(MidiFileWriter.DIVISION);
        Encoding.ASCII.GetString(file, 14, 4).Should().Be("MTrk");

        var length = (int)BinaryPrimitives.ReadUInt32BigEndian(file.AsSpan(18));
        (22 + length).Should().Be(file.Length);

        List<(long tick, byte[] data)> events = [];
        var                            i      = 22;
        long                           tick   = 0;

        while(i < file.Length)
        {
            tick += ReadVariable(file, ref i);
            int start = i;

            switch(file[i])
            {
                case 0xFF:
                {
                    i += 2;
                    long metaLength = ReadVariable(file, ref i);
                    i += (int)metaLength;

                    break;
                }
                case 0xF0:
                {
                    i++;
                    long sysexLength = ReadVariable(file, ref i);
                    i += (int)sysexLength;

                    break;
                }
                default:
                    i += (file[i] & 0xF0) is 0xC0 or 0xD0 ? 2 : 3;

                    break;
            }

            events.Add((tick, file[start..i]));
        }

        return events;
    }

    static long ReadVariable(byte[] data, ref int i)
    {
        long value = 0;

        while(true)
        {
            byte b = data[i++];
            value = (value << 7) | (b & 0x7Fu);

            if((b & 0x80) == 0) return value;
        }
    }

    [Test]
    public void WritesTempoEventsAndEnd()
    {
        var stream = new MemoryStream();
        var writer = new MidiFileWriter(stream);

        writer.WritePack(10,  [0x90, 0x3C, 0x40]);
        writer.WritePack(300, [0x80, 0x3C, 0x00, 0xC1, 0x05]);
        writer.Close(1000);

        List<(long tick, byte[] data)> events = Parse(stream.ToArray());

        events[0].data.Should().Equal(0xFF, 0x51, 3, 0x07, 0xA1, 0x20);
        events[1].tick.Should().Be(10);
        events[1].data.Should().Equal(0x90, 0x3C, 0x40);
        events[2].tick.Should().Be(300);
        events[2].data.Should().Equal(0x80, 0x3C, 0x00);
        events[3].tick.Should().Be(300);
        events[3].data.Should().Equal(0xC1, 0x05);
        events[4].tick.Should().Be(1000);
        events[4].data.Should().Equal(0xFF, 0x2F, 0);
        writer.Events.Should().Be(3);
    }

    [Test]
    public void ExpandsRunningStatusAndCompletesMessagesInLaterPacks()
    {
        var stream = new MemoryStream();
        var writer = new MidiFileWriter(stream);

        // Running status within a pack, and a message whose last byte comes in the next pack
        writer.WritePack(1, [0x91, 0x40, 0x50, 0x41, 0x51, 0x42]);
        writer.WritePack(2, [0x52, 0x43, 0x53]);
        writer.Close(2);

        List<(long tick, byte[] data)> events = Parse(stream.ToArray());

        events[1].data.Should().Equal(0x91, 0x40, 0x50);
        events[2].data.Should().Equal(0x91, 0x41, 0x51);
        events[3].tick.Should().Be(2);
        events[3].data.Should().Equal(0x91, 0x42, 0x52);
        events[4].data.Should().Equal(0x91, 0x43, 0x53);
    }

    [Test]
    public void KeepsSysExAcrossPacksAndDropsRealTimeAndSystemCommon()
    {
        var stream = new MemoryStream();
        var writer = new MidiFileWriter(stream);

        writer.WritePack(5, [0xFA, 0xF8, 0xF0, 0x7E, 0x7F, 0xF8, 0x09]);
        writer.WritePack(6, [0x01, 0xF7, 0xF2, 0x10, 0x20, 0x90, 0x30, 0xF8, 0x40]);
        writer.Close(6);

        List<(long tick, byte[] data)> events = Parse(stream.ToArray());

        events.Should().HaveCount(4);
        events[1].tick.Should().Be(6);
        events[1].data.Should().Equal(0xF0, 5, 0x7E, 0x7F, 0x09, 0x01, 0xF7);
        events[2].data.Should().Equal(0x90, 0x30, 0x40);
        writer.Events.Should().Be(2);
    }

    [Test]
    public void DropsDataWithoutStatus()
    {
        var stream = new MemoryStream();
        var writer = new MidiFileWriter(stream);

        writer.WritePack(0, [0x40, 0x50, 0xC2, 0x07, 0x08]);
        writer.Close(0);

        List<(long tick, byte[] data)> events = Parse(stream.ToArray());

        events[1].data.Should().Equal(0xC2, 0x07);
        events[2].data.Should().Equal(0xC2, 0x08);
        events.Should().HaveCount(4);
    }

    [Test]
    public void WritesLongDeltaTimes()
    {
        var stream = new MemoryStream();
        var writer = new MidiFileWriter(stream);

        // 80 minutes of packs needs a 4 byte variable length quantity
        writer.WritePack(1_440_000, [0x90, 0x3C, 0x40]);
        writer.Close(1_440_000);

        Parse(stream.ToArray())[1].tick.Should().Be(1_440_000);
    }
}