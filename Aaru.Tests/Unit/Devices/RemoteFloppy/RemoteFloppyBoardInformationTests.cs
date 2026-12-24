// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : RemoteFloppyBoardInformationTests.cs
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
using System.Linq;
using Aaru.CommonTypes.Enums;
using Aaru.Core.Devices.FloppyBoards;
using Aaru.Devices.Greaseweazle;
using Aaru.Devices.Remote;
using Aaru.Localization;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Devices.RemoteFloppy;

/// <summary>A board on a server is described by one table, from whatever keys the server sends</summary>
[TestFixture]
public class RemoteFloppyBoardInformationTests
{
    [Test]
    public void Standard_keys_get_labels_and_the_rest_keep_their_names_and_order()
    {
        using FakeAaruRemote server = new();

        server.Boards.Add(new FakeRemoteBoard
        {
            Create = static () => new Connection(new FakeGreaseweazle())
        });

        RemoteFloppyBoard.Open(server.Uri("/dev/ttyACM0"), AaruFloppyBoardType.Any, out RemoteFloppyBoard board, out _)
                         .Should().Be(ErrorNumber.NoError);

        using(board)
        {
            RemoteFloppyBoardInformation.Title(board).Should().Be(UI.Title_Greaseweazle_board);

            List<(string Label, string Value)> rows = RemoteFloppyBoardInformation.Rows(board);

            rows.Should().ContainInOrder((UI.Title_Path, server.Uri("/dev/ttyACM0")),
                                         (UI.Title_USB_port, "1-1.2"),
                                         (UI.Title_Vendor_ID, "0x1209"),
                                         (UI.Title_Serial_number, "GW0123"),
                                         (UI.Title_USB_speed, UI.Usb_high_speed),
                                         (UI.Title_Firmware, "Greaseweazle 1.6"),
                                         (UI.Title_Greaseweazle_model, Models.Name(7, 7)),
                                         (UI.Title_Flux_buffer, "128 KiB"),
                                         (UI.Title_Sample_clock, $"{72:F6} MHz"),
                                         (UI.Title_Packed_flux_encoding, UI.Not_supported),
                                         ("gw.hw_model", "7"),
                                         ("gw.hw_submodel", "7"),
                                         ("gw.max_command", "22"),
                                         ("server.serial_port", "/dev/ttyACM0"));

            // Informational alone, as locally
            rows.Select(static r => r.Label).Should().NotContain(RemoteFloppyBoardEntry.KEY_DRIVES_MAX);

            rows[^1].Label.Should().Be(UI.Title_Remote);
            rows[^1].Value.Should().Contain("aaruremote 2.0").And.Contain("Linux");
        }
    }

    [Test]
    public void A_board_that_has_not_been_asked_shows_no_sample_clock()
    {
        using FakeAaruRemote server = new();

        server.Boards.Add(new FakeRemoteBoard
        {
            Type        = AaruFloppyBoardType.KryoFlux,
            StateAtList = static _ => AaruFloppyBoardState.BootRom
        });

        RemoteFloppyBoard.Open(server.Uri("/dev/ttyACM0"), AaruFloppyBoardType.Any, out RemoteFloppyBoard board, out _)
                         .Should().Be(ErrorNumber.NoError);

        using(board)
        {
            RemoteFloppyBoardInformation.Title(board).Should().Be(UI.Title_KryoFlux_board);

            List<(string Label, string Value)> rows = RemoteFloppyBoardInformation.Rows(board);

            rows.Should().Contain((UI.Title_Firmware, "SAM-BA boot ROM"));
            rows.Select(static r => r.Label).Should().NotContain(UI.Title_Sample_clock);
        }
    }
}