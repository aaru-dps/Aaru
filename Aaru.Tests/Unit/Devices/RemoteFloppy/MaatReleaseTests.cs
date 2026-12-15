// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : MaatReleaseTests.cs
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
using Aaru.Core.Devices.KryoFlux;
using Aaru.Devices.Greaseweazle;
using Aaru.Devices.Remote;
using FluentAssertions;
using NUnit.Framework;
using SuperCardProConnection = Aaru.Devices.SuperCardPro.Connection;

namespace Aaru.Tests.Unit.Devices.RemoteFloppy;

/// <summary>Ma'at is released through whatever board it runs on</summary>
[TestFixture]
public class MaatReleaseTests
{
    [Test]
    public void A_remote_board_is_released_by_the_server()
    {
        FakeGreaseweazle     port   = new();
        using FakeAaruRemote server = new();

        server.Boards.Add(new FakeRemoteBoard
        {
            Create = () => new Connection(port)
        });

        RemoteFloppyBoard.Open(server.Uri("/dev/ttyACM0"), AaruFloppyBoardType.Any, out RemoteFloppyBoard board, out _)
                         .Should().Be(ErrorNumber.NoError);

        using(board)
        {
            // A Greaseweazle refuses to leave its firmware for Ma'at's boot ROM, and the refusal comes back
            Maat.Release(board).Should().Be(ErrorNumber.InOutError);
        }

        server.Operations.Should().Contain(AaruFloppyOperation.ReleaseFirmware);
        port.Received.Should().Contain(Command.SwitchFirmwareMode);
    }

    [Test]
    public void A_local_connection_is_released_as_before()
    {
        IFloppyBoard connection = new Connection(new FakeGreaseweazle());

        Maat.Release(connection).Should().Be(ErrorNumber.InOutError);
    }

    [Test]
    public void A_board_that_does_not_run_maat_is_not_released()
    {
        IFloppyBoard superCardPro = new SuperCardProConnection(new FakeSuperCardPro());

        Maat.Release(superCardPro).Should().Be(ErrorNumber.NotSupported);
    }
}