// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : RemoteFloppyBoardOpenerTests.cs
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
using Aaru.Core.Devices.FloppyBoards;
using Aaru.Devices.Greaseweazle;
using Aaru.Devices.Remote;
using Aaru.Localization;
using Aaru.Settings;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Devices.RemoteFloppy;

/// <summary>Whoever uses a board in a test: what they are told is kept, and they answer as told to</summary>
sealed class RecordingBoardUser : IFloppyBoardUser
{
    /// <summary>What they answer to questions</summary>
    public bool Answer { get; init; }

    /// <summary>What they were told</summary>
    public List<string> Told { get; } = [];

    /// <summary>What went wrong, as they were told</summary>
    public List<string> Errors { get; } = [];

    /// <summary>What they were asked</summary>
    public List<string> Asked { get; } = [];

    /// <inheritdoc />
    public void Status(string markup) => Told.Add(markup);

    /// <inheritdoc />
    public void Error(string markup) => Errors.Add(markup);

    /// <inheritdoc />
    public bool Confirm(string question)
    {
        Asked.Add(question);

        return Answer;
    }

    /// <inheritdoc />
    public void Busy(string markup, Action work)
    {
        Told.Add(markup);
        work();
    }

    /// <inheritdoc />
    public int ChooseDrive(byte[] units) => -1;
}

/// <summary>Boards on a server are opened as the local openers open local boards</summary>
[TestFixture]
public class RemoteFloppyBoardOpenerTests
{
    const string SERIAL = "0123456789ABCDEF";

    DicSettings _saved;

    // Nothing here may save the user's settings: Ma'at's serial number is set, and boards are confirmed beforehand
    [SetUp]
    public void SetUp()
    {
        _saved = Aaru.Settings.Settings.Current;

        Aaru.Settings.Settings.Current = new DicSettings
        {
            MaatSerial    = SERIAL,
            KryoFluxPorts = []
        };
    }

    [TearDown]
    public void TearDown() => Aaru.Settings.Settings.Current = _saved;

    static FakeAaruRemote KryoFlux(Func<int, AaruFloppyBoardState> stateAtList, uint chipId = 0x270B0941)
    {
        FakeAaruRemote server = new();

        server.Boards.Add(new FakeRemoteBoard
        {
            Path        = "/dev/ttyACM0",
            UsbPort     = "1-1.2",
            Type        = AaruFloppyBoardType.KryoFlux,
            Serial      = "",
            StateAtList = stateAtList,
            ChipId      = chipId,
            AfterUpload = static () => new Connection(new FakeGreaseweazle())
        });

        return server;
    }

    static void Confirm(FakeAaruRemote server)
    {
        Aaru.Settings.Settings.Current.KryoFluxPorts =
            [RemoteFloppyBoardOpener.ConfirmationKey(server.Authority, "1-1.2")];
    }

    [Test]
    public void A_kryoflux_on_the_official_firmware_is_reset_and_gets_maat()
    {
        // The official firmware for the first two looks, then the boot ROM, as after the user presses RESET
        using FakeAaruRemote server = KryoFlux(static list => list < 2
                                                                  ? AaruFloppyBoardState.OfficialFirmware
                                                                  : AaruFloppyBoardState.BootRom);

        Confirm(server);

        RemoteFloppyBoardDescriptor found = RemoteFloppyBoards.Find(server.Uri("/dev/ttyACM0")).Value;
        found.Entry.Fixed.state.Should().Be(AaruFloppyBoardState.OfficialFirmware);

        RecordingBoardUser user = new();

        RemoteFloppyBoardOpener.Open(found, user, out RemoteFloppyBoard board).Should().Be(ErrorNumber.NoError);

        using(board)
        {
            user.Errors.Should().BeEmpty();
            user.Told.Should().Contain(UI.KryoFlux_runs_official_firmware_remote_WithMarkup)
                .And.Contain(UI.Loading_Maat_into_KryoFlux_board_WithMarkup);

            user.Asked.Should().BeEmpty();

            // Ma'at runs on a new port, with the serial number Aaru wrote into its image
            board.Entry.Fixed.state.Should().Be(AaruFloppyBoardState.Ready);
            board.Path.Should().Be(server.Uri("/dev/ttyACM1"));
            board.UsbPort.Should().Be("1-1.2");
            board.Entry.Get(RemoteFloppyBoardEntry.KEY_USB_SERIAL).Should().Be(SERIAL);

            server.Lists.Should().BeGreaterThanOrEqualTo(3);
            server.Received.Should().ContainInOrder(AaruPacketType.CommandFloppyOpen,
                                                    AaruPacketType.CommandFloppyIdentifyBootRom,
                                                    AaruPacketType.CommandFloppyUploadFirmware);
        }
    }

    [Test]
    public void A_kryoflux_never_confirmed_is_asked_about_and_left_alone_if_refused()
    {
        using FakeAaruRemote server = KryoFlux(static _ => AaruFloppyBoardState.BootRom);

        RecordingBoardUser user = new()
        {
            Answer = false
        };

        RemoteFloppyBoardOpener.Open(RemoteFloppyBoards.Find(server.Uri("/dev/ttyACM0")).Value, user,
                                     out RemoteFloppyBoard board).Should().Be(ErrorNumber.CannotOpenDevice);

        board.Should().BeNull();
        user.Asked.Should().Equal(UI.Is_this_a_KryoFlux_load_Maat_Q);

        // The question names the board by the server and its USB port there, never as a local port
        user.Told.Should()
            .Contain(string.Format(UI.Possible_KryoFlux_on_port_0_warning_WithMarkup,
                                   $"aaru://{server.Authority}/1-1.2"))
            .And.Contain(UI.Maat_was_not_loaded_WithMarkup);

        server.Received.Should().NotContain(AaruPacketType.CommandFloppyUploadFirmware);
        Aaru.Settings.Settings.Current.KryoFluxPorts.Should().BeEmpty();
    }

    [Test]
    public void A_board_with_another_chip_gets_no_maat()
    {
        using FakeAaruRemote server = KryoFlux(static _ => AaruFloppyBoardState.BootRom, 0x27080340);

        Confirm(server);

        RecordingBoardUser user = new();

        RemoteFloppyBoardOpener.Open(RemoteFloppyBoards.Find(server.Uri("/dev/ttyACM0")).Value, user, out _).Should()
                               .Be(ErrorNumber.CannotOpenDevice);

        user.Errors.Should().Equal(string.Format(UI.Not_a_KryoFlux_chip_ID_0_WithMarkup, "27080340"));
        server.Received.Should().NotContain(AaruPacketType.CommandFloppyUploadFirmware);
    }

    [Test]
    public void A_boot_rom_held_by_another_driver_is_explained()
    {
        using FakeAaruRemote server = KryoFlux(static _ => AaruFloppyBoardState.HeldByDriver);

        RecordingBoardUser user = new();

        RemoteFloppyBoardOpener.Open(RemoteFloppyBoards.Find(server.Uri("/dev/ttyACM0")).Value, user, out _).Should()
                               .Be(ErrorNumber.CannotOpenDevice);

        // The server runs Linux: not the Windows explanation
        user.Errors.Should().Equal(UI.KryoFlux_boot_ROM_held_by_another_driver_WithMarkup);
        server.Received.Should().NotContain(AaruPacketType.CommandFloppyOpen);
    }

    [TestCase(AaruFloppyBoardState.Bootloader)]
    [TestCase(AaruFloppyBoardState.FirmwareUnsupported)]
    public void A_greaseweazle_the_server_can_not_drive_is_refused(AaruFloppyBoardState state)
    {
        using FakeAaruRemote server = new();

        server.Boards.Add(new FakeRemoteBoard
        {
            Create = static () => new Connection(new FakeGreaseweazle()),
            Fixed = f =>
            {
                f.state = state;

                return f;
            }
        });

        RecordingBoardUser user = new();

        RemoteFloppyBoardOpener.Open(RemoteFloppyBoards.Find(server.Uri("/dev/ttyACM0")).Value, user,
                                     out RemoteFloppyBoard board).Should().Be(ErrorNumber.NoError);

        using(board)
        {
            RemoteFloppyBoardOpener.IsUsable(board, user).Should().BeFalse();

            user.Errors.Should()
                .Equal(state == AaruFloppyBoardState.Bootloader
                           ? UI.Greaseweazle_in_bootloader_WithMarkup
                           : string.Format(UI.Greaseweazle_firmware_0_too_old_WithMarkup, "1.6"));
        }
    }

    [Test]
    public void A_ready_greaseweazle_opens_as_it_is()
    {
        using FakeAaruRemote server = new();

        server.Boards.Add(new FakeRemoteBoard
        {
            Create = static () => new Connection(new FakeGreaseweazle())
        });

        RecordingBoardUser user = new();

        RemoteFloppyBoardOpener.Open(RemoteFloppyBoards.Find(server.Uri("/dev/ttyACM0")).Value, user,
                                     out RemoteFloppyBoard board).Should().Be(ErrorNumber.NoError);

        using(board)
        {
            RemoteFloppyBoardOpener.IsUsable(board, user).Should().BeTrue();
            user.Errors.Should().BeEmpty();
            user.Told.Should().BeEmpty();
        }
    }
}