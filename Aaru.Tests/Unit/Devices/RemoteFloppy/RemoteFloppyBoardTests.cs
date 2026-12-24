// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : RemoteFloppyBoardTests.cs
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

using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Aaru.CommonTypes.Enums;
using Aaru.Core.Devices.KryoFlux;
using Aaru.Devices.Greaseweazle;
using Aaru.Devices.Remote;
using FluentAssertions;
using NUnit.Framework;
using Remote = Aaru.Devices.Remote.Remote;
using SuperCardProConnection = Aaru.Devices.SuperCardPro.Connection;

namespace Aaru.Tests.Unit.Devices.RemoteFloppy;

/// <summary>A floppy board through aaruremote behaves as the same board does locally</summary>
[TestFixture]
public class RemoteFloppyBoardTests
{
    static FakeAaruRemote Greaseweazle(out FakeGreaseweazle port)
    {
        FakeGreaseweazle fake   = new();
        FakeAaruRemote   server = new();

        server.Boards.Add(new FakeRemoteBoard
        {
            Create = () => new Connection(fake)
        });

        port = fake;

        return server;
    }

    static RemoteFloppyBoard Open(FakeAaruRemote server, string path = "/dev/ttyACM0")
    {
        RemoteFloppyBoard.Open(server.Uri(path), AaruFloppyBoardType.Any, out RemoteFloppyBoard board, out _).Should()
                         .Be(ErrorNumber.NoError);

        return board;
    }

    [Test]
    public void A_server_of_protocol_2_is_sent_no_floppy_packet()
    {
        using FakeAaruRemote server = new(2);
        server.Boards.Add(new FakeRemoteBoard());

        using(Remote remote = new(new System.Uri($"aaru://{server.Authority}")))
        {
            remote.ServerProtocolVersion.Should().Be(2);
            remote.SupportsFloppyBoards.Should().BeFalse();
            remote.ListFloppyBoards(true, out RemoteFloppyBoardEntry[] boards).Should().Be(ErrorNumber.NotImplemented);
            boards.Should().BeEmpty();
        }

        RemoteFloppyBoard.Open(server.Uri("/dev/ttyACM0"), AaruFloppyBoardType.Any, out RemoteFloppyBoard board,
                               out _).Should().Be(ErrorNumber.NotImplemented);

        board.Should().BeNull();
        server.Received.Should().BeEmpty();
    }

    [Test]
    public void Opening_gives_the_board_from_its_answer_alone()
    {
        using FakeAaruRemote server = Greaseweazle(out _);
        using RemoteFloppyBoard board = Open(server);

        board.Entry.Fixed.board_type.Should().Be(AaruFloppyBoardType.Greaseweazle);
        board.Entry.Fixed.state.Should().Be(AaruFloppyBoardState.Ready);
        board.Entry.Get(RemoteFloppyBoardEntry.KEY_FIRMWARE_NAME).Should().Be("Greaseweazle");
        board.Entry.Get(RemoteFloppyBoardEntry.KEY_FIRMWARE_VERSION).Should().Be("1.6");
        board.Path.Should().Be(server.Uri("/dev/ttyACM0"));
        board.UsbPort.Should().Be("1-1.2");

        board.GetSampleFrequency(out uint frequency).Should().Be(ErrorNumber.NoError);
        frequency.Should().Be(72000000);
        board.HasPackedEncoding().Should().BeFalse();
        board.Packing.Should().BeNull();

        // Nothing was asked after the open
        server.Operations.Should().BeEmpty();
    }

    [Test]
    public void Operations_reach_the_board_and_its_answers_come_back()
    {
        using FakeAaruRemote server = Greaseweazle(out FakeGreaseweazle port);
        using RemoteFloppyBoard board = Open(server);

        board.SetBusType(BusType.IbmPc, out Ack ack).Should().Be(ErrorNumber.NoError);
        ack.Should().Be(Ack.Okay);

        board.Select(2, out ack).Should().Be(ErrorNumber.NoError);
        ack.Should().Be(Ack.BadUnit);

        board.Select(1, out ack).Should().Be(ErrorNumber.NoError);
        ack.Should().Be(Ack.Okay);

        board.Seek(0, out ack).Should().Be(ErrorNumber.NoError);
        ack.Should().Be(Ack.NoTrack0);

        board.Select(0, out ack).Should().Be(ErrorNumber.NoError);
        board.Motor(0, true, out ack).Should().Be(ErrorNumber.NoError);
        board.Seek(200, out ack).Should().Be(ErrorNumber.NoError);
        ack.Should().Be(Ack.Okay);

        board.Head(1, out ack).Should().Be(ErrorNumber.NoError);
        board.SetPin(Pins.DENSITY, true, out ack).Should().Be(ErrorNumber.NoError);

        board.GetPin(Pins.WRITE_PROTECT, out bool high, out ack).Should().Be(ErrorNumber.NoError);
        high.Should().BeTrue();

        board.GetOverruns(out uint overruns).Should().Be(ErrorNumber.NoError);
        overruns.Should().Be(0);

        board.Resynchronise().Should().Be(ErrorNumber.NoError);
        board.Deselect().Should().Be(ErrorNumber.NoError);

        port.Received.Should()
            .ContainInOrder(Command.SetBusType, Command.Select, Command.Select, Command.Seek, Command.Select,
                            Command.Motor, Command.Seek, Command.Head, Command.SetPin, Command.GetPin, Command.GetInfo,
                            Command.Deselect);
    }

    [Test]
    public void Drives_are_probed_as_locally()
    {
        using FakeAaruRemote server = Greaseweazle(out FakeGreaseweazle port);
        using RemoteFloppyBoard board = Open(server);

        board.GetSampleFrequency(out uint frequency);

        DriveProbe[] remote = Drives.Probe(board, frequency);
        DriveProbe[] local  = Drives.Probe(new Connection(new FakeGreaseweazle()), 72000000);

        remote.Should().BeEquivalentTo(local);
        remote[0].Rpm.Should().BeApproximately(300, 0.001);
        port.Received.Should().NotContain(Command.SwitchFirmwareMode);
    }

    [Test]
    public void Flux_reads_bring_their_index_pulses_as_they_come()
    {
        using FakeAaruRemote server = Greaseweazle(out _);
        using RemoteFloppyBoard board = Open(server);

        board.Select(0, out _);

        List<int> came = [];

        board.ReadFlux(0, 4, out List<uint> flux, out List<ulong> pulses, out Ack status, came.Add).Should()
             .Be(ErrorNumber.NoError);

        status.Should().Be(Ack.Okay);

        // The server tells each time the board's driver does: here once, as the fake board sends the whole stream
        // at once
        List<int>  localCame = [];
        Connection local     = new(new FakeGreaseweazle());
        local.Select(0, out _);
        local.ReadFlux(0, 4, out List<uint> localFlux, out List<ulong> localPulses, out _, localCame.Add);

        came.Should().Equal(localCame).And.EndWith(4);
        flux.Should().Equal(localFlux);
        pulses.Should().Equal(localPulses);
    }

    [Test]
    public void A_supercard_pro_reads_as_locally()
    {
        using FakeAaruRemote server = new();

        server.Boards.Add(new FakeRemoteBoard
        {
            Path   = "/dev/ttyUSB0",
            Type   = AaruFloppyBoardType.SuperCardPro,
            Serial = "SCP-JIM",
            Create = () => new SuperCardProConnection(new FakeSuperCardPro())
        });

        using RemoteFloppyBoard board = Open(server, "/dev/ttyUSB0");

        board.Entry.Get(RemoteFloppyBoardEntry.KEY_HARDWARE_VERSION).Should().Be("1.0");
        board.Entry.Get(RemoteFloppyBoardEntry.KEY_FIRMWARE_VERSION).Should().Be("1.3");
        board.GetSampleFrequency(out uint frequency);
        frequency.Should().Be(40000000);

        DriveProbe[] remote = Drives.Probe(board, frequency);
        DriveProbe[] local  = Drives.Probe(new SuperCardProConnection(new FakeSuperCardPro()), frequency);

        remote.Should().BeEquivalentTo(local);

        board.Select(0, out _);
        board.Motor(0, true, out _);

        // More revolutions than one read of the board holds: one progress packet for each
        List<int> came = [];

        board.ReadFlux(0, 8, out List<uint> flux, out List<ulong> pulses, out Ack status, came.Add).Should()
             .Be(ErrorNumber.NoError);

        status.Should().Be(Ack.Okay);

        List<int>              localCame = [];
        SuperCardProConnection direct    = new(new FakeSuperCardPro());
        direct.Select(0, out _);
        direct.Motor(0, true, out _);
        direct.ReadFlux(0, 8, out List<uint> localFlux, out List<ulong> localPulses, out _, localCame.Add);

        came.Should().HaveCountGreaterThan(1).And.Equal(localCame);
        flux.Should().Equal(localFlux);
        pulses.Should().Equal(localPulses);
    }

    [Test]
    public void Errors_of_the_server_become_aaru_errors()
    {
        using FakeAaruRemote server = Greaseweazle(out _);

        RemoteFloppyBoard.Open(server.Uri("/dev/ttyACM9"), AaruFloppyBoardType.Any, out RemoteFloppyBoard board,
                               out RemoteFloppyBoardEntry entry).Should().Be(ErrorNumber.NoSuchFile);

        board.Should().BeNull();
        entry.Fixed.path.Should().Be("/dev/ttyACM9");

        RemoteFloppyBoard.Open(server.Uri("/dev/ttyACM0"), AaruFloppyBoardType.SuperCardPro, out board, out _)
                         .Should().Be(ErrorNumber.InvalidArgument);

        using Remote remote = new(new System.Uri($"aaru://{server.Authority}"));

        // No board open
        remote.FloppyCommand(AaruFloppyOperation.Select, 0, 0, 0, 0, 0, out _, out _, out _).Should()
              .Be(ErrorNumber.BadFileNumber);

        // A command the server does not know
        server.Unknown.Add(AaruPacketType.CommandFloppyIdentifyBootRom);
        remote.FloppyIdentifyBootRom(out _, out _, out _).Should().Be(ErrorNumber.NotImplemented);
        remote.ConnectionLost.Should().BeFalse();
    }

    [Test]
    public void A_board_that_can_not_be_opened_is_described()
    {
        using FakeAaruRemote server = new();

        server.Boards.Add(new FakeRemoteBoard
        {
            Type  = AaruFloppyBoardType.KryoFlux,
            State = AaruFloppyBoardState.OfficialFirmware,
            Path  = "usb:1-1.2"
        });

        RemoteFloppyBoard.Open(server.Uri("usb:1-1.2"), AaruFloppyBoardType.Any, out RemoteFloppyBoard board,
                               out RemoteFloppyBoardEntry entry).Should().Be(ErrorNumber.Busy);

        board.Should().BeNull();
        entry.Fixed.state.Should().Be(AaruFloppyBoardState.OfficialFirmware);
        entry.Get(RemoteFloppyBoardEntry.KEY_FIRMWARE_NAME).Should().Be("KryoFlux official firmware");
    }

    [Test]
    public void Flux_that_does_not_add_up_drops_the_connection()
    {
        using FakeAaruRemote server = Greaseweazle(out _);
        using RemoteFloppyBoard board = Open(server);

        board.Select(0, out _);

        // One interval more than the data holds
        server.TamperFlux = static packet => packet[24]++;

        board.ReadFlux(0, 2, out _, out _, out _).Should().Be(ErrorNumber.InOutError);
        board.Remote.ConnectionLost.Should().BeTrue();
        board.Select(0, out _).Should().Be(ErrorNumber.InOutError);
    }

    [Test]
    public void Index_times_that_go_back_drop_the_connection()
    {
        using FakeAaruRemote server = Greaseweazle(out _);
        using RemoteFloppyBoard board = Open(server);

        board.Select(0, out _);

        // The second index before the first
        server.TamperFlux = static packet =>
        {
            for(int i = 0; i < 8; i++) packet[48 + 8 + i] = 0;

            packet[48] = 1;
        };

        board.ReadFlux(0, 2, out _, out _, out _).Should().Be(ErrorNumber.InOutError);
        board.Remote.ConnectionLost.Should().BeTrue();
    }

    [Test]
    public void A_server_that_stops_answering_is_given_up()
    {
        using FakeAaruRemote server = Greaseweazle(out _);
        using RemoteFloppyBoard board = Open(server);

        server.Silent.Add(AaruFloppyOperation.Head);

        Stopwatch waited = Stopwatch.StartNew();

        // The server is told to wait for the board 1 ms: the client waits 5 seconds more
        board.Remote.FloppyCommand(AaruFloppyOperation.Head, 0, 0, 0, 0, 1, out _, out _, out _).Should()
             .Be(ErrorNumber.InOutError);

        waited.ElapsedMilliseconds.Should().BeInRange(4500, 20000);
        board.Remote.ConnectionLost.Should().BeTrue();
    }

    [Test]
    public void Packing_comes_from_the_open_answer_and_follows_the_changes_accepted()
    {
        using FakeAaruRemote server = new();

        server.Boards.Add(new FakeRemoteBoard
        {
            Type          = AaruFloppyBoardType.KryoFlux,
            AcceptPacking = true,
            Create        = () => new Connection(new FakeGreaseweazle()),
            Fixed = static f =>
            {
                f.capabilities    |= AaruFloppyCapabilities.PackedEncoding;
                f.packed_widths   =  0x70;
                f.packed_max_base =  100;
                f.packed_encoding =  1;
                f.packed_width    =  6;
                f.packed_base     =  40;

                return f;
            }
        });

        using RemoteFloppyBoard board = Open(server);

        board.HasPackedEncoding().Should().BeTrue();
        board.Packing.Should().Be(((byte)6, (ushort)40));

        board.SetFluxEncoding((5, 30), out Ack ack).Should().Be(ErrorNumber.NoError);
        ack.Should().Be(Ack.Okay);
        board.Packing.Should().Be(((byte)5, (ushort)30));

        // A width or a base the board does not take is refused without asking it
        board.SetFluxEncoding((7, 30), out ack).Should().Be(ErrorNumber.NoError);
        ack.Should().Be(Ack.BadCommand);
        board.SetFluxEncoding((5, 101), out ack).Should().Be(ErrorNumber.NoError);
        ack.Should().Be(Ack.BadCommand);
        board.Packing.Should().Be(((byte)5, (ushort)30));

        board.SetFluxEncoding(null, out ack).Should().Be(ErrorNumber.NoError);
        board.Packing.Should().BeNull();

        server.Operations.Count(static o => o == AaruFloppyOperation.SetFluxEncoding).Should().Be(2);
    }

    [Test]
    public void A_board_without_packed_encoding_refuses_it_without_asking()
    {
        using FakeAaruRemote server = Greaseweazle(out _);
        using RemoteFloppyBoard board = Open(server);

        board.SetFluxEncoding((6, 40), out Ack ack).Should().Be(ErrorNumber.NoError);
        ack.Should().Be(Ack.BadCommand);
        board.Packing.Should().BeNull();
        server.Operations.Should().BeEmpty();
    }

    [Test]
    public void Disposing_closes_the_board()
    {
        using FakeAaruRemote server = Greaseweazle(out _);

        RemoteFloppyBoard board = Open(server);
        board.Dispose();

        server.Operations.Should().Equal(AaruFloppyOperation.Close);
        board.Remote.ConnectionLost.Should().BeFalse();
    }
}