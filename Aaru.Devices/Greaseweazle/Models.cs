// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Models.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Greaseweazle protocol.
//
// --[ Description ] ----------------------------------------------------------
//
//     Names of the Greaseweazle models and microcontrollers, as GET_INFO numbers them.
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

using Aaru.Helpers;

namespace Aaru.Devices.Greaseweazle;

/// <summary>
///     Names of what GET_INFO's firmware information numbers, as the official host tools give them
///     (greaseweazle/tools/info.py) and the firmware sets them (greaseweazle-firmware/src/mcu/*/board.c)
/// </summary>
public static class Models
{
    /// <summary>Hardware model of the Greaseweazle F1 and its variants, on an STM32F1</summary>
    public const byte F1 = 1;
    /// <summary>Hardware model of the Greaseweazle V4 and its variants, on an AT32F4</summary>
    public const byte V4 = 4;
    /// <summary>Hardware model of the Greaseweazle F7 and its variants, on an STM32F7</summary>
    public const byte F7 = 7;
    /// <summary>Hardware model of Adafruit's Greaseweazle-compatible floppy firmware</summary>
    public const byte ADAFRUIT = 8;

    /// <summary>Oldest firmware the official host tools work with: 0.31</summary>
    const ushort OLDEST_FIRMWARE = 31;

    /// <summary>
    ///     The firmware's information from GET_INFO's 32 bytes. Firmware too old to report its hardware model reports
    ///     0, and runs only on the F1: it is given as one, as the official host tools do.
    /// </summary>
    /// <param name="data">The 32 bytes after the answer</param>
    /// <returns>The information</returns>
    public static FirmwareInfo Parse(byte[] data)
    {
        FirmwareInfo info = Marshal.ByteArrayToStructureLittleEndian<FirmwareInfo>(data);

        if(info.HardwareModel == 0) info.HardwareModel = F1;

        return info;
    }

    /// <summary>
    ///     Whether Aaru can work with a firmware: the main one, not the bootloader, which only updates; as new as the
    ///     official host tools need, and with every command Aaru sends
    /// </summary>
    /// <param name="info">The firmware's information</param>
    /// <returns><c>true</c> if it can</returns>
    public static bool IsUsable(FirmwareInfo info)
    {
        return info.IsMainFirmware != 0                      &&
               (info.Major << 8 | info.Minor) >= OLDEST_FIRMWARE &&
               info.MaxCommand >= (byte)Command.GetPin;
    }

    /// <summary>Name of a model by its hardware model and submodel</summary>
    /// <param name="model">Hardware model</param>
    /// <param name="submodel">Hardware submodel</param>
    /// <returns>Its name, such as "Greaseweazle F7 Lightning"; <c>null</c> if the tools know no such model</returns>
    public static string Name(byte model, byte submodel)
    {
        string variant = Variant(model, submodel);

        // Adafruit's is not a Greaseweazle, only speaks its protocol
        return variant is null || model == ADAFRUIT ? variant : "Greaseweazle " + variant;
    }

    /// <summary>Name of a model by its hardware model and submodel, without the Greaseweazle's name before it</summary>
    /// <param name="model">Hardware model</param>
    /// <param name="submodel">Hardware submodel</param>
    /// <returns>Its name, such as "F7 Lightning"; <c>null</c> if the tools know no such model</returns>
    public static string Variant(byte model, byte submodel)
    {
        return model switch
               {
                   F1 => submodel switch
                         {
                             0 => "F1",
                             1 => "F1 Plus",
                             2 => "F1 Plus (Unbuffered)",
                             _ => null
                         },
                   V4 => submodel switch
                         {
                             0 => "V4",
                             1 => "V4 Slim",
                             2 => "V4.1",
                             _ => null
                         },
                   F7 => submodel switch
                         {
                             0 => "F7 v1",
                             1 => "F7 Plus (Ant Goffart, v1)",
                             2 => "F7 Lightning",
                             3 => "F7 v2",
                             4 => "F7 Plus (Ant Goffart, v2)",
                             5 => "F7 Lightning Plus",
                             6 => "F7 Slim",
                             7 => "F7 v3 \"Thunderbolt\"",
                             _ => null
                         },
                   ADAFRUIT => submodel == 0 ? "Adafruit Floppy Generic" : null,
                   _        => null
               };
    }

    /// <summary>
    ///     Name of a microcontroller. The AT32F4 firmware numbers its series; the STM32 firmware leaves the number at
    ///     0, and is told by the hardware model, which is the STM32 family it was built for.
    /// </summary>
    /// <param name="info">The firmware's information</param>
    /// <returns>Its name, <c>null</c> if not known</returns>
    public static string Microcontroller(FirmwareInfo info)
    {
        return info.McuId switch
               {
                   2 => "AT32F403",
                   4 => "AT32F413",
                   5 => "AT32F415",
                   7 => "AT32F403A",
                   8 => "AT32F407",
                   0 => info.HardwareModel switch
                        {
                            F1 => "STM32F1",
                            F7 => "STM32F7",
                            _  => null
                        },
                   _ => null
               };
    }
}