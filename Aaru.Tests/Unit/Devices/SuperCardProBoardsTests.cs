// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : SuperCardProBoardsTests.cs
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
using Aaru.Devices.Linux;
using Aaru.Devices.SuperCardPro;
using FluentAssertions;
using NUnit.Framework;
using UsbDevice = Aaru.Devices.Serial.UsbDevice;

namespace Aaru.Tests.Unit.Devices;

/// <summary>SuperCard Pro boards are told from their USB descriptors, as Linux's sysfs and Windows show them</summary>
[TestFixture]
public class SuperCardProBoardsTests
{
    string _root;

    [SetUp]
    public void SetUp()
    {
        _root = Path.Combine(Path.GetTempPath(), "aaru-supercardpro-" + Path.GetRandomFileName());
        Directory.CreateDirectory(_root);
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_root, true);

    /// <summary>An FTDI device in a fake sysfs, with the serial port ftdi_sio makes of it if it has one</summary>
    void Device(string port, string product, string productString, string serial, string tty)
    {
        string device = Path.Combine(_root, "sys", port);
        Directory.CreateDirectory(device);

        File.WriteAllText(Path.Combine(device, "idVendor"),  "0403\n");
        File.WriteAllText(Path.Combine(device, "idProduct"), product + "\n");
        File.WriteAllText(Path.Combine(device, "bcdDevice"), "1000\n");

        if(productString != null) File.WriteAllText(Path.Combine(device, "product"), productString + "\n");

        if(serial != null) File.WriteAllText(Path.Combine(device, "serial"), serial + "\n");

        if(tty != null) Directory.CreateDirectory(Path.Combine(device, port + ":1.0", tty, "tty", tty));
    }

    SuperCardProBoard[] List() => SuperCardProBoards.From(UsbDevices.GetList(Path.Combine(_root, "sys"), "/dev"));

    [Test]
    public void SuperCard_pro_is_found_by_its_strings()
    {
        Device("1-2", "6015", "SuperCard Pro", "SCP-JIM", "ttyUSB0");

        List().Should().Equal(new SuperCardProBoard("/dev/ttyUSB0", "SCP-JIM", "1-2"));
    }

    [Test]
    public void Other_ftdi_devices_are_not_supercard_pros()
    {
        Device("1-2", "6015", "FT230X Basic UART", "DK0ABCDE", "ttyUSB0");
        Device("1-3", "6001", "SuperCard Pro", "SCP-JIM", "ttyUSB1");

        List().Should().BeEmpty();
    }

    [Test]
    public void A_supercard_pro_without_a_serial_port_is_not_listed()
    {
        // As when the FTDI driver is unbound, or another program claimed it through libftdi
        Device("1-2", "6015", "SuperCard Pro", "SCP-JIM", null);

        List().Should().BeEmpty();
    }

    [Test]
    public void Windows_serial_with_the_interface_letter_is_a_supercard_pro()
    {
        // Windows' FTDI driver names the device SCP-JIMA, and the bus may report no product string
        SuperCardProBoards.From([
                                    new UsbDevice(0x0403, 0x6015, 0x1000, null, "SCP-JIMA", "COM5",
                                                  "usb:PCIROOT(0)#USB(1)", "PCIROOT(0)#USB(1)")
                                ])
                          .Should()
                          .Equal(new SuperCardProBoard("COM5", "SCP-JIMA", "PCIROOT(0)#USB(1)"));
    }

    [Test]
    public void A_supercard_pro_with_no_serial_port_is_told_apart()
    {
        // Windows' FTDI driver with its virtual COM port turned off: the board is on the bus with no COM port
        UsbDevice[] devices =
        [
            new UsbDevice(0x0403, 0x6015, 0x1000, null, "SCP-JIM", null, "usb:PCIROOT(0)#USB(2)", "PCIROOT(0)#USB(2)"),
            new UsbDevice(0x0403, 0x6015, 0x1000, null, "OTHER", null, "usb:PCIROOT(0)#USB(3)", "PCIROOT(0)#USB(3)")
        ];

        SuperCardProBoards.From(devices).Should().BeEmpty();

        SuperCardProBoards.WithoutPort(devices)
                          .Should()
                          .Equal(new SuperCardProBoard("PCIROOT(0)#USB(2)", "SCP-JIM", "PCIROOT(0)#USB(2)"));
    }

    [Test]
    public void Versions_are_described()
    {
        SuperCardProBoards.Describe(0x10, 0x13).Should().Contain("1.0").And.Contain("1.3");
    }
}