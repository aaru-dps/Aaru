// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : GreaseweazleBoardOpener.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Devices.
//
// --[ Description ] ----------------------------------------------------------
//
//     Opens a Greaseweazle for a command or window, telling the user what goes wrong.
//
// --[ License ] --------------------------------------------------------------
//
//     This program is free software: you can redistribute it and/or modify
//     it under the terms of the GNU General Public License as
//     published by the Free Software Foundation, either version 3 of the
//     License, or (at your option) any later version.
//
//     This program is distributed in the hope that it will be useful,
//     but WITHOUT ANY WARRANTY; without even the implied warranty of
//     MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
//     GNU General Public License for more details.
//
//     You should have received a copy of the GNU General Public License
//     along with this program.  If not, see <http://www.gnu.org/licenses/>.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/

using Aaru.CommonTypes.Enums;
using Aaru.Devices.Greaseweazle;
using Aaru.Localization;
using Aaru.Logging;

namespace Aaru.Core.Devices.FloppyBoards;

/// <summary>
///     Opens Greaseweazle boards for the commands and windows that use them, telling the user what goes wrong
/// </summary>
public static class GreaseweazleBoardOpener
{
    /// <summary>
    ///     Connects to a Greaseweazle and asks its firmware what it is. Nothing is loaded into it, nor is its
    ///     firmware changed: a board in its bootloader, or with firmware too old, is opened as it is
    /// </summary>
    /// <param name="board">The board</param>
    /// <param name="user">Whoever is told what goes wrong</param>
    /// <param name="connection">Connection to it, <c>null</c> on error</param>
    /// <param name="firmware">What its firmware says of itself</param>
    /// <returns>Error number; the user has been told what went wrong</returns>
    public static ErrorNumber Open(GreaseweazleBoard board, IFloppyBoardUser user, out Connection connection,
                                   out FirmwareInfo firmware)
    {
        firmware = default(FirmwareInfo);

        ErrorNumber errno = Connection.Open(board.Path, out connection);

        if(errno == ErrorNumber.NoError)
        {
            errno = connection.GetFirmwareInfo(out firmware);

            if(errno != ErrorNumber.NoError)
            {
                connection.Dispose();
                connection = null;
            }
        }

        if(errno == ErrorNumber.NoError) return errno;

        user.Error(errno == ErrorNumber.AccessDenied
                       ? string.Format(UI.Cannot_open_0_permission_denied_udev_WithMarkup, board.Path)
                       : string.Format(UI.Could_not_open_device_error_0, Error.Print(errno)));

        return ErrorNumber.CannotOpenDevice;
    }

    /// <summary>
    ///     Whether Aaru can work with a Greaseweazle's firmware, telling the user why not: its bootloader only updates
    ///     it, and firmware too old lacks commands Aaru sends
    /// </summary>
    /// <param name="firmware">What its firmware says of itself</param>
    /// <param name="user">Whoever is told why not</param>
    /// <returns><c>true</c> if Aaru can work with it</returns>
    public static bool IsUsable(FirmwareInfo firmware, IFloppyBoardUser user)
    {
        if(Models.IsUsable(firmware)) return true;

        user.Error(firmware.IsMainFirmware == 0
                       ? UI.Greaseweazle_in_bootloader_WithMarkup
                       : string.Format(UI.Greaseweazle_firmware_0_too_old_WithMarkup,
                                       $"{firmware.Major}.{firmware.Minor}"));

        return false;
    }
}