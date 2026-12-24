// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : RemoteFloppyBoards.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Aaru Remote.
//
// --[ Description ] ----------------------------------------------------------
//
//     Floppy boards on Aaru Remote servers.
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
using System.Linq;
using Aaru.CommonTypes.Enums;
using Aaru.Devices.KryoFlux;

namespace Aaru.Devices.Remote;

/// <summary>A floppy board found on an aaruremote server</summary>
/// <param name="Uri">Its URI, <c>aaru://host/path</c></param>
/// <param name="Entry">The board, as the server described it, without asking it</param>
/// <param name="ServerOperatingSystem">Operating system of the server, as it names it</param>
public readonly record struct RemoteFloppyBoardDescriptor(
    string                 Uri,
    RemoteFloppyBoardEntry Entry,
    string                 ServerOperatingSystem);

/// <summary>Floppy boards attached to aaruremote servers, and the URIs that name them</summary>
public static class RemoteFloppyBoards
{
    /// <summary>The floppy boards on a server, as rows of the device list</summary>
    /// <param name="remote">Connection to the server</param>
    /// <param name="authority">Host, and port if not the default, the server is reached at</param>
    /// <param name="query">Whether the server opens and asks each board what it is, as a local list does</param>
    /// <returns>The rows; none if the server does not speak the protocol of floppy boards</returns>
    public static DeviceInfo[] Rows(Remote remote, string authority, bool query = true)
    {
        if(!remote.SupportsFloppyBoards) return [];

        return remote.ListFloppyBoards(query, out RemoteFloppyBoardEntry[] boards) != ErrorNumber.NoError
                   ? []
                   : boards.Select(board => Row(board, authority)).ToArray();
    }

    /// <summary>The floppy boards on a server</summary>
    /// <param name="host">The server's URI, <c>aaru://host</c></param>
    /// <param name="query">Whether the server opens and asks each board what it is</param>
    /// <param name="boards">The boards, empty on error</param>
    /// <returns>
    ///     Error number: <see cref="ErrorNumber.NotImplemented" /> if the server does not speak the protocol of floppy
    ///     boards, <see cref="ErrorNumber.NoSuchDeviceOrAddress" /> if it can not be reached
    /// </returns>
    public static ErrorNumber List(string host, bool query, out RemoteFloppyBoardEntry[] boards)
    {
        boards = [];

        if(!Uri.TryCreate(host, UriKind.Absolute, out Uri aaruUri) || aaruUri.Scheme is not ("aaru" or "dic"))
            return ErrorNumber.InvalidArgument;

        try
        {
            using Remote remote = new(aaruUri);

            return remote.ListFloppyBoards(query, out boards);
        }
        catch(Exception)
        {
            return ErrorNumber.NoSuchDeviceOrAddress;
        }
    }

    /// <summary>
    ///     The floppy board a remote URI names: the server is asked for its boards as their USB descriptors tell,
    ///     which touches none
    /// </summary>
    /// <param name="uri">The URI, <c>aaru://host/path</c></param>
    /// <returns>
    ///     The board; <c>null</c> if the URI names no floppy board, the server can not be reached or does not speak
    ///     the protocol of floppy boards
    /// </returns>
    public static RemoteFloppyBoardDescriptor? Find(string uri)
    {
        if(!TryParseUri(uri, out Uri aaruUri, out string path)) return null;

        try
        {
            using Remote remote = new(aaruUri);

            if(!remote.SupportsFloppyBoards ||
               remote.ListFloppyBoards(false, out RemoteFloppyBoardEntry[] boards) != ErrorNumber.NoError)
                return null;

            foreach(RemoteFloppyBoardEntry board in boards)
            {
                if(board.Fixed.path != path) continue;

                return new RemoteFloppyBoardDescriptor(BoardUri(aaruUri.Authority, board.Fixed.path), board,
                                                       remote.ServerOperatingSystem);
            }

            return null;
        }
        catch(Exception)
        {
            return null;
        }
    }

    /// <summary>
    ///     A floppy board on a server as a row of the device list, described in the same words as when it is plugged in
    ///     here
    /// </summary>
    /// <param name="board">The board, as the server described it</param>
    /// <param name="authority">Host, and port if not the default, the server is reached at</param>
    /// <returns>The row</returns>
    public static DeviceInfo Row(RemoteFloppyBoardEntry board, string authority)
    {
        AaruFloppyBoardState state = board.Fixed.state;

        string vendor = board.Fixed.board_type switch
        {
            AaruFloppyBoardType.KryoFlux     => FloppyBoardDescriptions.KRYOFLUX_VENDOR,
            AaruFloppyBoardType.SuperCardPro => FloppyBoardDescriptions.SUPERCARD_PRO_VENDOR,
            _                                => FloppyBoardDescriptions.GREASEWEAZLE_VENDOR
        };

        return FloppyBoardDescriptions.Row(BoardUri(authority, board.Fixed.path), vendor, Describe(board),
                                           board.Get(RemoteFloppyBoardEntry.KEY_USB_SERIAL) ?? "",
                                           state is AaruFloppyBoardState.Ready or AaruFloppyBoardState.BootRom);
    }

    /// <summary>What a board on a server is, as the device list describes it</summary>
    /// <param name="board">The board, as the server described it</param>
    /// <returns>Its description</returns>
    public static string Describe(RemoteFloppyBoardEntry board)
    {
        AaruFloppyBoardState state = board.Fixed.state;

        if(board.Fixed.board_type == AaruFloppyBoardType.KryoFlux)
        {
            return state switch
            {
                AaruFloppyBoardState.Ready            => FloppyBoardDescriptions.KryoFlux(BoardState.Maat),
                AaruFloppyBoardState.BootRom          => FloppyBoardDescriptions.KryoFlux(BoardState.BootRom),
                AaruFloppyBoardState.OfficialFirmware => FloppyBoardDescriptions.KryoFlux(BoardState.OfficialFirmware),
                AaruFloppyBoardState.HeldByDriver => FloppyBoardDescriptions.KryoFlux(BoardState.BootRomHeldByDriver),
                _ => FloppyBoardDescriptions.NotAnswering
            };
        }

        string firmware = board.Get(RemoteFloppyBoardEntry.KEY_FIRMWARE_VERSION);

        if(board.Fixed.queried == 0 || state == AaruFloppyBoardState.NotAnswering || firmware is null)
        {
            return board.Fixed.board_type == AaruFloppyBoardType.SuperCardPro
                       ? FloppyBoardDescriptions.SuperCardProNotAnswering
                       : FloppyBoardDescriptions.GreaseweazleNotAnswering;
        }

        if(board.Fixed.board_type == AaruFloppyBoardType.SuperCardPro)
        {
            return FloppyBoardDescriptions.SuperCardPro(board.Get(RemoteFloppyBoardEntry.KEY_HARDWARE_VERSION) ?? "?",
                                                        firmware);
        }

        byte.TryParse(board.Get(RemoteFloppyBoardEntry.KEY_GW_HW_MODEL), out byte model);
        byte.TryParse(board.Get(RemoteFloppyBoardEntry.KEY_GW_HW_SUBMODEL), out byte submodel);

        return FloppyBoardDescriptions.Greaseweazle(model, submodel, firmware,
                                                    state == AaruFloppyBoardState.Bootloader,
                                                    state != AaruFloppyBoardState.FirmwareUnsupported);
    }

    /// <summary>The URI of a board on a server</summary>
    /// <param name="authority">Host, and port if not the default, the server is reached at</param>
    /// <param name="path">Path of the board on the server, as listed</param>
    /// <returns>The URI, <c>aaru://host/path</c></returns>
    public static string BoardUri(string authority, string path)
    {
        return path.StartsWith('/') ? $"aaru://{authority}{path}" : $"aaru://{authority}/{path}";
    }

    /// <summary>Splits a remote URI into the server and the path on it, as storage devices are named</summary>
    /// <param name="uri">The URI, <c>aaru://host/path</c></param>
    /// <param name="aaruUri">The server's URI</param>
    /// <param name="path">The path on the server</param>
    /// <returns><c>true</c> if the URI names something on a server</returns>
    public static bool TryParseUri(string uri, out Uri aaruUri, out string path)
    {
        path = null;

        if(uri is null                                           ||
           !Uri.TryCreate(uri, UriKind.Absolute, out aaruUri) ||
           aaruUri.Scheme is not ("aaru" or "dic"))
        {
            aaruUri = null;

            return false;
        }

        // As the URI is written: Uri.AbsolutePath would turn backslashes into slashes
        int schemeEnd = uri.IndexOf("://", StringComparison.Ordinal);
        int pathStart = schemeEnd < 0 ? -1 : uri.IndexOfAny(['/', '\\'], schemeEnd + 3);

        path = pathStart < 0 ? aaruUri.AbsolutePath : uri[pathStart..];

        if(path.StartsWith('/')) path = path[1..];

        if(path.StartsWith("dev", StringComparison.Ordinal)) path = $"/{path}";

        return path.Length > 0;
    }
}