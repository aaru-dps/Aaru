// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Boards.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : SuperCard Pro.
//
// --[ Description ] ----------------------------------------------------------
//
//     Finds SuperCard Pro boards by their USB IDs and strings.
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
using System.Linq;
using Aaru.CommonTypes.Enums;
using Aaru.Devices.Serial;
using KryoFluxBoards = Aaru.Devices.KryoFlux.Boards;

namespace Aaru.Devices.SuperCardPro;

/// <summary>A SuperCard Pro found on the bus</summary>
/// <param name="Path">Its serial port</param>
/// <param name="Serial">Serial number its FTDI chip reports, "SCP-JIM" on every board; empty if none</param>
/// <param name="UsbPort">USB port it is plugged into</param>
public readonly record struct SuperCardProBoard(string Path, string Serial, string UsbPort);

/// <summary>Tells SuperCard Pro boards from their USB descriptors, without opening them</summary>
public static class SuperCardProBoards
{
    /// <summary>FTDI's USB vendor ID</summary>
    public const ushort FTDI_VENDOR = 0x0403;
    /// <summary>FTDI's product ID of the FT-X series, as the SuperCard Pro's FT240X</summary>
    public const ushort FT_X_PRODUCT = 0x6015;

    /// <summary>Product string the SuperCard Pro's FTDI chip is programmed with</summary>
    const string PRODUCT_STRING = "SuperCard Pro";

    /// <summary>Serial number the SuperCard Pro's FTDI chip is programmed with</summary>
    const string SERIAL = "SCP-JIM";

    /// <summary>Every SuperCard Pro plugged in, without opening any</summary>
    /// <returns>The boards; none where Aaru can not look for them yet</returns>
    public static SuperCardProBoard[] GetList()
    {
        return From(UsbDevices.GetList());
    }

    /// <summary>The SuperCard Pro boards among USB devices: those with a serial port, which Aaru uses</summary>
    /// <param name="devices">USB devices</param>
    /// <returns>The boards, in the order of the devices</returns>
    public static SuperCardProBoard[] From(IEnumerable<UsbDevice> devices)
    {
        List<SuperCardProBoard> boards = [];

        foreach(UsbDevice device in devices)
        {
            if(device.SerialPort is null ||
               !IsSuperCardPro(device.Vendor, device.Product, device.ProductString, device.Serial))
                continue;

            boards.Add(new SuperCardProBoard(device.SerialPort, device.Serial ?? "", device.UsbPort));
        }

        return boards.ToArray();
    }

    /// <summary>
    ///     The SuperCard Pro boards among USB devices that have no serial port, so Aaru can not reach them: on Windows,
    ///     when the FTDI driver has its virtual COM port turned off, as the board's own software may leave it
    /// </summary>
    /// <param name="devices">USB devices</param>
    /// <returns>The boards, their path being the USB port they are plugged into</returns>
    public static SuperCardProBoard[] WithoutPort(IEnumerable<UsbDevice> devices) =>
        devices.Where(static d => d.SerialPort is null &&
                                  IsSuperCardPro(d.Vendor, d.Product, d.ProductString, d.Serial))
               .Select(static d => new SuperCardProBoard(d.UsbPort, d.Serial ?? "", d.UsbPort))
               .ToArray();

    /// <summary>A SuperCard Pro with no serial port as a row of the list, telling how to give it one</summary>
    /// <param name="board">The board, its path being the USB port it is plugged into</param>
    /// <returns>The row</returns>
    internal static DeviceInfo NoPortRow(SuperCardProBoard board) => new()
    {
        Path   = board.Path,
        Vendor = "SuperCard Pro",
        Model  = Localization.SuperCard_Pro_has_no_COM_port_enable_Load_VCP,
        Serial = board.Serial,
        Bus    = "USB"
    };

    /// <summary>
    ///     Whether a USB device is a SuperCard Pro: an FTDI FT-X chip with the board's own product string or serial
    ///     number, as other devices use the same chip
    /// </summary>
    /// <param name="vendor">idVendor</param>
    /// <param name="product">idProduct</param>
    /// <param name="productString">Product string, <c>null</c> if it has none</param>
    /// <param name="serial">Serial number, <c>null</c> if it has none</param>
    /// <returns><c>true</c> if it is one</returns>
    public static bool IsSuperCardPro(ushort vendor, ushort product, string productString, string serial)
    {
        if(vendor != FTDI_VENDOR || product != FT_X_PRODUCT) return false;

        // Windows names a device by its serial number with the FTDI driver's interface letter after it
        return productString == PRODUCT_STRING || serial?.StartsWith(SERIAL, StringComparison.Ordinal) == true;
    }

    /// <summary>
    ///     A SuperCard Pro as a row of the list: its hardware and firmware versions, which only it can tell, so it is
    ///     opened and asked. One that can not be opened, as one in use, is listed as such.
    /// </summary>
    internal static DeviceInfo Row(SuperCardProBoard board)
    {
        DeviceInfo row = new()
        {
            Path   = board.Path,
            Vendor = "SuperCard Pro",
            Model  = Localization.SuperCard_Pro_not_answering,
            Serial = board.Serial,
            Bus    = "USB"
        };

        if(Connection.Open(board.Path, out Connection connection) != ErrorNumber.NoError) return row;

        using(connection)
        {
            if(connection.GetInfo(out byte hardware, out byte firmware) != ErrorNumber.NoError) return row;

            row.Model     = Describe(hardware, firmware);
            row.Supported = true;
        }

        return row;
    }

    /// <summary>A SuperCard Pro's versions, as the list shows them</summary>
    /// <param name="hardware">Hardware version, as the board answers it</param>
    /// <param name="firmware">Firmware version, as the board answers it</param>
    /// <returns>Such as "Hardware 1.0, firmware 1.3"</returns>
    public static string Describe(byte hardware, byte firmware) =>
        string.Format(Localization.SuperCard_Pro_hardware_0_firmware_1, Protocol.Version(hardware),
                      Protocol.Version(firmware));

    /// <summary>The board a path names, as the board's own path or a link to it</summary>
    /// <param name="path">Path given by the user</param>
    /// <returns>The board, <c>null</c> if the path names none</returns>
    public static SuperCardProBoard? Find(string path)
    {
        string target = KryoFluxBoards.Resolve(path);

        foreach(SuperCardProBoard board in GetList())
            if(board.Path == path || KryoFluxBoards.Resolve(board.Path) == target)
                return board;

        return null;
    }
}