// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : KryoFluxBoardsTests.cs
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


using System.IO;
using Aaru.Devices.KryoFlux;
using Aaru.Devices.Linux;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Devices;

/// <summary>KryoFlux boards are told from their USB descriptors in every state, as Linux's sysfs shows them</summary>
[TestFixture]
public class KryoFluxBoardsTests
{
    string _root;

    [SetUp]
    public void SetUp()
    {
        _root = Path.Combine(Path.GetTempPath(), "aaru-kryoflux-" + Path.GetRandomFileName());
        Directory.CreateDirectory(_root);
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_root, true);

    /// <summary>A USB device in a fake sysfs, with its serial port if it has one</summary>
    void Device(string port, string vendor, string product, string bcd, string productString, string serial,
                string tty, int bus = 3, int number = 25)
    {
        string device = Path.Combine(_root, "sys", port);
        Directory.CreateDirectory(device);

        File.WriteAllText(Path.Combine(device, "idVendor"),  vendor + "\n");
        File.WriteAllText(Path.Combine(device, "idProduct"), product + "\n");
        File.WriteAllText(Path.Combine(device, "bcdDevice"), bcd + "\n");
        File.WriteAllText(Path.Combine(device, "busnum"),    bus + "\n");
        File.WriteAllText(Path.Combine(device, "devnum"),    number + "\n");

        if(productString != null) File.WriteAllText(Path.Combine(device, "product"), productString + "\n");

        if(serial != null) File.WriteAllText(Path.Combine(device, "serial"), serial + "\n");

        if(tty != null) Directory.CreateDirectory(Path.Combine(device, port + ":1.0", "tty", tty));
    }

    Board[] List() => Boards.From(UsbDevices.GetList(Path.Combine(_root, "sys"), "/dev"));

    [Test]
    public void Maat_is_found_by_its_serial_port()
    {
        Device("3-9.3.2.3", "fefa", "0001", "0100", "Ma'at (gw-compat)", "0", "ttyACM0");

        List().Should().Equal(new Board("/dev/ttyACM0", BoardState.Maat, "0", "3-9.3.2.3", 0x0100));
    }

    [Test]
    public void Boot_rom_is_a_serial_port_with_no_strings()
    {
        Device("3-9.3.2.3", "03eb", "6124", "0110", null, null, "ttyACM1");

        List().Should().Equal(new Board("/dev/ttyACM1", BoardState.BootRom, "", "3-9.3.2.3", 0x0110));
    }

    [Test]
    public void Official_firmware_has_no_serial_port_and_is_named_by_its_usb_node()
    {
        Device("3-9.3.2.3", "03eb", "6124", "0100", "KryoFlux DiskSystem", "00000000", null, 3, 25);

        List().Should()
              .Equal(new Board("/dev/bus/usb/003/025", BoardState.OfficialFirmware, "", "3-9.3.2.3", 0x0100));
    }

    [Test]
    public void Boot_rom_without_serial_port_is_held_by_another_driver()
    {
        Device("3-9.3.2.3", "03eb", "6124", "0110", null, null, null, 3, 26);

        List().Should()
              .Equal(new Board("/dev/bus/usb/003/026", BoardState.BootRomHeldByDriver, "", "3-9.3.2.3", 0x0110));
    }

    [Test]
    public void Other_devices_are_not_boards()
    {
        Device("1-1", "046d", "c52b", "1211", "USB Receiver", null, null);

        // Another Atmel SAM chip with firmware of its own: neither a serial port nor the official firmware
        Device("1-2", "03eb", "6124", "0200", "Something else", null, null);

        List().Should().BeEmpty();
    }
}