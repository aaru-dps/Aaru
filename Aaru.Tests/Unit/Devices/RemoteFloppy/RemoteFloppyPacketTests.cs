// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : RemoteFloppyPacketTests.cs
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

using Aaru.Devices.Remote;
using FluentAssertions;
using NUnit.Framework;
using Marshal = Aaru.Helpers.Marshal;
using RemoteConsts = Aaru.Devices.Remote.Consts;

namespace Aaru.Tests.Unit.Devices.RemoteFloppy;

/// <summary>The floppy board packets have the sizes the protocol gives them</summary>
[TestFixture]
public class RemoteFloppyPacketTests
{
    [Test]
    public void Packets_have_the_protocol_sizes()
    {
        Marshal.SizeOf<AaruPacketHeader>().Should().Be(16);
        Marshal.SizeOf<AaruPacketCmdListFloppyBoards>().Should().Be(20);
        Marshal.SizeOf<AaruPacketResListFloppyBoards>().Should().Be(20);
        Marshal.SizeOf<AaruFloppyBoardFixed>().Should().Be(RemoteConsts.FLOPPY_ENTRY_SIZE);
        Marshal.SizeOf<AaruPacketCmdFloppyOpen>().Should().Be(1044);
        Marshal.SizeOf<AaruPacketResFloppyInfo>().Should().Be(20);
        Marshal.SizeOf<AaruPacketCmdFloppy>().Should().Be(28);
        Marshal.SizeOf<AaruPacketResFloppy>().Should().Be(36);
        Marshal.SizeOf<AaruPacketCmdFloppyReadFlux>().Should().Be(28);
        Marshal.SizeOf<AaruPacketResFloppyReadFluxProgress>().Should().Be(32);
        Marshal.SizeOf<AaruPacketResFloppyReadFlux>().Should().Be(48);
        Marshal.SizeOf<AaruPacketCmdFloppyIdentifyBootRom>().Should().Be(20);
        Marshal.SizeOf<AaruPacketResFloppyIdentifyBootRom>().Should().Be(92);
        Marshal.SizeOf<AaruPacketCmdFloppyUploadFirmware>().Should().Be(32);
        Marshal.SizeOf<AaruPacketResFloppyUploadFirmware>().Should().Be(88);
    }

    [Test]
    public void The_fixed_entry_has_its_fields_at_the_protocol_offsets()
    {
        AaruFloppyBoardFixed entry = new()
        {
            path             = "/dev/ttyACM0",
            usb_port         = "1-1.2",
            board_type       = AaruFloppyBoardType.Greaseweazle,
            state            = AaruFloppyBoardState.Ready,
            queried          = 1,
            capabilities     = AaruFloppyCapabilities.ReadByTicks | AaruFloppyCapabilities.ShugartBus,
            sample_frequency = 72000000,
            packed_widths    = 0x70,
            packed_encoding  = 1,
            packed_width     = 6,
            packed_max_base  = 0x1234,
            packed_base      = 0x0102,
            kv_len           = 2
        };

        byte[] bytes = Marshal.StructureToByteArrayLittleEndian(entry);

        bytes[0].Should().Be((byte)'/');
        bytes[1024].Should().Be((byte)'1');
        bytes[1280].Should().Be(2);
        bytes[1281].Should().Be(1);
        bytes[1282].Should().Be(1);
        bytes[1284].Should().Be(0x22);
        bytes[1288].Should().Be(0x00);
        bytes[1289].Should().Be(0xA2);
        bytes[1290].Should().Be(0x4A);
        bytes[1291].Should().Be(0x04);
        bytes[1292].Should().Be(0x70);
        bytes[1293].Should().Be(1);
        bytes[1294].Should().Be(6);
        bytes[1296].Should().Be(0x34);
        bytes[1297].Should().Be(0x12);
        bytes[1298].Should().Be(0x02);
        bytes[1300].Should().Be(2);
    }
}