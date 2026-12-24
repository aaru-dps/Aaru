// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FloppyBoardTarget.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Devices.
//
// --[ Description ] ----------------------------------------------------------
//
//     The floppy board a floppy is dumped through, and how it is opened.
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
using Aaru.Devices.KryoFlux;
using Aaru.Devices.Remote;
using Aaru.Devices.SuperCardPro;
using Aaru.Localization;
using Connection = Aaru.Devices.Greaseweazle.Connection;
using SuperCardProConnection = Aaru.Devices.SuperCardPro.Connection;
using SuperCardProProtocol = Aaru.Devices.SuperCardPro.Protocol;

namespace Aaru.Core.Devices.FloppyBoards;

/// <summary>
///     The board a floppy is dumped through, as the user named it: a KryoFlux board, a Greaseweazle or a SuperCard
///     Pro, plugged in here or into an aaruremote server. It knows how each is opened, and what is told of it, so that
///     the command line and the windows dump through any board alike.
/// </summary>
public readonly record struct FloppyBoardTarget
{
    /// <summary>The KryoFlux board, <c>null</c> for another board</summary>
    public Board? KryoFlux { get; init; }

    /// <summary>The Greaseweazle, <c>null</c> for another board</summary>
    public GreaseweazleBoard? Greaseweazle { get; init; }

    /// <summary>The SuperCard Pro, <c>null</c> for another board</summary>
    public SuperCardProBoard? SuperCardPro { get; init; }

    /// <summary>The board on an aaruremote server, <c>null</c> for a board plugged in here</summary>
    public RemoteFloppyBoardDescriptor? Remote { get; init; }

    /// <summary>Kind of board, wherever it is plugged in</summary>
    AaruFloppyBoardType Type => Remote is { } remote
                                    ? remote.Entry.Fixed.board_type
                                    : KryoFlux is not null
                                        ? AaruFloppyBoardType.KryoFlux
                                        : Greaseweazle is not null
                                            ? AaruFloppyBoardType.Greaseweazle
                                            : AaruFloppyBoardType.SuperCardPro;

    /// <summary>Whether the board runs Ma'at, loaded by Aaru, and is given back to its boot ROM at the end</summary>
    public bool RunsMaat => Type == AaruFloppyBoardType.KryoFlux;

    /// <summary>What the user is told the dump goes through</summary>
    public string UsingMarkup => Type switch
    {
        AaruFloppyBoardType.KryoFlux     => UI.Using_KryoFlux_device_WithMarkup,
        AaruFloppyBoardType.SuperCardPro => UI.Using_SuperCard_Pro_device_WithMarkup,
        _                                => UI.Using_Greaseweazle_device_WithMarkup
    };

    /// <summary>The floppy board a path names</summary>
    /// <param name="path">Path given by the user, or the <c>aaru://host/path</c> URI of a board on a server</param>
    /// <returns>The board, <c>null</c> if the path names none</returns>
    public static FloppyBoardTarget? Find(string path)
    {
        // Only a remote URI is looked for on a server: a local path never reaches the network
        if(RemoteFloppyBoards.TryParseUri(path, out _, out _))
        {
            return RemoteFloppyBoards.Find(path) is { } remote
                       ? new FloppyBoardTarget
                       {
                           Remote = remote
                       }
                       : null;
        }

        if(Boards.Find(path) is { } kryoFlux)
        {
            return new FloppyBoardTarget
            {
                KryoFlux = kryoFlux
            };
        }

        if(GreaseweazleBoards.Find(path) is { } greaseweazle)
        {
            return new FloppyBoardTarget
            {
                Greaseweazle = greaseweazle
            };
        }

        if(SuperCardProBoards.Find(path) is { } superCardPro)
        {
            return new FloppyBoardTarget
            {
                SuperCardPro = superCardPro
            };
        }

        return null;
    }

    /// <summary>
    ///     Opens the board: a KryoFlux board gets Ma'at, a Greaseweazle must run firmware Aaru can work with, a
    ///     SuperCard Pro is opened as it is, and its versions told
    /// </summary>
    /// <param name="user">Whoever is told what happens and asked what only they can answer</param>
    /// <param name="path">Path of the board as opened: a KryoFlux board's changes when Ma'at is loaded</param>
    /// <param name="board">The board, <c>null</c> on error</param>
    /// <returns>Error number; the user has been told what went wrong</returns>
    public ErrorNumber Open(IFloppyBoardUser user, out string path, out IFloppyBoard board)
    {
        path  = null;
        board = null;

        if(Remote is { } found) return OpenRemote(found, user, out path, out board);

        if(KryoFlux is { } kryoFlux)
        {
            ErrorNumber loaded = KryoFluxBoardOpener.Open(kryoFlux, user, out Board running, out Connection maat);

            path  = running.Path;
            board = maat;

            return loaded;
        }

        if(SuperCardPro is { } superCardPro)
        {
            ErrorNumber opened = SuperCardProBoardOpener.Open(superCardPro, user,
                                                              out SuperCardProConnection connection,
                                                              out byte hardware, out byte firmware);

            if(opened != ErrorNumber.NoError) return opened;

            user.Status(string.Format(UI.Using_SuperCard_Pro_hardware_0_firmware_1_WithMarkup,
                                      SuperCardProProtocol.Version(hardware),
                                      SuperCardProProtocol.Version(firmware)));

            path  = superCardPro.Path;
            board = connection;

            return ErrorNumber.NoError;
        }

        GreaseweazleBoard greaseweazle = Greaseweazle.Value;

        ErrorNumber errno = GreaseweazleBoardOpener.Open(greaseweazle, user, out Connection greaseweazleConnection,
                                                         out FirmwareInfo info);

        if(errno != ErrorNumber.NoError) return errno;

        if(!GreaseweazleBoardOpener.IsUsable(info, user))
        {
            greaseweazleConnection.Dispose();

            return ErrorNumber.NotSupported;
        }

        path  = greaseweazle.Path;
        board = greaseweazleConnection;

        return ErrorNumber.NoError;
    }

    /// <summary>
    ///     Tells the firmware the board opened runs: a KryoFlux board runs Ma'at, loaded by Aaru; a Greaseweazle, its
    ///     own firmware; a SuperCard Pro was told when opened
    /// </summary>
    /// <param name="board">The board, as opened</param>
    /// <param name="user">Whoever is told</param>
    public void TellFirmware(IFloppyBoard board, IFloppyBoardUser user)
    {
        // A board on a server is told by its entry; a SuperCard Pro was told when opened
        if(board is RemoteFloppyBoard remote)
        {
            if(remote.Entry.Fixed.board_type == AaruFloppyBoardType.SuperCardPro ||
               remote.Entry.Get(RemoteFloppyBoardEntry.KEY_FIRMWARE_VERSION) is not { } version)
                return;

            user.Status(string.Format(remote.Entry.Fixed.board_type == AaruFloppyBoardType.KryoFlux
                                          ? UI.Using_Maat_firmware_version_0_WithMarkup
                                          : UI.Using_Greaseweazle_firmware_version_0_WithMarkup,
                                      version));

            return;
        }

        if(board is not Connection greaseweazleProtocol ||
           greaseweazleProtocol.GetFirmwareInfo(out FirmwareInfo firmware) != ErrorNumber.NoError)
            return;

        user.Status(string.Format(KryoFlux is not null
                                      ? UI.Using_Maat_firmware_version_0_WithMarkup
                                      : UI.Using_Greaseweazle_firmware_version_0_WithMarkup,
                                  $"{firmware.Major}.{firmware.Minor}"));
    }

    /// <summary>
    ///     Opens a board on a server, as the local boards are opened: a KryoFlux board gets Ma'at, a Greaseweazle must
    ///     run firmware the server can drive, a SuperCard Pro is opened as it is, and its versions told
    /// </summary>
    static ErrorNumber OpenRemote(RemoteFloppyBoardDescriptor found, IFloppyBoardUser user, out string path,
                                  out IFloppyBoard board)
    {
        path  = null;
        board = null;

        ErrorNumber errno = RemoteFloppyBoardOpener.Open(found, user, out RemoteFloppyBoard remote);

        if(errno != ErrorNumber.NoError) return errno;

        if(!RemoteFloppyBoardOpener.IsUsable(remote, user))
        {
            remote.Dispose();

            return ErrorNumber.NotSupported;
        }

        if(remote.Entry.Fixed.board_type == AaruFloppyBoardType.SuperCardPro)
        {
            user.Status(string.Format(UI.Using_SuperCard_Pro_hardware_0_firmware_1_WithMarkup,
                                      remote.Entry.Get(RemoteFloppyBoardEntry.KEY_HARDWARE_VERSION) ?? "?",
                                      remote.Entry.Get(RemoteFloppyBoardEntry.KEY_FIRMWARE_VERSION) ?? "?"));
        }

        path  = remote.Path;
        board = remote;

        return ErrorNumber.NoError;
    }
}