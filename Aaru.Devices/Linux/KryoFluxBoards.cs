// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : KryoFluxBoards.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Linux direct device access.
//
// --[ Description ] ----------------------------------------------------------
//
//     Finds KryoFlux boards in sysfs.
//
// --[ License ] --------------------------------------------------------------
//
//     This library is free software; you can redistribute it and/or modify
//     it under the terms of the GNU Lesser General Public License as
//     published by the Free Software Foundation; either version 2.1 of the
//     License, or (at your option) any later version.
//
//     This library is distributed in the hope that it will be useful, but
//     WITHOUT ANY WARRANTY; without even the implied warranty of
//     MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU
//     Lesser General Public License for more details.
//
//     You should have received a copy of the GNU Lesser General Public
//     License along with this library; if not, see <http://www.gnu.org/licenses/>.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Aaru.Devices.KryoFlux;

namespace Aaru.Devices.Linux;

/// <summary>Finds KryoFlux boards on Linux, from sysfs, without opening them</summary>
public static class KryoFluxBoards
{
    const string SYS_USB_DEVICES = "/sys/bus/usb/devices";

    /// <summary>Every KryoFlux board plugged in</summary>
    /// <param name="sysfs">Folder of the USB devices in sysfs, for tests</param>
    /// <param name="dev">Folder of the device nodes, for tests</param>
    /// <returns>The boards, by USB port</returns>
    public static Board[] GetList(string sysfs = SYS_USB_DEVICES, string dev = "/dev")
    {
        if(!Directory.Exists(sysfs)) return [];

        List<Board> boards = [];

        foreach(string device in Directory.GetDirectories(sysfs).Order(StringComparer.Ordinal))
        {
            if(!TryHex(device, "idVendor", out ushort vendor) || !TryHex(device, "idProduct", out ushort product))
                continue;

            TryHex(device, "bcdDevice", out ushort bcd);

            string productString = Read(device, "product");
            string tty           = SerialPort(device);

            if(Boards.Classify(vendor, product, bcd, productString, tty != null) is not { } state) continue;

            string path = tty != null
                              ? Path.Combine(dev, tty)
                              : UsbNode(device, dev);

            boards.Add(new Board(path, state, state == BoardState.Maat ? Read(device, "serial") ?? "" : "",
                                 Path.GetFileName(device), bcd));
        }

        return boards.ToArray();
    }

    /// <summary>The serial port the CDC-ACM driver made of a device, <c>null</c> if none</summary>
    static string SerialPort(string device)
    {
        foreach(string iface in Directory.GetDirectories(device, "*:*"))
        {
            string tty = Path.Combine(iface, "tty");

            if(!Directory.Exists(tty)) continue;

            string port = Directory.GetDirectories(tty).Select(Path.GetFileName).Order(StringComparer.Ordinal)
                                   .FirstOrDefault();

            if(port != null) return port;
        }

        return null;
    }

    /// <summary>The usbfs node of a device, as bus and device numbers name it</summary>
    static string UsbNode(string device, string dev)
    {
        if(!int.TryParse(Read(device, "busnum"), out int bus) || !int.TryParse(Read(device, "devnum"), out int number))
            return null;

        return Path.Combine(dev, "bus", "usb", bus.ToString("D3"), number.ToString("D3"));
    }

    static string Read(string device, string attribute)
    {
        string file = Path.Combine(device, attribute);

        return File.Exists(file) ? File.ReadAllText(file).Trim() : null;
    }

    static bool TryHex(string device, string attribute, out ushort value)
    {
        value = 0;

        return Read(device, attribute) is { } text &&
               ushort.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value);
    }
}