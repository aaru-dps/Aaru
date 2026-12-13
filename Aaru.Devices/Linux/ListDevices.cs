// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : ListDevices.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Linux direct device access.
//
// --[ Description ] ----------------------------------------------------------
//
//     Gets a list of known physical devices.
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
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Text;
using Aaru.Devices.KryoFlux;
using Sentry;

namespace Aaru.Devices.Linux;

[SupportedOSPlatform("linux")]
public static class ListDevices
{
    const string PATH_SYS_DEVBLOCK = "/sys/block/";

    /// <summary>Gets a list of all known storage devices on Linux</summary>
    /// <returns>List of devices</returns>
    public static DeviceInfo[] GetList()
    {
        string[] sysdevs = Directory.GetFileSystemEntries(PATH_SYS_DEVBLOCK, "*", SearchOption.TopDirectoryOnly);

        var  devices = new DeviceInfo[sysdevs.Length];
        bool hasUdev;

        IntPtr udev = IntPtr.Zero;

        try
        {
            udev    = Extern.udev_new();
            hasUdev = udev != IntPtr.Zero;
        }
        catch(Exception ex)
        {
            SentrySdk.CaptureException(ex);

            hasUdev = false;
        }

        for(var i = 0; i < sysdevs.Length; i++)
        {
            devices[i] = new DeviceInfo
            {
                Path = "/dev/" + Path.GetFileName(sysdevs[i])
            };

            if(hasUdev)
            {
                IntPtr udevDev =
                    Extern.udev_device_new_from_subsystem_sysname(udev, "block", Path.GetFileName(sysdevs[i]));

                devices[i].Vendor = Extern.udev_device_get_property_value(udevDev, "ID_VENDOR");
                devices[i].Model  = Extern.udev_device_get_property_value(udevDev, "ID_MODEL");

                if(!string.IsNullOrEmpty(devices[i].Model)) devices[i].Model = devices[i].Model.Replace('_', ' ');

                devices[i].Serial = Extern.udev_device_get_property_value(udevDev, "ID_SCSI_SERIAL");

                if(string.IsNullOrEmpty(devices[i].Serial))
                    devices[i].Serial = Extern.udev_device_get_property_value(udevDev, "ID_SERIAL_SHORT");

                devices[i].Bus = Extern.udev_device_get_property_value(udevDev, "ID_BUS");
            }

            StreamReader sr;

            if(File.Exists(Path.Combine(sysdevs[i], "device/vendor")) && string.IsNullOrEmpty(devices[i].Vendor))
            {
                sr                = new StreamReader(Path.Combine(sysdevs[i], "device/vendor"), Encoding.ASCII);
                devices[i].Vendor = sr.ReadLine()?.Trim();
            }
            else if(devices[i].Path.StartsWith("/dev/loop", StringComparison.CurrentCulture))
                devices[i].Vendor = "Linux";

            if(File.Exists(Path.Combine(sysdevs[i], "device/model")) &&
               (string.IsNullOrEmpty(devices[i].Model) || devices[i].Bus == "ata"))
            {
                sr               = new StreamReader(Path.Combine(sysdevs[i], "device/model"), Encoding.ASCII);
                devices[i].Model = sr.ReadLine()?.Trim();
            }
            else if(devices[i].Path.StartsWith("/dev/loop", StringComparison.CurrentCulture))
                devices[i].Model = "Linux";

            if(File.Exists(Path.Combine(sysdevs[i], "device/serial")) && string.IsNullOrEmpty(devices[i].Serial))
            {
                sr                = new StreamReader(Path.Combine(sysdevs[i], "device/serial"), Encoding.ASCII);
                devices[i].Serial = sr.ReadLine()?.Trim();
            }

            if(string.IsNullOrEmpty(devices[i].Vendor) || devices[i].Vendor == "ATA")
            {
                if(devices[i].Model != null)
                {
                    string[] pieces = devices[i].Model.Split(' ');

                    if(pieces.Length > 1)
                    {
                        devices[i].Vendor = pieces[0];
                        devices[i].Model  = devices[i].Model[(pieces[0].Length + 1)..];
                    }
                }
            }

            // TODO: Get better device type from sysfs paths
            if(string.IsNullOrEmpty(devices[i].Bus))
            {
                if(devices[i].Path.StartsWith("/dev/loop", StringComparison.CurrentCulture))
                    devices[i].Bus = "loop";
                else if(devices[i].Path.StartsWith("/dev/nvme", StringComparison.CurrentCulture))
                    devices[i].Bus = "NVMe";
                else if(devices[i].Path.StartsWith("/dev/mmc", StringComparison.CurrentCulture))
                    devices[i].Bus = "MMC/SD";
            }
            else
                devices[i].Bus = devices[i].Bus.ToUpper();

            devices[i].Supported = devices[i].Bus switch
                                   {
                                       "ATA" or "ATAPI" or "SCSI" or "USB" or "PCMCIA" or "FireWire" or "MMC/SD" =>
                                           true,
                                       _ => devices[i].Supported
                                   };
        }

        // Add /dev/sg* devices that have no block-device counterpart (sd*, sr*, st*).
        // Devices that do have a counterpart will be opened via their sg node transparently
        // by Device.Create(), so they should not appear twice in the list.
        const string PATH_SYS_SG = "/sys/class/scsi_generic/";

        if(Directory.Exists(PATH_SYS_SG))
        {
            string[] sgDevs = Directory.GetFileSystemEntries(PATH_SYS_SG, "*", SearchOption.TopDirectoryOnly);

            var sgList = new List<DeviceInfo>(devices);

            foreach(string sgSysPath in sgDevs)
            {
                string sgName    = Path.GetFileName(sgSysPath);
                string blockPath = Path.Combine(PATH_SYS_SG, sgName, "device", "block");

                // Skip if this sg device has a block-device counterpart
                if(Directory.Exists(blockPath) &&
                   Directory.GetFileSystemEntries(blockPath, "*", SearchOption.TopDirectoryOnly).Length > 0)
                    continue;

                string sgDevPath = "/dev/" + sgName;

                var sgInfo = new DeviceInfo
                {
                    Path = sgDevPath
                };

                if(hasUdev)
                {
                    IntPtr udevDev = Extern.udev_device_new_from_subsystem_sysname(udev, "scsi_generic", sgName);
                    sgInfo.Vendor = Extern.udev_device_get_property_value(udevDev, "ID_VENDOR");
                    sgInfo.Model  = Extern.udev_device_get_property_value(udevDev, "ID_MODEL");

                    if(!string.IsNullOrEmpty(sgInfo.Model)) sgInfo.Model = sgInfo.Model.Replace('_', ' ');

                    sgInfo.Serial = Extern.udev_device_get_property_value(udevDev, "ID_SCSI_SERIAL");

                    if(string.IsNullOrEmpty(sgInfo.Serial))
                        sgInfo.Serial = Extern.udev_device_get_property_value(udevDev, "ID_SERIAL_SHORT");

                    sgInfo.Bus = Extern.udev_device_get_property_value(udevDev, "ID_BUS");
                }

                string sgDevicePath = Path.Combine(PATH_SYS_SG, sgName, "device");

                if(File.Exists(Path.Combine(sgDevicePath, "vendor")) && string.IsNullOrEmpty(sgInfo.Vendor))
                {
                    var sr = new StreamReader(Path.Combine(sgDevicePath, "vendor"), Encoding.ASCII);
                    sgInfo.Vendor = sr.ReadLine()?.Trim();
                }

                if(File.Exists(Path.Combine(sgDevicePath, "model")) && string.IsNullOrEmpty(sgInfo.Model))
                {
                    var sr = new StreamReader(Path.Combine(sgDevicePath, "model"), Encoding.ASCII);
                    sgInfo.Model = sr.ReadLine()?.Trim();
                }

                if(File.Exists(Path.Combine(sgDevicePath, "serial")) && string.IsNullOrEmpty(sgInfo.Serial))
                {
                    var sr = new StreamReader(Path.Combine(sgDevicePath, "serial"), Encoding.ASCII);
                    sgInfo.Serial = sr.ReadLine()?.Trim();
                }

                if(!string.IsNullOrEmpty(sgInfo.Bus)) sgInfo.Bus = sgInfo.Bus.ToUpper();

                sgInfo.Supported = sgInfo.Bus switch
                                   {
                                       "ATA" or "ATAPI" or "SCSI" or "USB" or "PCMCIA" or "FireWire" => true,
                                       _                                                             => sgInfo.Supported
                                   };

                sgList.Add(sgInfo);
            }

            devices = [.. sgList];
        }

        return [.. devices, .. KryoFluxBoards.GetList().Select(Row)];
    }

    /// <summary>A KryoFlux board as a row of the list, by what its firmware is</summary>
    static DeviceInfo Row(Board board) => new()
    {
        Path   = board.Path,
        Vendor = "KryoFlux",
        Model = board.State switch
                {
                    BoardState.Maat     => Localization.KryoFlux_running_Maat,
                    BoardState.BootRom  => Localization.KryoFlux_boot_ROM_firmware_not_loaded,
                    _                   => Localization.KryoFlux_official_firmware_press_RESET
                },
        Serial = board.Serial,
        Bus    = "USB",

        // Aaru talks to the boot ROM and to Ma'at; the official firmware must be reset first
        Supported = board.State != BoardState.OfficialFirmware
    };
}