// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : KryoFluxBoard.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Commands.
//
// --[ Description ] ----------------------------------------------------------
//
//     Opens a KryoFlux board for a command: resets, checks and loads Ma'at as needed, telling the user.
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
// Copyright © 2021-2026 Rebecca Wallander
// ****************************************************************************/

using System;
using System.Linq;
using Aaru.CommonTypes.Enums;
using Aaru.Core;
using Aaru.Core.Devices.KryoFlux;
using Aaru.Devices.Greaseweazle;
using Aaru.Devices.KryoFlux;
using Aaru.Localization;
using Aaru.Logging;
using Spectre.Console;

namespace Aaru.Commands;

/// <summary>Opens KryoFlux boards for the commands that use them, telling the user what happens</summary>
static class KryoFluxBoard
{
    /// <summary>Longest wait for the user to reset a board running the official firmware, in milliseconds</summary>
    const int RESET_TIMEOUT = 60000;

    /// <summary>Longest wait for a new serial port to be given its permissions, in milliseconds</summary>
    const int PERMISSIONS_TIMEOUT = 2000;

    /// <summary>
    ///     Gets a board running Ma'at and connects to it: a board running the official firmware is waited on until the
    ///     user resets it, and Ma'at is loaded into a board in its boot ROM, after warning and asking the first time
    /// </summary>
    /// <param name="board">The board, in any state</param>
    /// <param name="running">The board running Ma'at</param>
    /// <param name="connection">Connection to it, <c>null</c> on error</param>
    /// <returns>Error number; the user has been told what went wrong</returns>
    public static ErrorNumber Open(Board board, out Board running, out Connection connection)
    {
        running    = board;
        connection = null;

        if(board.State == BoardState.BootRomHeldByDriver)
        {
            HeldByDriver();

            return ErrorNumber.CannotOpenDevice;
        }

        if(board.State == BoardState.OfficialFirmware)
        {
            AaruLogging.WriteLine(UI.KryoFlux_runs_official_firmware_press_RESET_WithMarkup);

            Board? reset = null;

            Core.Spectre.ProgressSingleSpinner(ctx =>
            {
                ctx.AddTask(UI.KryoFlux_runs_official_firmware_press_RESET_WithMarkup).IsIndeterminate();
                reset = Boards.WaitFor(board.UsbPort, BoardState.BootRom, RESET_TIMEOUT);
            });

            if(reset is null)
            {
                // Reset, but back as a boot ROM another driver holds
                if(Boards.GetList().Any(b => b.UsbPort == board.UsbPort && b.State == BoardState.BootRomHeldByDriver))
                {
                    HeldByDriver();

                    return ErrorNumber.CannotOpenDevice;
                }

                AaruLogging.Error(UI.KryoFlux_board_was_not_reset_WithMarkup);

                return ErrorNumber.CannotOpenDevice;
            }

            board = reset.Value;

            ErrorNumber usable = Boards.WaitUntilUsable(board.Path, PERMISSIONS_TIMEOUT);

            if(usable != ErrorNumber.NoError)
            {
                AaruLogging.Error(usable == ErrorNumber.AccessDenied
                                      ? string.Format(UI.Cannot_open_0_permission_denied_udev_WithMarkup, board.Path)
                                      : string.Format(UI.Could_not_open_device_error_0, Error.Print(usable)));

                return ErrorNumber.CannotOpenDevice;
            }
        }

        if(board.State == BoardState.BootRom)
        {
            ErrorNumber identified = Maat.Identify(board, out uint chipId);

            switch(identified)
            {
                case ErrorNumber.NoError:
                    break;
                case ErrorNumber.NotSupported:
                    AaruLogging.Error(string.Format(UI.Not_a_KryoFlux_chip_ID_0_WithMarkup, $"{chipId:X8}"));

                    return ErrorNumber.CannotOpenDevice;
                case ErrorNumber.AccessDenied:
                    AaruLogging.Error(string.Format(UI.Cannot_open_0_permission_denied_udev_WithMarkup, board.Path));

                    return ErrorNumber.CannotOpenDevice;
                default:
                    AaruLogging.Error(string.Format(UI.Could_not_open_device_error_0, Error.Print(identified)));

                    return ErrorNumber.CannotOpenDevice;
            }

            // Its chip is a KryoFlux's, but other boards have it too: the first time, the user says what it is
            if(!Maat.IsConfirmed(board.UsbPort))
            {
                AaruLogging.WriteLine(string.Format(UI.Possible_KryoFlux_on_port_0_warning_WithMarkup, board.UsbPort));

                if(!AnsiConsole.Confirm(UI.Is_this_a_KryoFlux_load_Maat_Q, false))
                {
                    AaruLogging.WriteLine(UI.Maat_was_not_loaded_WithMarkup);

                    return ErrorNumber.CannotOpenDevice;
                }

                Maat.Confirm(board.UsbPort);
            }

            ErrorNumber loaded = ErrorNumber.NoError;
            Board       maat   = default(Board);

            Core.Spectre.ProgressSingleSpinner(ctx =>
            {
                ctx.AddTask(UI.Loading_Maat_into_KryoFlux_board_WithMarkup).IsIndeterminate();
                loaded = Maat.Load(board, out maat);
            });

            switch(loaded)
            {
                case ErrorNumber.NoError:
                    board = maat;

                    break;
                case ErrorNumber.AccessDenied:
                    AaruLogging.Error(string.Format(UI.Cannot_open_0_permission_denied_udev_WithMarkup, board.Path));

                    return ErrorNumber.CannotOpenDevice;
                case ErrorNumber.InvalidArgument:
                    AaruLogging.Error(UI.Maat_copy_in_Aaru_is_damaged_WithMarkup);

                    return ErrorNumber.CannotOpenDevice;
                default:
                    AaruLogging.Error(string.Format(UI.Could_not_load_Maat_0_press_RESET_WithMarkup,
                                                    Error.Print(loaded)));

                    return ErrorNumber.CannotOpenDevice;
            }
        }

        running = board;

        ErrorNumber errno = Connection.Open(board.Path, out connection);

        if(errno != ErrorNumber.NoError)
        {
            AaruLogging.Error(errno == ErrorNumber.AccessDenied
                                  ? string.Format(UI.Cannot_open_0_permission_denied_udev_WithMarkup, board.Path)
                                  : string.Format(UI.Could_not_open_device_error_0, Error.Print(errno)));

            return ErrorNumber.CannotOpenDevice;
        }

        return ErrorNumber.NoError;
    }

    /// <summary>
    ///     Tells that the board's boot ROM has no serial port because another driver holds it, and on Windows, where
    ///     DTC's KryoFlux driver does, how to give it back to the serial driver
    /// </summary>
    static void HeldByDriver()
    {
        AaruLogging.Error(OperatingSystem.IsWindows()
                              ? UI.KryoFlux_boot_ROM_held_by_another_driver_Windows_WithMarkup
                              : UI.KryoFlux_boot_ROM_held_by_another_driver_WithMarkup);
    }
}