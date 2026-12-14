// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : UsbDevice.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : USB serial devices.
//
// --[ Description ] ----------------------------------------------------------
//
//     USB devices found without opening them: their descriptors and the serial port the operating system
//     made of them.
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

namespace Aaru.Devices.Serial;

/// <summary>A USB device on the bus, as its descriptors and the operating system tell, without opening it</summary>
/// <param name="Vendor">idVendor</param>
/// <param name="Product">idProduct</param>
/// <param name="Revision">bcdDevice</param>
/// <param name="ProductString">Product string, <c>null</c> if it has none</param>
/// <param name="Serial">Serial number string, <c>null</c> if it has none</param>
/// <param name="SerialPort">Path of the serial port the operating system made of it, <c>null</c> if none</param>
/// <param name="Location">
///     Path that names it when it has no serial port: its USB device node, or its USB location after
///     <see cref="UsbDevices.USB_LOCATION" />
/// </param>
/// <param name="UsbPort">USB port it is plugged into, which stays the same through firmware changes and resets</param>
public readonly record struct UsbDevice(
    ushort Vendor,
    ushort Product,
    ushort Revision,
    string ProductString,
    string Serial,
    string SerialPort,
    string Location,
    string UsbPort);

/// <summary>Finds USB devices on the operating system Aaru runs on, without opening them</summary>
public static class UsbDevices
{
    /// <summary>Start of the path of a device with no serial port, which names it by its USB location</summary>
    public const string USB_LOCATION = "usb:";

    /// <summary>Every USB device plugged in</summary>
    /// <returns>The devices, by USB port; none where Aaru can not look for them yet</returns>
    public static IReadOnlyList<UsbDevice> GetList()
    {
        if(OperatingSystem.IsLinux()) return Linux.UsbDevices.GetList();

        if(OperatingSystem.IsMacOS()) return MacOS.UsbDevices.GetList();

        if(OperatingSystem.IsWindows()) return Windows.UsbDevices.GetList();

        return [];
    }
}