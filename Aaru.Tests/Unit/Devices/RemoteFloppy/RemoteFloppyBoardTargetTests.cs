// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : RemoteFloppyBoardTargetTests.cs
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

using Aaru.CommonTypes.Enums;
using Aaru.Core.Devices.FloppyBoards;
using Aaru.Devices.Greaseweazle;
using Aaru.Devices.Remote;
using Aaru.Localization;
using FluentAssertions;
using NUnit.Framework;
using SuperCardProConnection = Aaru.Devices.SuperCardPro.Connection;

namespace Aaru.Tests.Unit.Devices.RemoteFloppy;

/// <summary>A floppy is dumped through a board on a server as through a local one</summary>
[TestFixture]
public class RemoteFloppyBoardTargetTests
{
    [Test]
    public void A_remote_greaseweazle_is_found_opened_and_told()
    {
        using FakeAaruRemote server = new();

        server.Boards.Add(new FakeRemoteBoard
        {
            Create = static () => new Connection(new FakeGreaseweazle())
        });

        FloppyBoardTarget? found = FloppyBoardTarget.Find(server.Uri("/dev/ttyACM0"));

        found.Should().NotBeNull();

        FloppyBoardTarget target = found.Value;

        target.Remote.Should().NotBeNull();
        target.RunsMaat.Should().BeFalse();
        target.UsingMarkup.Should().Be(UI.Using_Greaseweazle_device_WithMarkup);

        RecordingBoardUser user = new();

        target.Open(user, out string path, out IFloppyBoard board).Should().Be(ErrorNumber.NoError);

        using(board)
        {
            board.Should().BeOfType<RemoteFloppyBoard>();
            path.Should().Be(server.Uri("/dev/ttyACM0"));

            target.TellFirmware(board, user);
            user.Told.Should().Equal(string.Format(UI.Using_Greaseweazle_firmware_version_0_WithMarkup, "1.6"));

            // The drive holding a disk is chosen as locally
            FloppyDrives.Choose(board, user).Should().Be(0);
        }
    }

    [Test]
    public void A_remote_supercard_pro_tells_its_versions()
    {
        using FakeAaruRemote server = new();

        server.Boards.Add(new FakeRemoteBoard
        {
            Path   = "COM5",
            Type   = AaruFloppyBoardType.SuperCardPro,
            Create = static () => new SuperCardProConnection(new FakeSuperCardPro())
        });

        FloppyBoardTarget target = FloppyBoardTarget.Find(server.Uri("COM5")).Value;

        target.UsingMarkup.Should().Be(UI.Using_SuperCard_Pro_device_WithMarkup);

        RecordingBoardUser user = new();

        target.Open(user, out string path, out IFloppyBoard board).Should().Be(ErrorNumber.NoError);

        using(board)
        {
            path.Should().Be(server.Uri("COM5"));
            user.Told.Should().Equal(string.Format(UI.Using_SuperCard_Pro_hardware_0_firmware_1_WithMarkup, "1.0",
                                                   "1.3"));

            target.TellFirmware(board, user);
            user.Told.Should().HaveCount(1);
        }
    }

    [Test]
    public void A_remote_greaseweazle_the_server_can_not_drive_is_not_dumped_through()
    {
        using FakeAaruRemote server = new();

        server.Boards.Add(new FakeRemoteBoard
        {
            Create = static () => new Connection(new FakeGreaseweazle()),
            Fixed = static f =>
            {
                f.state = AaruFloppyBoardState.Bootloader;

                return f;
            }
        });

        RecordingBoardUser user = new();

        FloppyBoardTarget.Find(server.Uri("/dev/ttyACM0")).Value.Open(user, out _, out IFloppyBoard board).Should()
                         .Be(ErrorNumber.NotSupported);

        board.Should().BeNull();
        user.Errors.Should().Equal(UI.Greaseweazle_in_bootloader_WithMarkup);
        server.Operations.Should().Equal(AaruFloppyOperation.Close);
    }

    [Test]
    public void A_remote_kryoflux_runs_maat()
    {
        using FakeAaruRemote server = new();

        server.Boards.Add(new FakeRemoteBoard
        {
            Type   = AaruFloppyBoardType.KryoFlux,
            Create = static () => new Connection(new FakeGreaseweazle())
        });

        FloppyBoardTarget target = FloppyBoardTarget.Find(server.Uri("/dev/ttyACM0")).Value;

        target.RunsMaat.Should().BeTrue();
        target.UsingMarkup.Should().Be(UI.Using_KryoFlux_device_WithMarkup);
    }

    [Test]
    public void A_uri_naming_no_board_is_not_a_target()
    {
        using FakeAaruRemote server = new();

        FloppyBoardTarget.Find(server.Uri("/dev/sda")).Should().BeNull();
    }
}