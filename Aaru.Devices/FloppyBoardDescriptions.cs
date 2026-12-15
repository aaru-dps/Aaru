// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FloppyBoardDescriptions.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Floppy boards.
//
// --[ Description ] ----------------------------------------------------------
//
//     How the device list describes floppy boards.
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

using Aaru.Devices.KryoFlux;

namespace Aaru.Devices;

/// <summary>
///     How the device list describes floppy boards, from what the board tells: the same words whether the board is
///     plugged in here or into an aaruremote server
/// </summary>
public static class FloppyBoardDescriptions
{
    /// <summary>Vendor a KryoFlux board is listed under</summary>
    public const string KRYOFLUX_VENDOR = "KryoFlux";
    /// <summary>Vendor a Greaseweazle is listed under</summary>
    public const string GREASEWEAZLE_VENDOR = "Greaseweazle";
    /// <summary>Vendor a SuperCard Pro is listed under</summary>
    public const string SUPERCARD_PRO_VENDOR = "SuperCard Pro";
    /// <summary>Bus every floppy board is listed on</summary>
    public const string BUS = "USB";

    /// <summary>A board that could not be opened or does not answer</summary>
    public static string NotAnswering => Localization.Greaseweazle_not_answering;

    /// <summary>A Greaseweazle that could not be opened or does not answer</summary>
    public static string GreaseweazleNotAnswering => Localization.Greaseweazle_not_answering;

    /// <summary>A SuperCard Pro that could not be opened or does not answer</summary>
    public static string SuperCardProNotAnswering => Localization.SuperCard_Pro_not_answering;

    /// <summary>A KryoFlux board, by what its firmware is</summary>
    /// <param name="state">What it is running</param>
    /// <returns>Such as "Running Ma'at"</returns>
    public static string KryoFlux(BoardState state)
    {
        return state switch
        {
            BoardState.Maat                => Localization.KryoFlux_running_Maat,
            BoardState.BootRom             => Localization.KryoFlux_boot_ROM_firmware_not_loaded,
            BoardState.BootRomHeldByDriver => Localization.KryoFlux_boot_ROM_held_by_another_driver,
            _                              => Localization.KryoFlux_official_firmware_press_RESET
        };
    }

    /// <summary>A Greaseweazle's model and firmware</summary>
    /// <param name="model">Hardware model</param>
    /// <param name="submodel">Hardware submodel</param>
    /// <param name="version">Firmware version, as major.minor</param>
    /// <param name="bootloader">Whether it runs its bootloader</param>
    /// <param name="usable">Whether Aaru can work with its firmware</param>
    /// <returns>Such as "F7 Lightning (firmware 1.6)"</returns>
    public static string Greaseweazle(byte model, byte submodel, string version, bool bootloader, bool usable)
    {
        string name = Devices.Greaseweazle.Models.Variant(model, submodel) ??
                      string.Format(Localization.Greaseweazle_unknown_model_0, $"{model}.{submodel}");

        if(bootloader) return string.Format(Localization.Greaseweazle_0_bootloader_1, name, version);

        return string.Format(usable
                                 ? Localization.Greaseweazle_0_firmware_1
                                 : Localization.Greaseweazle_0_firmware_1_too_old,
                             name,
                             version);
    }

    /// <summary>A SuperCard Pro's versions</summary>
    /// <param name="hardware">Hardware version, as major.minor</param>
    /// <param name="firmware">Firmware version, as major.minor</param>
    /// <returns>Such as "Hardware 1.0, firmware 1.3"</returns>
    public static string SuperCardPro(string hardware, string firmware)
    {
        return string.Format(Localization.SuperCard_Pro_hardware_0_firmware_1, hardware, firmware);
    }

    /// <summary>A floppy board as a row of the device list</summary>
    /// <param name="path">Path it is opened by</param>
    /// <param name="vendor">Vendor it is listed under</param>
    /// <param name="model">What it is, as described here</param>
    /// <param name="serial">Its serial number</param>
    /// <param name="supported">Whether Aaru can work with it</param>
    /// <returns>The row</returns>
    public static DeviceInfo Row(string path, string vendor, string model, string serial, bool supported)
    {
        return new()
        {
            Path      = path,
            Vendor    = vendor,
            Model     = model,
            Serial    = serial,
            Bus       = BUS,
            Supported = supported
        };
    }
}