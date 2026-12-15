// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Maat.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Core algorithms.
//
// --[ Description ] ----------------------------------------------------------
//
//     Gets a KryoFlux board running Ma'at, loading it if the board is in its boot ROM.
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

using System.Linq;
using System.Security.Cryptography;
using Aaru.CommonTypes.Enums;
using Aaru.Devices.Greaseweazle;
using Aaru.Devices.KryoFlux;
using Aaru.Devices.Remote;
using Aaru.Logging;

namespace Aaru.Core.Devices.KryoFlux;

/// <summary>Gets KryoFlux boards running Ma'at (plan R8, R23)</summary>
public static class Maat
{
    const string MODULE_NAME = "Ma'at";

    /// <summary>
    ///     Longest wait for a board to change firmware, in milliseconds: it takes about 0.6 s, but Windows installs its
    ///     serial driver the first time it sees Ma'at, which takes longer
    /// </summary>
    const int SWITCH_TIMEOUT = 15000;

    /// <summary>Longest wait for a new serial port to be given its permissions, in milliseconds</summary>
    const int PERMISSIONS_TIMEOUT = 2000;

    /// <summary>
    ///     The serial number Aaru gives the boards it loads Ma'at into: made at random the first time, then kept in the
    ///     settings
    /// </summary>
    /// <returns>The serial number</returns>
    public static string Serial()
    {
        if(!string.IsNullOrEmpty(Settings.Settings.Current.MaatSerial)) return Settings.Settings.Current.MaatSerial;

        Settings.Settings.Current.MaatSerial = RandomNumberGenerator.GetHexString(16);
        Settings.Settings.SaveSettings();

        AaruLogging.Debug(MODULE_NAME, "New serial number {0}", Settings.Settings.Current.MaatSerial);

        return Settings.Settings.Current.MaatSerial;
    }

    /// <summary>
    ///     Whether a board in its boot ROM can be a KryoFlux: its chip, read without writing anything, must be the
    ///     AT91SAM7S256. Other boards have that chip too: see <see cref="IsConfirmed" />.
    /// </summary>
    /// <param name="board">The board, in its boot ROM</param>
    /// <param name="chipId">Its chip ID</param>
    /// <returns>Error number: <see cref="ErrorNumber.NotSupported" /> if the chip is another</returns>
    public static ErrorNumber Identify(Board board, out uint chipId)
    {
        ErrorNumber errno = SamBa.Identify(board.Path, out chipId, out string bootRom);

        AaruLogging.Debug(MODULE_NAME, "Boot ROM {0}, chip ID {1:X8}: {2}", bootRom, chipId, errno);

        if(errno != ErrorNumber.NoError) return errno;

        return SamBa.IsKryoFluxChip(chipId) ? ErrorNumber.NoError : ErrorNumber.NotSupported;
    }

    /// <summary>
    ///     Whether the user said the board in a USB port is a KryoFlux. Aaru can not tell it from other boards with its
    ///     chip, and Ma'at drives the board's pins, so the user is asked the first time.
    /// </summary>
    /// <param name="usbPort">USB port</param>
    /// <returns><c>true</c> if the user said so before</returns>
    public static bool IsConfirmed(string usbPort) =>
        Settings.Settings.Current.KryoFluxPorts?.Contains(usbPort) == true;

    /// <summary>Remembers that the user said the board in a USB port is a KryoFlux</summary>
    /// <param name="usbPort">USB port</param>
    public static void Confirm(string usbPort)
    {
        if(IsConfirmed(usbPort)) return;

        Settings.Settings.Current.KryoFluxPorts = [..Settings.Settings.Current.KryoFluxPorts ?? [], usbPort];
        Settings.Settings.SaveSettings();
    }

    /// <summary>Loads Ma'at into a board in its boot ROM, and waits for it to run</summary>
    /// <param name="board">The board, in its boot ROM</param>
    /// <param name="running">The board running Ma'at</param>
    /// <returns>
    ///     Error number: <see cref="ErrorNumber.InvalidArgument" /> if Aaru's copy of Ma'at is damaged,
    ///     <see cref="ErrorNumber.NoSuchDevice" /> if Ma'at did not come up
    /// </returns>
    public static ErrorNumber Load(Board board, out Board running)
    {
        running = default(Board);

        byte[] image = MaatImage.Get(Serial());

        if(image is null) return ErrorNumber.InvalidArgument;

        ErrorNumber errno = SamBa.Upload(board.Path, image, out string bootRom);

        AaruLogging.Debug(MODULE_NAME, "Boot ROM {0}, upload of Ma'at {1} ({2}): {3}", bootRom, MaatImage.Version,
                          MaatImage.Tag, errno);

        if(errno != ErrorNumber.NoError) return errno;

        if(Boards.WaitFor(board.UsbPort, BoardState.Maat, SWITCH_TIMEOUT) is not { } maat)
            return ErrorNumber.NoSuchDevice;

        running = maat;

        return Boards.WaitUntilUsable(maat.Path, PERMISSIONS_TIMEOUT);
    }

    /// <summary>
    ///     Sends a board running Ma'at back to its boot ROM, as it is left at the end of a session: other software, and
    ///     the next session, find it as when it was plugged in
    /// </summary>
    /// <param name="connection">Connection to the board</param>
    /// <returns>Error number</returns>
    public static ErrorNumber Release(Connection connection)
    {
        ErrorNumber errno = connection.Send(Command.SwitchFirmwareMode, [0], 0, out Ack ack, out _);

        if(errno != ErrorNumber.NoError) return errno;

        return ack == Ack.Okay ? ErrorNumber.NoError : ErrorNumber.InOutError;
    }

    /// <summary>
    ///     Sends a board running Ma'at back to its boot ROM, be it plugged in here or into an aaruremote server, which
    ///     sends the command itself
    /// </summary>
    /// <param name="board">The board</param>
    /// <returns>Error number: <see cref="ErrorNumber.NotSupported" /> for a board that does not run Ma'at</returns>
    public static ErrorNumber Release(IFloppyBoard board)
    {
        return board switch
        {
            Connection connection    => Release(connection),
            RemoteFloppyBoard remote => remote.Release(),
            _                        => ErrorNumber.NotSupported
        };
    }
}