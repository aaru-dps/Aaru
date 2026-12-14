// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : GreaseweazleBoardsTests.cs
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
using Aaru.Devices.Greaseweazle;
using Aaru.Devices.Linux;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Devices;

/// <summary>Greaseweazle boards are told from their USB descriptors, as Linux's sysfs shows them</summary>
[TestFixture]
public class GreaseweazleBoardsTests
{
    string _root;

    [SetUp]
    public void SetUp()
    {
        _root = Path.Combine(Path.GetTempPath(), "aaru-greaseweazle-" + Path.GetRandomFileName());
        Directory.CreateDirectory(_root);
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_root, true);

    /// <summary>A USB device in a fake sysfs, with its serial port if it has one</summary>
    void Device(string port, string vendor, string product, string productString, string serial, string tty)
    {
        string device = Path.Combine(_root, "sys", port);
        Directory.CreateDirectory(device);

        File.WriteAllText(Path.Combine(device, "idVendor"),  vendor  + "\n");
        File.WriteAllText(Path.Combine(device, "idProduct"), product + "\n");
        File.WriteAllText(Path.Combine(device, "bcdDevice"), "0100\n");
        File.WriteAllText(Path.Combine(device, "busnum"),    "1\n");
        File.WriteAllText(Path.Combine(device, "devnum"),    "7\n");

        if(productString != null) File.WriteAllText(Path.Combine(device, "product"), productString + "\n");

        if(serial != null) File.WriteAllText(Path.Combine(device, "serial"), serial + "\n");

        if(tty != null) Directory.CreateDirectory(Path.Combine(device, port + ":1.0", "tty", tty));
    }

    GreaseweazleBoard[] List() => GreaseweazleBoards.From(UsbDevices.GetList(Path.Combine(_root, "sys"), "/dev"));

    [Test]
    public void Greaseweazle_is_found_by_its_own_product()
    {
        Device("1-4", "1209", "4d69", "Greaseweazle", "GW00320031335114313935", "ttyACM0");

        List().Should().Equal(new GreaseweazleBoard("/dev/ttyACM0", "GW00320031335114313935", "1-4"));
    }

    [Test]
    public void Old_firmware_on_the_test_product_is_found_by_its_strings()
    {
        Device("1-4", "1209", "0001", "Greaseweazle", null, "ttyACM0");
        Device("1-5", "1209", "0001", null, "GW0123456789ABCDEF01234567", "ttyACM1");

        List().Should()
              .Equal(new GreaseweazleBoard("/dev/ttyACM0", "", "1-4"),
                     new GreaseweazleBoard("/dev/ttyACM1", "GW0123456789ABCDEF01234567", "1-5"));
    }

    [Test]
    public void Other_devices_on_the_test_product_are_not_greaseweazles()
    {
        Device("1-4", "1209", "0001", "Something else", "1234", "ttyACM0");

        List().Should().BeEmpty();
    }

    [Test]
    public void A_greaseweazle_without_a_serial_port_is_not_listed()
    {
        Device("1-4", "1209", "4d69", "Greaseweazle", "GW00320031335114313935", null);

        List().Should().BeEmpty();
    }

    [Test]
    public void Kryoflux_boards_and_maat_are_not_greaseweazles()
    {
        Device("3-9", "fefa", "0001", "Ma'at (gw-compat)", "0", "ttyACM0");
        Device("3-8", "03eb", "6124", null, null, "ttyACM1");

        List().Should().BeEmpty();
    }
}