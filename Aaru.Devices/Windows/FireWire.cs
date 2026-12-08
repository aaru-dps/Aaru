// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FireWire.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Windows direct device access.
//
// --[ Description ] ----------------------------------------------------------
//
//     Contains code to access FireWire device information under Windows.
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
using System.Globalization;
using System.Runtime.Versioning;

namespace Aaru.Devices.Windows;

/// <summary>Implements functions for getting information about devices attached to the IEEE 1394 bus</summary>
[SupportedOSPlatform("windows")]
static class FireWire
{
    /// <summary>How many levels of the device tree to walk up looking for the IEEE 1394 device node</summary>
    const int MAX_PARENT_LEVELS = 8;
    /// <summary>Enumerator of the device nodes created by the IEEE 1394 bus driver</summary>
    const string ENUMERATOR_1394 = "1394\\";

    /// <summary>
    ///     Finds the IEEE 1394 device that a drive is attached to, and gets its information from the device ID the
    ///     IEEE 1394 bus driver built from its configuration ROM
    /// </summary>
    /// <param name="drivePath">Drive path</param>
    /// <returns>FireWire device information, or <c>null</c> if the drive is not attached via FireWire</returns>
    internal static FireWireDevice? FindDrivePath(string drivePath)
    {
        int devNum = Usb.GetDeviceNumber(drivePath);

        if(devNum < 0) return null;

        foreach(string devGuid in new[]
                {
                    Usb.GUID_DEVINTERFACE_FLOPPY, Usb.GUID_DEVINTERFACE_CDROM, Usb.GUID_DEVINTERFACE_DISK,
                    Usb.GUID_DEVINTERFACE_TAPE
                })
        {
            if(!Usb.FindDevInst(devNum, devGuid, out uint devInst)) continue;

            // The drive interface is on the SBP-2 device node, that is a child of the IEEE 1394 device node
            for(int i = 0; i < MAX_PARENT_LEVELS; i++)
            {
                if(!Usb.GetParent(devInst, out devInst)) break;

                string deviceId = Usb.GetDeviceId(devInst);

                if(deviceId is null) break;

                if(deviceId.StartsWith(ENUMERATOR_1394, StringComparison.OrdinalIgnoreCase))
                    return ParseDeviceId(deviceId);
            }
        }

        return null;
    }

    /// <summary>Parses a device ID created by the IEEE 1394 bus driver</summary>
    /// <param name="deviceId">Device ID, in the form <c>1394\VendorName&amp;ModelName\UniqueId</c></param>
    /// <returns>FireWire device information, or <c>null</c> if the device ID is not valid</returns>
    static FireWireDevice? ParseDeviceId(string deviceId)
    {
        string[] parts = deviceId.Split('\\');

        if(parts.Length < 3) return null;

        // The instance ID is the 64-bit node unique ID (EUI-64) from the bus information block
        if(!ulong.TryParse(parts[2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ulong guid))
            return null;

        string[] names = parts[1].Split('&');

        return new FireWireDevice
        {
            Guid = guid,

            // Windows does not expose the configuration ROM to user space, so the vendor ID is taken from the
            // company ID in the EUI-64, and the model ID cannot be known
            Vendor     = (uint)(guid >> 40),
            Model      = 0,
            VendorName = names.Length > 0 ? names[0].Trim() : null,
            ModelName  = names.Length > 1 ? names[1].Trim() : null
        };
    }

#region Nested type: FireWireDevice

    /// <summary>Information about a FireWire device</summary>
    internal struct FireWireDevice
    {
        /// <summary>Node unique ID</summary>
        internal ulong Guid;
        /// <summary>Vendor ID</summary>
        internal uint Vendor;
        /// <summary>Model ID</summary>
        internal uint Model;
        /// <summary>Vendor name</summary>
        internal string VendorName;
        /// <summary>Model name</summary>
        internal string ModelName;
    }

#endregion
}