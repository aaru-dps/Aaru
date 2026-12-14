// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Board.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : KryoFlux boards.
//
// --[ Description ] ----------------------------------------------------------
//
//     A KryoFlux board found on the bus, and the state its firmware is in.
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
using System.Diagnostics;
using System.IO;
using System.Threading;
using Aaru.CommonTypes.Enums;
using Aaru.Devices.Serial;

namespace Aaru.Devices.KryoFlux;

/// <summary>What a KryoFlux board is running, as its USB descriptors tell</summary>
public enum BoardState
{
    /// <summary>The SAM-BA boot ROM: no firmware loaded, a serial port Ma'at can be uploaded through</summary>
    BootRom,
    /// <summary>Ma'at, Aaru's firmware: a Greaseweazle-compatible serial port</summary>
    Maat,
    /// <summary>The official firmware, loaded by another program: no serial port, the board must be reset</summary>
    OfficialFirmware,
    /// <summary>
    ///     The SAM-BA boot ROM with no serial port: another driver holds it, as the KryoFlux driver DTC installs does
    ///     on Windows, so Ma'at cannot be uploaded until the serial driver has it again
    /// </summary>
    BootRomHeldByDriver
}

/// <summary>A KryoFlux board found on the bus</summary>
/// <param name="Path">
///     Path to open it by: its serial port, or for the official firmware, which has none, its USB device node
/// </param>
/// <param name="State">What it is running</param>
/// <param name="Serial">Serial number it reports: Ma'at's, the one the host gave it at upload; empty otherwise</param>
/// <param name="UsbPort">USB port it is plugged into, which stays the same through uploads and resets</param>
/// <param name="FirmwareVersion">Version of the firmware's USB descriptor (bcdDevice)</param>
public readonly record struct Board(
    string     Path,
    BoardState State,
    string     Serial,
    string     UsbPort,
    ushort     FirmwareVersion);

/// <summary>Tells KryoFlux boards from their USB descriptors, without opening them (plan §2.1)</summary>
public static class Boards
{
    /// <summary>Vendor of the Atmel SAM-BA boot ROM, and of the official firmware, which keeps its IDs</summary>
    public const ushort ATMEL_VENDOR = 0x03EB;
    /// <summary>Product of the Atmel SAM-BA boot ROM</summary>
    public const ushort SAM_BA_PRODUCT = 0x6124;
    /// <summary>Vendor of Ma'at</summary>
    public const ushort MAAT_VENDOR = 0xFEFA;
    /// <summary>Product of Ma'at</summary>
    public const ushort MAAT_PRODUCT = 0x0001;

    /// <summary>bcdDevice of the official firmware, which the boot ROM reports as 1.10</summary>
    const ushort OFFICIAL_BCD = 0x0100;

    /// <summary>Every KryoFlux board plugged in, without opening any</summary>
    /// <returns>The boards; none where Aaru can not look for them yet</returns>
    public static Board[] GetList()
    {
        return From(UsbDevices.GetList());
    }

    /// <summary>The KryoFlux boards among USB devices</summary>
    /// <param name="devices">USB devices</param>
    /// <returns>The boards, in the order of the devices</returns>
    public static Board[] From(IEnumerable<UsbDevice> devices)
    {
        List<Board> boards = [];

        foreach(UsbDevice device in devices)
        {
            if(Classify(device.Vendor, device.Product, device.Revision, device.ProductString,
                        device.SerialPort != null) is not { } state)
                continue;

            // Only Ma'at's serial number is the board's: the one the host gave it at upload. The official firmware has
            // no serial port: it is named by its USB location, never opened.
            boards.Add(new Board(device.SerialPort ?? device.Location, state,
                                 state == BoardState.Maat ? device.Serial ?? "" : "", device.UsbPort,
                                 device.Revision));
        }

        return boards.ToArray();
    }

    /// <summary>A KryoFlux board as a row of the list, by what its firmware is</summary>
    internal static DeviceInfo Row(Board board) => new()
    {
        Path   = board.Path,
        Vendor = "KryoFlux",
        Model = board.State switch
                {
                    BoardState.Maat                => Localization.KryoFlux_running_Maat,
                    BoardState.BootRom             => Localization.KryoFlux_boot_ROM_firmware_not_loaded,
                    BoardState.BootRomHeldByDriver => Localization.KryoFlux_boot_ROM_held_by_another_driver,
                    _                              => Localization.KryoFlux_official_firmware_press_RESET
                },
        Serial = board.Serial,
        Bus    = "USB",

        // Aaru talks to the boot ROM and to Ma'at; the official firmware must be reset first, and a boot ROM another
        // driver holds given back to the serial driver
        Supported = board.State is BoardState.BootRom or BoardState.Maat
    };

    /// <summary>The board a path names, as the board's own path or a link to it</summary>
    /// <param name="path">Path given by the user</param>
    /// <returns>The board, <c>null</c> if the path names none</returns>
    public static Board? Find(string path)
    {
        string target = Resolve(path);

        foreach(Board board in GetList())
            if(board.Path == path || Resolve(board.Path) == target)
                return board;

        return null;
    }

    /// <summary>The board plugged into a USB port, waiting for it to be in a state</summary>
    /// <param name="usbPort">USB port</param>
    /// <param name="state">State it must be in</param>
    /// <param name="timeout">Longest wait, in milliseconds</param>
    /// <returns>The board, <c>null</c> if it did not come in time</returns>
    public static Board? WaitFor(string usbPort, BoardState state, int timeout)
    {
        Stopwatch waited = Stopwatch.StartNew();

        do
        {
            foreach(Board board in GetList())
            {
                // The serial port appears a little after the USB device, and is usable once it does. Windows names
                // it only once it exists, as COMn, which is not a file. The official firmware has none.
                if(board.UsbPort == usbPort &&
                   board.State   == state   &&
                   board.Path    != null    &&
                   (state == BoardState.OfficialFirmware || HasSerialPort(board)))
                    return board;
            }

            Thread.Sleep(50);
        } while(waited.ElapsedMilliseconds < timeout);

        return null;
    }

    /// <summary>
    ///     Waits for a serial port that has just appeared to open: the operating system gives it its permissions a little
    ///     after it creates it (udev on Linux)
    /// </summary>
    /// <param name="path">Its path</param>
    /// <param name="timeout">Longest wait, in milliseconds</param>
    /// <returns>Error number of the last try</returns>
    public static ErrorNumber WaitUntilUsable(string path, int timeout)
    {
        Stopwatch   waited = Stopwatch.StartNew();
        ErrorNumber errno;

        do
        {
            errno = SerialPorts.Open(path, out ISerialPort port);

            if(errno == ErrorNumber.NoError)
            {
                port.Dispose();

                return errno;
            }

            if(errno is not ErrorNumber.AccessDenied and not ErrorNumber.NoSuchFile) return errno;

            Thread.Sleep(50);
        } while(waited.ElapsedMilliseconds < timeout);

        return errno;
    }

    /// <summary>Whether a board's serial port exists yet: until it does, the board is named by its USB location</summary>
    static bool HasSerialPort(Board board) =>
        !board.Path.StartsWith(UsbDevices.USB_LOCATION, StringComparison.Ordinal) &&
        (OperatingSystem.IsWindows() || File.Exists(board.Path));

    /// <summary>A path with the links to it followed, as the same device can be named by several</summary>
    internal static string Resolve(string path)
    {
        try
        {
            return Path.GetFullPath(File.ResolveLinkTarget(path, true)?.FullName ?? path);
        }
        catch(IOException)
        {
            return path;
        }
    }

    /// <summary>What a USB device is, if a KryoFlux board</summary>
    /// <param name="vendor">idVendor</param>
    /// <param name="product">idProduct</param>
    /// <param name="bcdDevice">bcdDevice</param>
    /// <param name="productString">Product string, <c>null</c> if it has none</param>
    /// <param name="hasSerialPort">Whether the OS made a serial port of it</param>
    /// <returns>Its state, <c>null</c> if it is not a KryoFlux board</returns>
    public static BoardState? Classify(ushort vendor, ushort product, ushort bcdDevice, string productString,
                                       bool hasSerialPort)
    {
        if(vendor == MAAT_VENDOR && product == MAAT_PRODUCT) return BoardState.Maat;

        if(vendor != ATMEL_VENDOR || product != SAM_BA_PRODUCT) return null;

        // The official firmware names itself and has a vendor interface, no serial port; the boot ROM has no strings
        // and is a serial port. Where the two disagree, the serial port decides: it is what Aaru can talk through.
        if(hasSerialPort) return BoardState.BootRom;

        if(bcdDevice == OFFICIAL_BCD || productString == "KryoFlux DiskSystem") return BoardState.OfficialFirmware;

        // No strings, as the boot ROM, but no serial port: another driver holds it. Firmware of another SAM chip names
        // itself, and is no board
        return string.IsNullOrEmpty(productString) ? BoardState.BootRomHeldByDriver : null;
    }
}