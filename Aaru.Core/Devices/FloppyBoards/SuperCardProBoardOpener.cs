// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : SuperCardProBoardOpener.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Devices.
//
// --[ Description ] ----------------------------------------------------------
//
//     Opens a SuperCard Pro for a command or window, telling the user what goes wrong.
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
using Aaru.Devices.SuperCardPro;
using Aaru.Localization;
using Aaru.Logging;

namespace Aaru.Core.Devices.FloppyBoards;

/// <summary>
///     Opens SuperCard Pro boards for the commands and windows that use them, telling the user what goes wrong
/// </summary>
public static class SuperCardProBoardOpener
{
    /// <summary>Connects to a SuperCard Pro and asks it its versions. Nothing is loaded into it, nor changed.</summary>
    /// <param name="board">The board</param>
    /// <param name="user">Whoever is told what goes wrong</param>
    /// <param name="connection">Connection to it, <c>null</c> on error</param>
    /// <param name="hardware">Its hardware version, as it answers it</param>
    /// <param name="firmware">Its firmware version, as it answers it</param>
    /// <returns>Error number; the user has been told what went wrong</returns>
    public static ErrorNumber Open(SuperCardProBoard board, IFloppyBoardUser user, out Connection connection,
                                   out byte hardware, out byte firmware)
    {
        hardware = 0;
        firmware = 0;

        ErrorNumber errno = Connection.Open(board.Path, out connection);

        if(errno == ErrorNumber.NoError)
        {
            errno = connection.GetInfo(out hardware, out firmware);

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
}