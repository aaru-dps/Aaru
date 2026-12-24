// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : RemoteFloppyBoardsTests.cs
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

using System.Linq;
using Aaru.CommonTypes.Enums;
using Aaru.Devices;
using Aaru.Devices.Greaseweazle;
using Aaru.Devices.Remote;
using FluentAssertions;
using NUnit.Framework;
using SuperCardProBoards = Aaru.Devices.SuperCardPro.SuperCardProBoards;
using SuperCardProConnection = Aaru.Devices.SuperCardPro.Connection;

namespace Aaru.Tests.Unit.Devices.RemoteFloppy;

/// <summary>Floppy boards on a server are listed and found as local ones are</summary>
[TestFixture]
public class RemoteFloppyBoardsTests
{
    static FakeAaruRemote Server()
    {
        FakeAaruRemote server = new();

        server.Boards.Add(new FakeRemoteBoard
        {
            Create = static () => new Connection(new FakeGreaseweazle())
        });

        server.Boards.Add(new FakeRemoteBoard
        {
            Path   = "/dev/ttyUSB0",
            Type   = AaruFloppyBoardType.SuperCardPro,
            Serial = "SCP-JIM",
            Create = static () => new SuperCardProConnection(new FakeSuperCardPro())
        });

        server.Boards.Add(new FakeRemoteBoard
        {
            Path    = "usb:3-2",
            UsbPort = "3-2",
            Type    = AaruFloppyBoardType.KryoFlux,
            State   = AaruFloppyBoardState.OfficialFirmware,
            Serial  = ""
        });

        return server;
    }

    [Test]
    public void Boards_are_rows_as_local_boards_are()
    {
        using FakeAaruRemote server = Server();

        DeviceInfo[] rows = Aaru.Devices.Device.ListDevices(out bool isRemote, out _, out _, out _, out _, out _,
                                                            $"aaru://{server.Authority}");

        isRemote.Should().BeTrue();
        rows.Should().HaveCount(3);

        Connection local = new(new FakeGreaseweazle());
        local.GetFirmwareInfo(out FirmwareInfo firmware);

        rows[0].Path.Should().Be(server.Uri("/dev/ttyACM0"));
        rows[0].Vendor.Should().Be("Greaseweazle");
        rows[0].Model.Should().Be(GreaseweazleBoards.Describe(firmware));
        rows[0].Serial.Should().Be("GW0123");
        rows[0].Bus.Should().Be("USB");
        rows[0].Supported.Should().BeTrue();

        rows[1].Path.Should().Be(server.Uri("/dev/ttyUSB0"));
        rows[1].Vendor.Should().Be("SuperCard Pro");
        rows[1].Model.Should().Be(SuperCardProBoards.Describe(0x10, 0x13));
        rows[1].Supported.Should().BeTrue();

        rows[2].Path.Should().Be(server.Uri("usb:3-2"));
        rows[2].Vendor.Should().Be("KryoFlux");
        rows[2].Model.Should().Be(FloppyBoardDescriptions.KryoFlux(Aaru.Devices.KryoFlux.BoardState.OfficialFirmware));
        rows[2].Supported.Should().BeFalse();
    }

    [Test]
    public void A_server_of_protocol_2_lists_no_board()
    {
        using FakeAaruRemote server = new(2);
        server.Boards.Add(new FakeRemoteBoard());

        Aaru.Devices.Device.ListDevices(out _, out _, out _, out _, out _, out _, $"aaru://{server.Authority}")
            .Should().BeEmpty();

        server.Received.Should().NotContain(AaruPacketType.CommandListFloppyBoards);
    }

    [Test]
    public void A_greaseweazle_the_server_can_not_drive_is_not_supported()
    {
        using FakeAaruRemote server = new();

        server.Boards.Add(new FakeRemoteBoard
        {
            Create = static () => new Connection(new FakeGreaseweazle()),
            Fixed = static f =>
            {
                f.state = AaruFloppyBoardState.FirmwareUnsupported;

                return f;
            }
        });

        RemoteFloppyBoards.List($"aaru://{server.Authority}", true, out RemoteFloppyBoardEntry[] boards).Should()
                          .Be(ErrorNumber.NoError);

        DeviceInfo row = RemoteFloppyBoards.Row(boards.Single(), server.Authority);

        row.Supported.Should().BeFalse();
        row.Model.Should().Contain("1.6");
    }

    [Test]
    public void Boards_are_found_by_their_uri_without_asking_them()
    {
        using FakeAaruRemote server = Server();

        RemoteFloppyBoardDescriptor? found = RemoteFloppyBoards.Find(server.Uri("/dev/ttyUSB0"));

        found.Should().NotBeNull();
        found.Value.Uri.Should().Be(server.Uri("/dev/ttyUSB0"));
        found.Value.Entry.Fixed.board_type.Should().Be(AaruFloppyBoardType.SuperCardPro);
        found.Value.Entry.Fixed.queried.Should().Be(0);
        found.Value.ServerOperatingSystem.Should().Be("Linux");

        RemoteFloppyBoards.Find(server.Uri("usb:3-2")).Should().NotBeNull();
        RemoteFloppyBoards.Find(server.Uri("/dev/sda")).Should().BeNull();
        RemoteFloppyBoards.Find("/dev/ttyACM0").Should().BeNull();
    }

    [Test]
    public void A_server_of_protocol_2_finds_no_board()
    {
        using FakeAaruRemote server = new(2);
        server.Boards.Add(new FakeRemoteBoard());

        RemoteFloppyBoards.Find(server.Uri("/dev/ttyACM0")).Should().BeNull();
    }

    [TestCase("aaru://host/dev/ttyACM0", "/dev/ttyACM0")]
    [TestCase("aaru://host:6667/dev/cu.usbmodem1101", "/dev/cu.usbmodem1101")]
    [TestCase("aaru://host/COM5", "COM5")]
    [TestCase("aaru://host/usb:1-1.2", "usb:1-1.2")]
    public void Uris_split_into_server_and_path(string uri, string path)
    {
        RemoteFloppyBoards.TryParseUri(uri, out System.Uri aaruUri, out string parsed).Should().BeTrue();
        parsed.Should().Be(path);
        RemoteFloppyBoards.BoardUri(aaruUri.Authority, parsed).Should().Be(uri);
    }
}