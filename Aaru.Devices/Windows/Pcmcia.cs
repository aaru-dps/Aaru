// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Pcmcia.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Windows direct device access.
//
// --[ Description ] ----------------------------------------------------------
//
//     Contains code to access PCMCIA device information under Windows.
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
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace Aaru.Devices.Windows;

/// <summary>Implements functions for getting information about devices attached to a PCMCIA socket</summary>
[SupportedOSPlatform("windows")]
static class Pcmcia
{
    /// <summary>How many levels of the device tree to walk up looking for the PCMCIA device node</summary>
    const int MAX_PARENT_LEVELS = 8;
    /// <summary>Enumerator of the device nodes created by the PCMCIA bus driver</summary>
    const string ENUMERATOR_PCMCIA = "PCMCIA\\";
    /// <summary>Prefix of the devices the PCMCIA bus driver creates for each controller</summary>
    const string CONTROLLER_PATH = @"\\.\Pcmcia";
    /// <summary>Most controllers to look for</summary>
    const int MAX_CONTROLLERS = 16;
    /// <summary>Most sockets to look for in a controller</summary>
    const int MAX_SOCKETS = 16;
    /// <summary>Size of PCMCIA_SOCKET_INFORMATION</summary>
    const int SOCKET_INFORMATION_SIZE = 172;
    /// <summary>Offset of TupleCrc in PCMCIA_SOCKET_INFORMATION</summary>
    const int TUPLE_CRC_OFFSET = 2;
    /// <summary>Offset of CardInSocket in PCMCIA_SOCKET_INFORMATION</summary>
    const int CARD_IN_SOCKET_OFFSET = 166;
    /// <summary>Most CIS bytes to read, same as in Linux</summary>
    const int MAX_CIS_SIZE = 65536;

    /// <summary>Finds the PCMCIA card that a drive is in, and gets its Card Information Structure</summary>
    /// <param name="drivePath">Drive path</param>
    /// <param name="cis">Card Information Structure, or <c>null</c> if the PCMCIA bus driver cannot give it</param>
    /// <returns><c>true</c> if the drive is a PCMCIA card, <c>false</c> otherwise</returns>
    internal static bool FindDrivePath(string drivePath, out byte[] cis)
    {
        cis = null;

        string deviceId = FindPcmciaDeviceId(drivePath);

        if(deviceId is null) return false;

        // Device ID is PCMCIA\Manufacturer-Product[-DEVn]-CRC, where CRC is the tuple CRC of the card
        string[] parts = deviceId.Split('\\');
        int      dash  = parts.Length > 1 ? parts[1].LastIndexOf('-') : -1;

        ushort crc = 0;

        bool hasCrc = dash >= 0 &&
                      ushort.TryParse(parts[1][(dash + 1)..],
                                      NumberStyles.HexNumber,
                                      CultureInfo.InvariantCulture,
                                      out crc);

        List<(string controller, ushort socket, ushort crc)> cards = GetCardsInSockets();

        (string controller, ushort socket, ushort crc)? card = null;

        if(hasCrc)
        {
            foreach((string controller, ushort socket, ushort crc) candidate in cards)
            {
                if(candidate.crc != crc) continue;

                card = candidate;

                break;
            }
        }

        // If the card cannot be matched by its CRC, it can still be told apart when it is the only one
        if(card is null && cards.Count == 1) card = cards[0];

        if(card is not null) cis = GetTupleData(card.Value.controller, card.Value.socket);

        return true;
    }

    /// <summary>Walks the device tree up from a drive looking for the device node created by the PCMCIA bus driver</summary>
    /// <param name="drivePath">Drive path</param>
    /// <returns>Device ID of the PCMCIA device node, or <c>null</c> if the drive is not a PCMCIA card</returns>
    static string FindPcmciaDeviceId(string drivePath)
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

            // The PCMCIA card is the drive itself, or the controller the drive is attached to
            for(int i = 0; i < MAX_PARENT_LEVELS; i++)
            {
                string deviceId = Usb.GetDeviceId(devInst);

                if(deviceId is null) break;

                if(deviceId.StartsWith(ENUMERATOR_PCMCIA, StringComparison.OrdinalIgnoreCase)) return deviceId;

                if(!Usb.GetParent(devInst, out devInst)) break;
            }
        }

        return null;
    }

    /// <summary>Gets all the PCMCIA sockets that hold a card</summary>
    /// <returns>Controller path, socket number and tuple CRC of each card</returns>
    static List<(string controller, ushort socket, ushort crc)> GetCardsInSockets()
    {
        List<(string controller, ushort socket, ushort crc)> cards = [];

        for(int c = 0; c < MAX_CONTROLLERS; c++)
        {
            string controller = CONTROLLER_PATH + c.ToString(CultureInfo.InvariantCulture);

            using SafeFileHandle handle = OpenController(controller);

            if(handle.IsInvalid) break;

            for(ushort socket = 0; socket < MAX_SOCKETS; socket++)
            {
                byte[] info = new byte[SOCKET_INFORMATION_SIZE];
                BitConverter.TryWriteBytes(info.AsSpan(0, 2), socket);

                if(!Extern.DeviceIoControl(handle,
                                           WindowsIoctl.IoctlPcmciaSocketInformation,
                                           info,
                                           SOCKET_INFORMATION_SIZE,
                                           info,
                                           SOCKET_INFORMATION_SIZE,
                                           out _,
                                           IntPtr.Zero))
                    break;

                if(info[CARD_IN_SOCKET_OFFSET] == 0) continue;

                cards.Add((controller, socket, BitConverter.ToUInt16(info, TUPLE_CRC_OFFSET)));
            }
        }

        return cards;
    }

    /// <summary>Gets the Card Information Structure of the card in a PCMCIA socket</summary>
    /// <param name="controller">Controller path</param>
    /// <param name="socket">Socket number</param>
    /// <returns>Card Information Structure, or <c>null</c> if it cannot be read</returns>
    static byte[] GetTupleData(string controller, ushort socket)
    {
        using SafeFileHandle handle = OpenController(controller);

        if(handle.IsInvalid) return null;

        byte[] request = BitConverter.GetBytes(socket);
        byte[] buffer  = new byte[MAX_CIS_SIZE];

        if(!Extern.DeviceIoControl(handle,
                                   WindowsIoctl.IoctlPcmciaGetTupleData,
                                   request,
                                   (uint)request.Length,
                                   buffer,
                                   MAX_CIS_SIZE,
                                   out uint returned,
                                   IntPtr.Zero) ||
           returned == 0)
            return null;

        byte[] cis = new byte[Math.Min(returned, MAX_CIS_SIZE)];
        Array.Copy(buffer, 0, cis, 0, cis.Length);

        return cis;
    }

    /// <summary>Opens a PCMCIA controller for querying</summary>
    /// <param name="controller">Controller path</param>
    /// <returns>Handle to the controller, invalid if it does not exist</returns>
    static SafeFileHandle OpenController(string controller)
    {
        // No access rights are needed, the PCMCIA IOCTLs are FILE_ANY_ACCESS
        return Extern.CreateFile(controller,
                                 0,
                                 FileShare.Read | FileShare.Write,
                                 IntPtr.Zero,
                                 FileMode.OpenExisting,
                                 0,
                                 IntPtr.Zero);
    }
}