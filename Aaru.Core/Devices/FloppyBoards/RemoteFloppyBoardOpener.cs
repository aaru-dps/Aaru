// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : RemoteFloppyBoardOpener.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Devices.
//
// --[ Description ] ----------------------------------------------------------
//
//     Opens a floppy board on an aaruremote server for a command or window, telling the
//     user what happens.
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

using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using Aaru.CommonTypes.Enums;
using Aaru.Core.Devices.KryoFlux;
using Aaru.Devices.KryoFlux;
using Aaru.Devices.Remote;
using Aaru.Localization;
using Aaru.Logging;

namespace Aaru.Core.Devices.FloppyBoards;

/// <summary>
///     Opens floppy boards plugged into an aaruremote server for the commands and windows that use them, telling the
///     user what happens, as the local openers do: a KryoFlux board gets Ma'at, which Aaru sends and the server
///     uploads; a Greaseweazle and a SuperCard Pro are opened as they are
/// </summary>
public static class RemoteFloppyBoardOpener
{
    /// <summary>Longest wait for the user to reset a board running the official firmware, in milliseconds</summary>
    const int RESET_TIMEOUT = 60000;

    /// <summary>Time between two looks at the server's boards while the user resets one, in milliseconds</summary>
    const int RESET_POLL = 500;

    /// <summary>
    ///     Opens a board on a server. A KryoFlux board running the official firmware is waited on until the user resets
    ///     it, and Ma'at is loaded into one in its boot ROM, after warning and asking the first time. A Greaseweazle in
    ///     its bootloader, or with firmware the server can not drive, is opened to be described: see
    ///     <see cref="IsUsable" />.
    /// </summary>
    /// <param name="found">The board, as found on the server</param>
    /// <param name="user">Whoever is told what happens and asked what only they can answer</param>
    /// <param name="board">The board, <c>null</c> on error</param>
    /// <returns>Error number; the user has been told what went wrong</returns>
    public static ErrorNumber Open(RemoteFloppyBoardDescriptor found, IFloppyBoardUser user,
                                   out RemoteFloppyBoard board)
    {
        board = null;

        RemoteFloppyBoardEntry entry = found.Entry;

        if(!RemoteFloppyBoards.TryParseUri(found.Uri, out Uri server, out _)) return ErrorNumber.InvalidArgument;

        if(entry.Fixed.board_type == AaruFloppyBoardType.KryoFlux)
        {
            switch(entry.Fixed.state)
            {
                case AaruFloppyBoardState.HeldByDriver:
                    HeldByDriver(user, found.ServerOperatingSystem);

                    return ErrorNumber.CannotOpenDevice;
                case AaruFloppyBoardState.OfficialFirmware:
                {
                    user.Status(UI.KryoFlux_runs_official_firmware_remote_WithMarkup);

                    RemoteFloppyBoardEntry? reset = null;
                    bool                    held  = false;

                    user.Busy(UI.Waiting_for_KryoFlux_board_reset_WithMarkup,
                              () => reset = WaitForBootRom(server, entry.Fixed.usb_port, out held));

                    if(reset is null)
                    {
                        // Reset, but back as a boot ROM another driver holds
                        if(held)
                            HeldByDriver(user, found.ServerOperatingSystem);
                        else
                            user.Error(UI.KryoFlux_board_was_not_reset_WithMarkup);

                        return ErrorNumber.CannotOpenDevice;
                    }

                    entry = reset.Value;

                    break;
                }
            }
        }

        string uri = RemoteFloppyBoards.BoardUri(server.Authority, entry.Fixed.path);

        ErrorNumber errno = RemoteFloppyBoard.Open(uri, entry.Fixed.board_type, out board, out _);

        if(errno != ErrorNumber.NoError)
        {
            OpenError(user, uri, errno);

            return ErrorNumber.CannotOpenDevice;
        }

        if(board.Entry.Fixed.board_type != AaruFloppyBoardType.KryoFlux ||
           board.Entry.Fixed.state      != AaruFloppyBoardState.BootRom)
            return ErrorNumber.NoError;

        errno = LoadMaat(board, server.Authority, user);

        if(errno == ErrorNumber.NoError) return errno;

        board.Dispose();
        board = null;

        return errno;
    }

    /// <summary>
    ///     Whether Aaru can work with a board on a server, telling the user why not: the server does not drive a
    ///     Greaseweazle in its bootloader, which only updates it, nor one whose firmware lacks commands it sends
    /// </summary>
    /// <param name="board">The board</param>
    /// <param name="user">Whoever is told why not</param>
    /// <returns><c>true</c> if Aaru can work with it</returns>
    public static bool IsUsable(RemoteFloppyBoard board, IFloppyBoardUser user)
    {
        switch(board.Entry.Fixed.state)
        {
            case AaruFloppyBoardState.Bootloader:
                user.Error(UI.Greaseweazle_in_bootloader_WithMarkup);

                return false;
            case AaruFloppyBoardState.FirmwareUnsupported:
                user.Error(string.Format(UI.Greaseweazle_firmware_0_too_old_WithMarkup,
                                         board.Entry.Get(RemoteFloppyBoardEntry.KEY_FIRMWARE_VERSION) ?? "?"));

                return false;
            default:
                return true;
        }
    }

    /// <summary>The key a board on a server is confirmed as a KryoFlux by: its USB port on that server</summary>
    /// <param name="authority">Host, and port if not the default, the server is reached at</param>
    /// <param name="usbPort">USB port the board is plugged into on the server</param>
    /// <returns><c>aaru://host/usbport</c>, which no local USB port can be</returns>
    public static string ConfirmationKey(string authority, string usbPort)
    {
        return $"aaru://{authority}/{usbPort}";
    }

    /// <summary>
    ///     Identifies the chip of a board in its boot ROM, asks the user the first time whether it is a KryoFlux, and
    ///     has the server upload Ma'at into it
    /// </summary>
    static ErrorNumber LoadMaat(RemoteFloppyBoard board, string authority, IFloppyBoardUser user)
    {
        ErrorNumber errno = board.IdentifyBootRom(out uint chipId, out bool isKryoFlux, out string bootRom);

        AaruLogging.Debug("Ma'at", "Remote boot ROM {0}, chip ID {1:X8}: {2}", bootRom, chipId, errno);

        if(errno != ErrorNumber.NoError)
        {
            OpenError(user, board.Path, errno);

            return ErrorNumber.CannotOpenDevice;
        }

        if(!isKryoFlux)
        {
            user.Error(string.Format(UI.Not_a_KryoFlux_chip_ID_0_WithMarkup, $"{chipId:X8}"));

            return ErrorNumber.CannotOpenDevice;
        }

        // Its chip is a KryoFlux's, but other boards have it too: the first time, the user says what it is
        string key = ConfirmationKey(authority, board.UsbPort);

        if(!Maat.IsConfirmed(key))
        {
            user.Status(string.Format(UI.Possible_KryoFlux_on_port_0_warning_WithMarkup, key));

            if(!user.Confirm(UI.Is_this_a_KryoFlux_load_Maat_Q))
            {
                user.Status(UI.Maat_was_not_loaded_WithMarkup);

                return ErrorNumber.CannotOpenDevice;
            }

            Maat.Confirm(key);
        }

        byte[] image = MaatImage.Get(Maat.Serial());

        if(image is null)
        {
            user.Error(UI.Maat_copy_in_Aaru_is_damaged_WithMarkup);

            return ErrorNumber.CannotOpenDevice;
        }

        AaruFloppyUploadStage stage = AaruFloppyUploadStage.None;

        user.Busy(UI.Loading_Maat_into_KryoFlux_board_WithMarkup,
                  () => errno = board.UploadMaat(image, out stage));

        AaruLogging.Debug("Ma'at", "Remote upload of Ma'at {0} ({1}): {2} at stage {3}", MaatImage.Version,
                          MaatImage.Tag, errno, stage);

        if(errno == ErrorNumber.NoError) return errno;

        // Until Ma'at started, the board is still in its boot ROM: the flash is never written
        user.Error(errno == ErrorNumber.AccessDenied
                       ? string.Format(UI.Cannot_open_0_permission_denied_remote_WithMarkup, board.Path)
                       : string.Format(UI.Could_not_load_Maat_0_press_RESET_WithMarkup, Error.Print(errno)));

        return ErrorNumber.CannotOpenDevice;
    }

    /// <summary>
    ///     Waits for a board running the official firmware to come back in its boot ROM, looking at the server's boards
    ///     by what their USB descriptors tell, which touches none
    /// </summary>
    /// <param name="server">The server's URI</param>
    /// <param name="usbPort">USB port the board is plugged into on the server</param>
    /// <param name="held">Whether it came back as a boot ROM another driver holds</param>
    /// <returns>The board in its boot ROM, <c>null</c> if it did not come in time</returns>
    static RemoteFloppyBoardEntry? WaitForBootRom(Uri server, string usbPort, out bool held)
    {
        held = false;

        Aaru.Devices.Remote.Remote remote;

        try
        {
            remote = new Aaru.Devices.Remote.Remote(server);
        }
        catch(Exception)
        {
            return null;
        }

        using(remote)
        {
            Stopwatch waited = Stopwatch.StartNew();

            do
            {
                if(remote.ListFloppyBoards(false, out RemoteFloppyBoardEntry[] boards) != ErrorNumber.NoError)
                    return null;

                RemoteFloppyBoardEntry[] onPort = boards.Where(b => b.Fixed.usb_port == usbPort).ToArray();

                foreach(RemoteFloppyBoardEntry board in onPort)
                    if(board.Fixed.state == AaruFloppyBoardState.BootRom)
                        return board;

                held = onPort.Any(static b => b.Fixed.state == AaruFloppyBoardState.HeldByDriver);

                Thread.Sleep(RESET_POLL);
            } while(waited.ElapsedMilliseconds < RESET_TIMEOUT);
        }

        return null;
    }

    /// <summary>Tells why a board on a server could not be opened</summary>
    static void OpenError(IFloppyBoardUser user, string uri, ErrorNumber errno)
    {
        user.Error(errno switch
                   {
                       ErrorNumber.AccessDenied => string.Format(UI.Cannot_open_0_permission_denied_remote_WithMarkup,
                                                                 uri),
                       _ => string.Format(UI.Could_not_open_device_error_0, Error.Print(errno))
                   });
    }

    /// <summary>
    ///     Tells that the board's boot ROM has no serial port because another driver holds it, and when the server runs
    ///     on Windows, where DTC's KryoFlux driver does, how to give it back to the serial driver
    /// </summary>
    static void HeldByDriver(IFloppyBoardUser user, string serverOperatingSystem)
    {
        user.Error(serverOperatingSystem?.Contains("Windows", StringComparison.OrdinalIgnoreCase) == true
                       ? UI.KryoFlux_boot_ROM_held_by_another_driver_Windows_WithMarkup
                       : UI.KryoFlux_boot_ROM_held_by_another_driver_WithMarkup);
    }
}