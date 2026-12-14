// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Boards.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Greaseweazle protocol.
//
// --[ Description ] ----------------------------------------------------------
//
//     Finds Greaseweazle boards by their USB IDs.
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
using Aaru.CommonTypes.Enums;
using Aaru.Devices.KryoFlux;
using Aaru.Devices.Serial;

namespace Aaru.Devices.Greaseweazle;

/// <summary>A Greaseweazle board found on the bus: Keir Fraser's, which speaks the protocol with no extension</summary>
/// <param name="Path">Its serial port</param>
/// <param name="Serial">Serial number it reports, "GW" and the microcontroller's unique ID; empty if none</param>
/// <param name="UsbPort">USB port it is plugged into</param>
public readonly record struct GreaseweazleBoard(string Path, string Serial, string UsbPort);

/// <summary>Tells Greaseweazle boards from their USB descriptors, without opening them</summary>
public static class GreaseweazleBoards
{
    /// <summary>Vendor of pid.codes, the open source projects' USB vendor ID</summary>
    public const ushort PID_CODES_VENDOR = 0x1209;
    /// <summary>Product pid.codes gave the Greaseweazle</summary>
    public const ushort GREASEWEAZLE_PRODUCT = 0x4D69;
    /// <summary>pid.codes' test product: old Greaseweazle firmware used it, and other devices use it too</summary>
    public const ushort TEST_PRODUCT = 0x0001;

    /// <summary>Product string of the Greaseweazle firmware</summary>
    const string PRODUCT_STRING = "Greaseweazle";

    /// <summary>Start of the serial number of the Greaseweazle firmware</summary>
    const string SERIAL_PREFIX = "GW";

    /// <summary>Every Greaseweazle plugged in, without opening any</summary>
    /// <returns>The boards; none where Aaru can not look for them yet</returns>
    public static GreaseweazleBoard[] GetList()
    {
        return From(UsbDevices.GetList());
    }

    /// <summary>The Greaseweazle boards among USB devices: those with a serial port, which Aaru talks through</summary>
    /// <param name="devices">USB devices</param>
    /// <returns>The boards, in the order of the devices</returns>
    public static GreaseweazleBoard[] From(IEnumerable<UsbDevice> devices)
    {
        List<GreaseweazleBoard> boards = [];

        foreach(UsbDevice device in devices)
        {
            if(device.SerialPort is null || !IsGreaseweazle(device.Vendor, device.Product, device.ProductString,
                                                            device.Serial))
                continue;

            boards.Add(new GreaseweazleBoard(device.SerialPort, device.Serial ?? "", device.UsbPort));
        }

        return boards.ToArray();
    }

    /// <summary>
    ///     A Greaseweazle as a row of the list: its model and firmware, which only it can tell, so it is opened and
    ///     asked. One that can not be opened, as one in use, is listed as such.
    /// </summary>
    internal static DeviceInfo Row(GreaseweazleBoard board)
    {
        DeviceInfo row = new()
        {
            Path   = board.Path,
            Vendor = "Greaseweazle",
            Model  = Localization.Greaseweazle_not_answering,
            Serial = board.Serial,
            Bus    = "USB"
        };

        if(Connection.Open(board.Path, out Connection connection) != ErrorNumber.NoError) return row;

        using(connection)
        {
            if(connection.GetFirmwareInfo(out FirmwareInfo info) != ErrorNumber.NoError) return row;

            row.Model     = Describe(info);
            row.Supported = Models.IsUsable(info);
        }

        return row;
    }

    /// <summary>A Greaseweazle's model and firmware, as the list shows them</summary>
    /// <param name="info">Its firmware's information</param>
    /// <returns>Such as "F7 Lightning (firmware 1.6)"</returns>
    public static string Describe(FirmwareInfo info)
    {
        string model = Models.Variant(info.HardwareModel, info.HardwareSubmodel) ??
                       string.Format(Localization.Greaseweazle_unknown_model_0,
                                     $"{info.HardwareModel}.{info.HardwareSubmodel}");

        string version = $"{info.Major}.{info.Minor}";

        if(info.IsMainFirmware == 0) return string.Format(Localization.Greaseweazle_0_bootloader_1, model, version);

        return string.Format(Models.IsUsable(info)
                                 ? Localization.Greaseweazle_0_firmware_1
                                 : Localization.Greaseweazle_0_firmware_1_too_old,
                             model,
                             version);
    }

    /// <summary>The board a path names, as the board's own path or a link to it</summary>
    /// <param name="path">Path given by the user</param>
    /// <returns>The board, <c>null</c> if the path names none</returns>
    public static GreaseweazleBoard? Find(string path)
    {
        string target = Boards.Resolve(path);

        foreach(GreaseweazleBoard board in GetList())
            if(board.Path == path || Boards.Resolve(board.Path) == target)
                return board;

        return null;
    }

    /// <summary>Whether a USB device is a Greaseweazle, as the official host tools tell it</summary>
    /// <param name="vendor">idVendor</param>
    /// <param name="product">idProduct</param>
    /// <param name="productString">Product string, <c>null</c> if it has none</param>
    /// <param name="serial">Serial number, <c>null</c> if it has none</param>
    /// <returns><c>true</c> if it is one</returns>
    public static bool IsGreaseweazle(ushort vendor, ushort product, string productString, string serial)
    {
        if(vendor != PID_CODES_VENDOR) return false;

        if(product == GREASEWEAZLE_PRODUCT) return true;

        // The test product is shared: only the Greaseweazle's own strings make it one
        return product == TEST_PRODUCT &&
               (productString == PRODUCT_STRING ||
                serial?.StartsWith(SERIAL_PREFIX, StringComparison.OrdinalIgnoreCase) == true);
    }
}