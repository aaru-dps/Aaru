// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : UsbDevices.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Windows direct device access.
//
// --[ Description ] ----------------------------------------------------------
//
//     Finds USB devices, and their serial ports, through SetupAPI.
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
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Aaru.Devices.Serial;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace Aaru.Devices.Windows;

/// <summary>
///     Finds USB devices on Windows through SetupAPI, without opening them: each present one's hardware ID, the COM port
///     its serial driver made of it, and where it is plugged in
/// </summary>
[SupportedOSPlatform("windows")]
public static partial class UsbDevices
{
    const uint DIGCF_PRESENT    = 0x02;
    const uint DIGCF_ALLCLASSES = 0x04;

    const uint SPDRP_HARDWAREID     = 0x01;
    const uint SPDRP_LOCATION_PATHS = 0x23;

    const uint DICS_FLAG_GLOBAL = 1;
    const uint DIREG_DEV        = 1;
    const uint KEY_READ         = 0x20019;

    const uint CR_SUCCESS                    = 0;
    const uint REG_DISPOSITION_OPEN_EXISTING = 1;
    const uint CM_REGISTRY_HARDWARE          = 0;

    /// <summary>DEVPKEY_Device_BusReportedDeviceDesc: the product string the device reports</summary>
    static readonly DevPropKey _busReportedDescription = new()
    {
        Fmtid = new Guid("540b947e-8b40-45bc-a8a2-6a0b894cbda2"),
        Pid   = 4
    };

    /// <summary>Every USB device plugged in</summary>
    /// <returns>The devices, by USB location</returns>
    public static UsbDevice[] GetList()
    {
        List<UsbDevice> devices = [];

        nint set = SetupDiGetClassDevs(0, "USB", 0, DIGCF_PRESENT | DIGCF_ALLCLASSES);

        if(set == -1) return [];

        try
        {
            DevInfoData data = new()
            {
                Size = (uint)Marshal.SizeOf<DevInfoData>()
            };

            for(uint i = 0; SetupDiEnumDeviceInfo(set, i, ref data); i++)
            {
                if(Look(set, ref data) is { } found) devices.Add(found);
            }
        }
        finally
        {
            SetupDiDestroyDeviceInfoList(set);
        }

        devices.Sort(static (a, b) => string.CompareOrdinal(a.UsbPort, b.UsbPort));

        return devices.ToArray();
    }

    /// <summary>What a USB device is, if its hardware ID names its vendor and product</summary>
    static UsbDevice? Look(nint set, ref DevInfoData data)
    {
        // USB\VID_vvvv&PID_pppp&REV_rrrr comes first
        string hardwareId = Strings(set, ref data, SPDRP_HARDWAREID).FirstOrDefault();

        if(hardwareId is null                     ||
           !Field(hardwareId, "VID_", out ushort vendor) ||
           !Field(hardwareId, "PID_", out ushort product))
            return null;

        Field(hardwareId, "REV_", out ushort revision);

        string port          = PortName(set, ref data) ?? ChildPortName(data.DevInst);
        string productString = Property(set, ref data, _busReportedDescription);
        string instance      = InstanceId(set, ref data);
        string usbPort       = Strings(set, ref data, SPDRP_LOCATION_PATHS).FirstOrDefault() ?? instance;

        // A device with a serial number is named by it: the last part of its instance ID
        string serial = instance?[(instance.LastIndexOf('\\') + 1)..];

        // A device with no serial port is named by where it is plugged in
        return new UsbDevice(vendor, product, revision, productString, serial, port,
                             Serial.UsbDevices.USB_LOCATION + usbPort, usbPort);
    }

    /// <summary>A hexadecimal field of a hardware ID, such as VID_03EB</summary>
    static bool Field(string id, string name, out ushort value)
    {
        value = 0;

        int at = id.IndexOf(name, StringComparison.OrdinalIgnoreCase);

        return at >= 0 &&
               at + name.Length + 4 <= id.Length &&
               ushort.TryParse(id.AsSpan(at + name.Length, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture,
                               out value);
    }

    /// <summary>The COM port the serial driver made of a device, <c>null</c> if none</summary>
    static string PortName(nint set, ref DevInfoData data)
    {
        nint key = SetupDiOpenDevRegKey(set, ref data, DICS_FLAG_GLOBAL, 0, DIREG_DEV, KEY_READ);

        if(key == -1) return null;

        using RegistryKey registry = RegistryKey.FromHandle(new SafeRegistryHandle(key, true));

        return registry.GetValue("PortName") as string;
    }

    /// <summary>
    ///     The COM port the serial driver made of a child of a device, <c>null</c> if none: USB serial converters' bus
    ///     drivers, as FTDI's, make the port of a child device of their own (FTDIBUS\...), not of the USB device
    /// </summary>
    static string ChildPortName(uint devInst)
    {
        if(CM_Get_Child(out uint child, devInst, 0) != CR_SUCCESS) return null;

        do
        {
            if(CM_Open_DevNode_Key(child, KEY_READ, 0, REG_DISPOSITION_OPEN_EXISTING, out nint key,
                                   CM_REGISTRY_HARDWARE) !=
               CR_SUCCESS)
                continue;

            using RegistryKey registry = RegistryKey.FromHandle(new SafeRegistryHandle(key, true));

            if(registry.GetValue("PortName") is string port) return port;
        } while(CM_Get_Sibling(out child, child, 0) == CR_SUCCESS);

        return null;
    }

    static string InstanceId(nint set, ref DevInfoData data)
    {
        // UTF-16: the size is in characters
        byte[] buffer = new byte[1024];

        return SetupDiGetDeviceInstanceId(set, ref data, buffer, buffer.Length / 2, out int length)
                   ? System.Text.Encoding.Unicode.GetString(buffer, 0, Math.Max(0, length - 1) * 2)
                   : null;
    }

    /// <summary>A registry property of a device that holds strings</summary>
    static IEnumerable<string> Strings(nint set, ref DevInfoData data, uint property)
    {
        byte[] buffer = new byte[4096];

        if(!SetupDiGetDeviceRegistryProperty(set, ref data, property, out _, buffer, buffer.Length, out int length))
            return [];

        return System.Text.Encoding.Unicode.GetString(buffer, 0, length)
                     .Split('\0', StringSplitOptions.RemoveEmptyEntries);
    }

    /// <summary>A string property of a device</summary>
    static string Property(nint set, ref DevInfoData data, DevPropKey key)
    {
        byte[] buffer = new byte[1024];

        if(!SetupDiGetDeviceProperty(set, ref data, ref key, out _, buffer, buffer.Length, out int length, 0))
            return null;

        return System.Text.Encoding.Unicode.GetString(buffer, 0, length).TrimEnd('\0');
    }

#region Native

    [StructLayout(LayoutKind.Sequential)]
    struct DevInfoData
    {
        public uint  Size;
        public Guid  ClassGuid;
        public uint  DevInst;
        public nuint Reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct DevPropKey
    {
        public Guid Fmtid;
        public uint Pid;
    }

    [LibraryImport("setupapi.dll", EntryPoint = "SetupDiGetClassDevsW", SetLastError = true,
                   StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint SetupDiGetClassDevs(nint classGuid, string enumerator, nint parent, uint flags);

    [LibraryImport("setupapi.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetupDiEnumDeviceInfo(nint set, uint index, ref DevInfoData data);

    [LibraryImport("setupapi.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetupDiDestroyDeviceInfoList(nint set);

    [LibraryImport("setupapi.dll", EntryPoint = "SetupDiGetDeviceInstanceIdW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetupDiGetDeviceInstanceId(nint set, ref DevInfoData data, [Out] byte[] id, int size,
                                                           out int required);

    [LibraryImport("setupapi.dll", EntryPoint = "SetupDiGetDeviceRegistryPropertyW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetupDiGetDeviceRegistryProperty(nint   set, ref DevInfoData data, uint property,
                                                                 out uint type, [Out] byte[] buffer, int size,
                                                                 out int required);

    [LibraryImport("setupapi.dll", EntryPoint = "SetupDiGetDevicePropertyW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetupDiGetDeviceProperty(nint   set, ref DevInfoData data, ref DevPropKey key,
                                                         out uint type, [Out] byte[] buffer, int size,
                                                         out int required, uint flags);

    [LibraryImport("setupapi.dll", SetLastError = true)]
    private static partial nint SetupDiOpenDevRegKey(nint set, ref DevInfoData data, uint scope, uint profile,
                                                     uint keyType, uint access);

    [LibraryImport("cfgmgr32.dll")]
    private static partial uint CM_Get_Child(out uint child, uint devInst, uint flags);

    [LibraryImport("cfgmgr32.dll")]
    private static partial uint CM_Get_Sibling(out uint sibling, uint devInst, uint flags);

    [LibraryImport("cfgmgr32.dll")]
    private static partial uint CM_Open_DevNode_Key(uint     devInst, uint access, uint profile, uint disposition,
                                                    out nint key,     uint flags);

#endregion
}