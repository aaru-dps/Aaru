// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : LinuxUsbDevicesTests.cs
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
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Devices;

/// <summary>Serial ports of USB devices, as Linux's sysfs shows them</summary>
[TestFixture]
public class LinuxUsbDevicesTests
{
    string _root;

    [SetUp]
    public void SetUp()
    {
        _root = Path.Combine(Path.GetTempPath(), "aaru-usbdevices-" + Path.GetRandomFileName());
        Directory.CreateDirectory(_root);
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_root, true);

    /// <summary>A USB device in a fake sysfs</summary>
    string Device(string port)
    {
        string device = Path.Combine(_root, "sys", port);
        Directory.CreateDirectory(device);

        File.WriteAllText(Path.Combine(device, "idVendor"),  "0403\n");
        File.WriteAllText(Path.Combine(device, "idProduct"), "6015\n");

        return device;
    }

    [Test]
    public void Cdc_acm_port_is_found_in_the_tty_folder()
    {
        string device = Device("1-4");
        Directory.CreateDirectory(Path.Combine(device, "1-4:1.0", "tty", "ttyACM0"));

        UsbDevices.GetList(Path.Combine(_root, "sys"), "/dev")[0].SerialPort.Should().Be("/dev/ttyACM0");
    }

    [Test]
    public void Usb_serial_converter_port_is_found_in_its_own_folder()
    {
        // ftdi_sio: the interface holds ttyUSB0, and the tty class device is inside it
        string device = Device("1-2");
        Directory.CreateDirectory(Path.Combine(device, "1-2:1.0", "ttyUSB0", "tty", "ttyUSB0"));
        Directory.CreateDirectory(Path.Combine(device, "1-2:1.0", "driver"));

        UsbDevices.GetList(Path.Combine(_root, "sys"), "/dev")[0].SerialPort.Should().Be("/dev/ttyUSB0");
    }

    [Test]
    public void Device_without_a_serial_port_has_none()
    {
        string device = Device("1-3");
        Directory.CreateDirectory(Path.Combine(device, "1-3:1.0", "driver"));

        UsbDevices.GetList(Path.Combine(_root, "sys"), "/dev")[0].SerialPort.Should().BeNull();
    }
}