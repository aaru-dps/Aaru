// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : GreaseweazleDrivesTests.cs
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
using System.Collections.Generic;
using Aaru.CommonTypes.Enums;
using Aaru.Core.Devices.KryoFlux;
using Aaru.Devices.Greaseweazle;
using Aaru.Devices.Serial;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Devices;

/// <summary>
///     A Greaseweazle answers as greaseweazle-firmware's src/floppy.c does: the commands of the protocol, and a bad
///     command for Ma'at's extensions
/// </summary>
sealed class FakeGreaseweazle : ISerialPort
{
    /// <summary>Ticks of a revolution at 300 rpm, sampled at 72 MHz</summary>
    public const uint REVOLUTION = 14400000;

    readonly Queue<byte> _answer = new();

    /// <summary>Units that find track 0: unit 0 only</summary>
    readonly bool[] _drives = [true, false];

    byte _unit = 0xFF;

    /// <summary>Commands received, in order</summary>
    public List<Command> Received { get; } = [];

    /// <inheritdoc />
    public string Path => "/dev/fake";

    /// <inheritdoc />
    public void Dispose() { }

    /// <inheritdoc />
    public ErrorNumber SetBaudRate(uint baudRate) => ErrorNumber.NoError;

    /// <inheritdoc />
    public ErrorNumber Read(byte[] buffer, int offset, int count, int timeout, out int read)
    {
        read = 0;

        while(read < count && _answer.Count > 0) buffer[offset + read++] = _answer.Dequeue();

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber Write(byte[] buffer, int offset, int count, int timeout)
    {
        Command command = (Command)buffer[offset];
        Received.Add(command);

        byte[] arguments = buffer.AsSpan(offset + 2, count - 2).ToArray();

        switch(command)
        {
            case Command.GetInfo when arguments[0] == (byte)InfoIndex.Firmware:
                Answer(command, Ack.Okay);

                // Firmware 1.6 of an F7 v3: 72 MHz, high speed USB, 128 KiB buffer
                foreach(byte b in (byte[])
                        [
                            1, 6, 1, 22, 0x00, 0xA2, 0x4A, 0x04, 7, 7, 1, 0, 0xD8, 0x00, 0x00, 0x01, 0x80, 0x00, 0, 0,
                            0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0
                        ])
                    _answer.Enqueue(b);

                break;
            case Command.GetInfo when arguments[0] == (byte)InfoIndex.Bandwidth:
                Answer(command, Ack.Okay);

                for(int i = 0; i < 32; i++) _answer.Enqueue(0);

                break;
            case Command.GetInfo:
            case Command.MaatSetFluxEncoding:
            case Command.SwitchFirmwareMode:
                Answer(command, Ack.BadCommand);

                break;
            case Command.Select:
                _unit = arguments[0];
                Answer(command, _unit < 2 ? Ack.Okay : Ack.BadUnit);

                break;
            case Command.Seek:
                Answer(command, _unit < 2 && _drives[_unit] ? Ack.Okay : Ack.NoTrack0);

                break;
            case Command.GetPin:
                Answer(command, Ack.Okay);
                _answer.Enqueue(1);

                break;
            case Command.ReadFlux:
                Answer(command, Ack.Okay);
                Stream(BitConverter.ToUInt16(arguments, 4));

                break;
            default:
                Answer(command, Ack.Okay);

                break;
        }

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber DiscardInput()
    {
        _answer.Clear();

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber Drain() => ErrorNumber.NoError;

    void Answer(Command command, Ack ack)
    {
        _answer.Enqueue((byte)command);
        _answer.Enqueue((byte)ack);
    }

    /// <summary>A flux stream of index pulses a revolution apart, a transition before each but the first</summary>
    void Stream(ushort indexes)
    {
        for(int i = 0; i < indexes; i++)
        {
            if(i > 0)
            {
                Opcode(2, REVOLUTION - 100);
                _answer.Enqueue(100);
            }

            Opcode(1, 0);
        }

        _answer.Enqueue(0);
    }

    void Opcode(byte op, uint n)
    {
        _answer.Enqueue(0xFF);
        _answer.Enqueue(op);
        _answer.Enqueue((byte)(1 | n << 1));
        _answer.Enqueue((byte)(1 | n >> 6));
        _answer.Enqueue((byte)(1 | n >> 13));
        _answer.Enqueue((byte)(1 | n >> 20));
    }
}

/// <summary>A Greaseweazle, which has none of Ma'at's extensions, is told apart and its drives probed</summary>
[TestFixture]
public class GreaseweazleDrivesTests
{
    [Test]
    public void A_greaseweazle_has_no_maat_extensions()
    {
        FakeGreaseweazle port       = new();
        Connection       connection = new(port);

        connection.GetFirmwareInfo(out FirmwareInfo firmware).Should().Be(ErrorNumber.NoError);
        Models.Name(firmware.HardwareModel, firmware.HardwareSubmodel).Should()
              .Be("Greaseweazle F7 v3 \"Thunderbolt\"");
        firmware.SampleFrequency.Should().Be(72000000);

        connection.GetMaatExtensions(out _).Should().BeFalse();

        connection.SetFluxEncoding((6, 40), out Ack ack).Should().Be(ErrorNumber.NoError);
        ack.Should().Be(Ack.BadCommand);
        connection.Packing.Should().BeNull();
    }

    [Test]
    public void Drives_are_probed_with_the_protocol_alone()
    {
        FakeGreaseweazle port       = new();
        Connection       connection = new(port);

        DriveProbe[] drives = Drives.Probe(connection, 72000000);

        drives.Should().HaveCount(2);
        drives[0].Answers.Should().BeTrue();
        drives[0].WriteProtected.Should().BeFalse();
        drives[0].Rpm.Should().BeApproximately(300, 0.001);
        drives[0].Overflowed.Should().BeFalse();
        drives[1].Answers.Should().BeFalse();

        // Nothing Ma'at's alone, and nothing that sends a Greaseweazle to its bootloader
        port.Received.Should().NotContain(Command.MaatSetFluxEncoding).And.NotContain(Command.SwitchFirmwareMode);
    }
}