// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : KryoFluxBoards.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : macOS direct device access.
//
// --[ Description ] ----------------------------------------------------------
//
//     Finds KryoFlux boards in the IOKit registry.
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
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Runtime.Versioning;
using Aaru.Devices.KryoFlux;

namespace Aaru.Devices.MacOS;

/// <summary>
///     Finds KryoFlux boards on macOS, in the IOKit registry, without opening them: each USB device's descriptors, and the
///     callout serial port (/dev/cu.*) the CDC-ACM driver made of it
/// </summary>
[SupportedOSPlatform("macos")]
public static partial class KryoFluxBoards
{
    const string IOKIT          = "/System/Library/Frameworks/IOKit.framework/IOKit";
    const string CORE_FOUNDATION = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";

    const uint   UTF8                     = 0x08000100;
    const int    NUMBER_SINT64            = 4;
    const uint   ITERATE_RECURSIVELY      = 1;
    const string SERVICE_PLANE            = "IOService";

    /// <summary>Every KryoFlux board plugged in</summary>
    /// <returns>The boards, by USB location</returns>
    public static Board[] GetList()
    {
        List<Board> boards = [];

        if(IOServiceGetMatchingServices(0, IOServiceMatching("IOUSBHostDevice"), out uint iterator) != 0) return [];

        try
        {
            uint device;

            while((device = IOIteratorNext(iterator)) != 0)
            {
                try
                {
                    if(Look(device) is { } board) boards.Add(board);
                }
                finally
                {
                    IOObjectRelease(device);
                }
            }
        }
        finally
        {
            IOObjectRelease(iterator);
        }

        boards.Sort(static (a, b) => string.CompareOrdinal(a.UsbPort, b.UsbPort));

        return boards.ToArray();
    }

    /// <summary>The board a USB device is, if one</summary>
    static Board? Look(uint device)
    {
        if(Number(device, "idVendor") is not { } vendor || Number(device, "idProduct") is not { } product) return null;

        long   bcd           = Number(device, "bcdDevice") ?? 0;
        string productString = Text(device, "USB Product Name", false) ?? Text(device, "kUSBProductString", false);
        string port          = Text(device, "IOCalloutDevice", true);
        long   location      = Number(device, "locationID") ?? 0;

        if(Boards.Classify((ushort)vendor, (ushort)product, (ushort)bcd, productString, port != null) is not
           { } state)
            return null;

        string serial = state == BoardState.Maat
                            ? Text(device, "USB Serial Number", false) ?? Text(device, "kUSBSerialNumberString", false)
                            : null;

        string usbPort = $"{location:x8}";

        // The official firmware has no serial port: it is named by its USB location, never opened
        return new Board(port ?? Boards.USB_LOCATION + usbPort, state, serial ?? "", usbPort, (ushort)bcd);
    }

    /// <summary>A number property of a device</summary>
    static long? Number(uint device, string key)
    {
        nint value = Property(device, key, false);

        if(value == 0) return null;

        try
        {
            return CFGetTypeID(value) == CFNumberGetTypeID() && CFNumberGetValue(value, NUMBER_SINT64, out long number)
                       ? number
                       : null;
        }
        finally
        {
            CFRelease(value);
        }
    }

    /// <summary>A text property of a device, or of the first of its children that has it</summary>
    static string Text(uint device, string key, bool children)
    {
        nint value = Property(device, key, children);

        if(value == 0) return null;

        try
        {
            if(CFGetTypeID(value) != CFStringGetTypeID()) return null;

            byte[] buffer = new byte[1024];

            return CFStringGetCString(value, buffer, buffer.Length, UTF8)
                       ? System.Text.Encoding.UTF8.GetString(buffer, 0, Array.IndexOf(buffer, (byte)0))
                       : null;
        }
        finally
        {
            CFRelease(value);
        }
    }

    static nint Property(uint device, string key, bool children)
    {
        nint name = CFStringCreateWithCString(0, key, UTF8);

        try
        {
            return children
                       ? IORegistryEntrySearchCFProperty(device, SERVICE_PLANE, name, 0, ITERATE_RECURSIVELY)
                       : IORegistryEntryCreateCFProperty(device, name, 0, 0);
        }
        finally
        {
            CFRelease(name);
        }
    }

#region Native

    [LibraryImport(IOKIT, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint IOServiceMatching(string name);

    [LibraryImport(IOKIT)]
    private static partial int IOServiceGetMatchingServices(uint mainPort, nint matching, out uint iterator);

    [LibraryImport(IOKIT)]
    private static partial uint IOIteratorNext(uint iterator);

    [LibraryImport(IOKIT)]
    private static partial int IOObjectRelease(uint entry);

    [LibraryImport(IOKIT)]
    private static partial nint IORegistryEntryCreateCFProperty(uint entry, nint key, nint allocator, uint options);

    [LibraryImport(IOKIT, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint IORegistryEntrySearchCFProperty(uint entry, string plane, nint key, nint allocator,
                                                                uint options);

    [LibraryImport(CORE_FOUNDATION, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint CFStringCreateWithCString(nint allocator, string text, uint encoding);

    [LibraryImport(CORE_FOUNDATION)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static partial bool CFStringGetCString(nint text, byte[] buffer, nint size, uint encoding);

    [LibraryImport(CORE_FOUNDATION)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static partial bool CFNumberGetValue(nint number, int type, out long value);

    [LibraryImport(CORE_FOUNDATION)]
    private static partial nuint CFGetTypeID(nint value);

    [LibraryImport(CORE_FOUNDATION)]
    private static partial nuint CFStringGetTypeID();

    [LibraryImport(CORE_FOUNDATION)]
    private static partial nuint CFNumberGetTypeID();

    [LibraryImport(CORE_FOUNDATION)]
    private static partial void CFRelease(nint value);

#endregion
}