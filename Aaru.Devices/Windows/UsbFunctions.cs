// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : UsbFunctions.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Windows direct device access.
//
// --[ Description ] ----------------------------------------------------------
//
//     Contains code to access USB device information under Windows.
//
// --[ License ] --------------------------------------------------------------
//
//     This library is free software; you can redistribute it and/or modify
//     it under the terms of the GNU Lesser General internal License as
//     published by the Free Software Foundation; either version 2.1 of the
//     License, or (at your option) any later version.
//
//     This library is distributed in the hope that it will be useful, but
//     WITHOUT ANY WARRANTY; without even the implied warranty of
//     MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU
//     Lesser General internal License for more details.
//
//     You should have received a copy of the GNU Lesser General Public
//     License along with this library; if not, see <http://www.gnu.org/licenses/>.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// Copyright © 2007 Fort Hood TX, herethen, Public Domain
// ****************************************************************************/

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;

namespace Aaru.Devices.Windows;

//
// A place for "higher level" related functions
// You might not want to keep these in the USB class... your choice
//
// TODO: Even after cleaning, refactoring and xml-documenting, this code needs some love
/// <summary>Implements functions for getting and accessing information from the USB bus</summary>
[SuppressMessage("ReSharper", "UnusedMember.Global")]
static partial class Usb
{
    const          int    IOCTL_STORAGE_GET_DEVICE_NUMBER = 0x2D1080;
    internal const string GUID_DEVINTERFACE_DISK          = "53f56307-b6bf-11d0-94f2-00a0c91efb8b";
    internal const string GUID_DEVINTERFACE_CDROM         = "53f56308-b6bf-11d0-94f2-00a0c91efb8b";
    internal const string GUID_DEVINTERFACE_FLOPPY        = "53f56311-b6bf-11d0-94f2-00a0c91efb8b";
    internal const string GUID_DEVINTERFACE_TAPE          = "53f5630b-b6bf-11d0-94f2-00a0c91efb8b";

    /// <summary>Get a list of all connected devices</summary>
    /// <returns>List of usb devices</returns>
    internal static List<UsbDevice> GetConnectedDevices()
    {
        var devList = new List<UsbDevice>();

        foreach(UsbController controller in GetHostControllers()) ListHub(controller.GetRootHub(), devList);

        return devList;
    }

    /// <summary>private routine for enumerating a hub</summary>
    /// <param name="hub">Hub</param>
    /// <param name="devList">Device list</param>
    static void ListHub(UsbHub hub, ICollection<UsbDevice> devList)
    {
        foreach(UsbPort port in hub.GetPorts())
        {
            if(port.IsHub)
                ListHub(port.GetHub(), devList);
            else
            {
                if(port.IsDeviceConnected) devList.Add(port.GetDevice());
            }
        }
    }

    /// <summary>Find a device based upon it's DriverKeyName</summary>
    /// <param name="driverKeyName">DriverKeyName</param>
    /// <returns>USB device</returns>
    internal static UsbDevice FindDeviceByDriverKeyName(string driverKeyName)
    {
        UsbDevice foundDevice = null;

        foreach(UsbController controller in GetHostControllers())
        {
            SearchHubDriverKeyName(controller.GetRootHub(), ref foundDevice, driverKeyName);

            if(foundDevice != null) break;
        }

        return foundDevice;
    }

    /// <summary>Finds a device connected to a specified hub by it's DriverKeyName</summary>
    /// <param name="hub">Hub</param>
    /// <param name="foundDevice">UsbDevice</param>
    /// <param name="driverKeyName">DriverKeyName</param>
    static void SearchHubDriverKeyName(UsbHub hub, ref UsbDevice foundDevice, string driverKeyName)
    {
        foreach(UsbPort port in hub.GetPorts())
        {
            if(port.IsHub)
                SearchHubDriverKeyName(port.GetHub(), ref foundDevice, driverKeyName);
            else
            {
                if(!port.IsDeviceConnected) continue;

                UsbDevice device = port.GetDevice();

                if(device.DeviceDriverKey != driverKeyName) continue;

                foundDevice = device;

                break;
            }
        }
    }

    /// <summary>Find a device based upon it's Instance ID</summary>
    /// <param name="instanceId">Device instance ID</param>
    /// <returns>USB device</returns>
    static UsbDevice FindDeviceByInstanceId(string instanceId)
    {
        UsbDevice foundDevice = null;

        foreach(UsbController controller in GetHostControllers())
        {
            SearchHubInstanceId(controller.GetRootHub(), ref foundDevice, instanceId);

            if(foundDevice != null) break;
        }

        return foundDevice;
    }

    /// <summary>private routine for enumerating a hub</summary>
    /// <param name="hub">Hub</param>
    /// <param name="foundDevice">USB device</param>
    /// <param name="instanceId">Device instance ID</param>
    static void SearchHubInstanceId(UsbHub hub, ref UsbDevice foundDevice, string instanceId)
    {
        foreach(UsbPort port in hub.GetPorts())
        {
            if(port.IsHub)
                SearchHubInstanceId(port.GetHub(), ref foundDevice, instanceId);
            else
            {
                if(!port.IsDeviceConnected) continue;

                UsbDevice device = port.GetDevice();

                if(device.InstanceId != instanceId) continue;

                foundDevice = device;

                break;
            }
        }
    }

    [LibraryImport("setupapi.dll")]
    private static partial int CM_Get_Parent(out uint pdnDevInst, uint dnDevInst, int ulFlags);

    [LibraryImport("setupapi.dll", EntryPoint = "CM_Get_Device_IDW")]
    private static partial int CM_Get_Device_ID(uint dnDevInst, IntPtr buffer, int bufferLen, int ulFlags);

    /// <summary>Gets the parent of a device node</summary>
    /// <param name="devInst">Device node</param>
    /// <param name="parent">Parent device node</param>
    /// <returns><c>true</c> if the device node has a parent, <c>false</c> otherwise</returns>
    internal static bool GetParent(uint devInst, out uint parent) => CM_Get_Parent(out parent, devInst, 0) == 0;

    /// <summary>Gets the device instance ID of a device node</summary>
    /// <param name="devInst">Device node</param>
    /// <returns>Device instance ID, or <c>null</c> if it could not be retrieved</returns>
    internal static string GetDeviceId(uint devInst)
    {
        nint ptrInstanceBuf = Marshal.AllocHGlobal(BUFFER_SIZE);

        // Buffer length is in characters
        int    ret        = CM_Get_Device_ID(devInst, ptrInstanceBuf, BUFFER_SIZE / 2, 0);
        string instanceId = ret == 0 ? Marshal.PtrToStringUni(ptrInstanceBuf) : null;

        Marshal.FreeHGlobal(ptrInstanceBuf);

        return instanceId;
    }

    /// <summary>Find a device based upon a Drive Letter</summary>
    /// <param name="driveLetter">Drive letter</param>
    /// <param name="deviceGuid">Device GUID</param>
    /// <returns>USB device</returns>
    internal static UsbDevice FindDriveLetter(string driveLetter, string deviceGuid)
    {
        // We start by getting the unique DeviceNumber of the given
        // DriveLetter.  We'll use this later to find a matching
        // DevicePath "symbolic name"
        int devNum = GetDeviceNumber(@"\\.\" + driveLetter.TrimEnd('\\'));

        return devNum < 0 ? null : FindDeviceNumber(devNum, deviceGuid);
    }

    /// <summary>Find a device based upon a Drive Path</summary>
    /// <param name="drivePath">Drive path</param>
    /// <param name="deviceGuid">Device GUID</param>
    /// <returns>USB device</returns>
    internal static UsbDevice FindDrivePath(string drivePath, string deviceGuid)
    {
        // We start by getting the unique DeviceNumber of the given
        // DriveLetter.  We'll use this later to find a matching
        // DevicePath "symbolic name"
        int devNum = GetDeviceNumber(drivePath);

        return devNum < 0 ? null : FindDeviceNumber(devNum, deviceGuid);
    }

    /// <summary>Find a device based upon a Device Number</summary>
    /// <param name="devNum">Device Number</param>
    /// <param name="deviceGuid">Device GUID</param>
    /// <returns>USB device</returns>
    static UsbDevice FindDeviceNumber(int devNum, string deviceGuid)
    {
        if(!FindDevInst(devNum, deviceGuid, out uint devInst)) return null;

        // current InstanceID is at the "USBSTOR" level, so we
        // need up "move up" one level to get to the "USB" level
        if(!GetParent(devInst, out uint parent)) return null;

        // Now we get the InstanceID of the USB level device
        string instanceId = GetDeviceId(parent);

        // Did we find an InterfaceID of a USB device?
        return instanceId?.StartsWith("USB\\", StringComparison.Ordinal) == true
                   ? FindDeviceByInstanceId(instanceId)
                   : null;
    }

    /// <summary>Finds the device node that exposes the given device number on the given device interface</summary>
    /// <param name="devNum">Device number, as returned by <see cref="GetDeviceNumber" /></param>
    /// <param name="deviceGuid">Device interface GUID</param>
    /// <param name="devInst">Device node</param>
    /// <returns><c>true</c> if the device node was found, <c>false</c> otherwise</returns>
    internal static bool FindDevInst(int devNum, string deviceGuid, out uint devInst)
    {
        devInst = 0;
        bool found    = false;
        Guid diskGuid = new Guid(deviceGuid);

        // We start at the "root" of the device tree and look for all
        // devices that match the interface GUID of a disk
        IntPtr h = SetupDiGetClassDevs(ref diskGuid, 0, IntPtr.Zero, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);

        if(h == _invalidHandleValue) return false;

        bool success;
        var  i = 0;

        do
        {
            // create a Device Interface Data structure
            var dia = new SpDeviceInterfaceData();
            dia.cbSize = Marshal.SizeOf(dia);

            // start the enumeration
            success = SetupDiEnumDeviceInterfaces(h, IntPtr.Zero, ref diskGuid, i, ref dia);

            if(success)
            {
                // build a DevInfo Data structure
                var da = new SpDevinfoData();
                da.cbSize = Marshal.SizeOf(da);

                // build a Device Interface Detail Data structure
                var didd = new SpDeviceInterfaceDetailData
                {
                    cbSize = IntPtr.Size == 8 ? 8 : 4 + Marshal.SystemDefaultCharSize
                };

                // now we can get some more detailed information
                var nRequiredSize = 0;

                if(SetupDiGetDeviceInterfaceDetail(h, ref dia, ref didd, BUFFER_SIZE, ref nRequiredSize, ref da) &&
                   GetDeviceNumber(didd.DevicePath) == devNum)
                {
                    devInst = da.DevInst;
                    found   = true;

                    break;
                }
            }

            i++;
        } while(success);

        SetupDiDestroyDeviceInfoList(h);

        return found;
    }

    /// <summary>return a unique device number for the given device path</summary>
    /// <param name="devicePath">Device path</param>
    /// <returns>Device number</returns>
    internal static int GetDeviceNumber(string devicePath)
    {
        int ans = -1;

        IntPtr h = CreateFile(devicePath.TrimEnd('\\'), 0, 0, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);

        if(h == _invalidHandleValue) return ans;

        var    sdn    = new StorageDeviceNumber();
        int    nBytes = Marshal.SizeOf(sdn);
        IntPtr ptrSdn = Marshal.AllocHGlobal(nBytes);

        if(DeviceIoControl(h, IOCTL_STORAGE_GET_DEVICE_NUMBER, IntPtr.Zero, 0, ptrSdn, nBytes, out _, IntPtr.Zero))
        {
            sdn = (StorageDeviceNumber)(Marshal.PtrToStructure(ptrSdn, typeof(StorageDeviceNumber)) ??
                                        default(StorageDeviceNumber));

            // just my way of combining the relevant parts of the
            // STORAGE_DEVICE_NUMBER into a single number
            ans = (sdn.DeviceType << 8) + sdn.DeviceNumber;
        }

        Marshal.FreeHGlobal(ptrSdn);
        CloseHandle(h);

        return ans;
    }

#region Nested type: StorageDeviceNumber

    [StructLayout(LayoutKind.Sequential)]
    readonly struct StorageDeviceNumber
    {
        internal readonly int DeviceType;
        internal readonly int DeviceNumber;
        internal readonly int PartitionNumber;
    }

#endregion
}