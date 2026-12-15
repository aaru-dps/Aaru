// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : RemoteFloppyBoardInformation.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Devices.
//
// --[ Description ] ----------------------------------------------------------
//
//     What a floppy board on an aaruremote server tells of itself, as shown to the user.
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

using System.Collections.Generic;
using System.Linq;
using Aaru.Devices.Greaseweazle;
using Aaru.Devices.Remote;
using Aaru.Localization;

namespace Aaru.Core.Devices.FloppyBoards;

/// <summary>
///     What a floppy board on an aaruremote server tells of itself, as <c>device info</c> and the board window show
///     it: one table for every board, built from its entry, whatever keys the server sends
/// </summary>
public static class RemoteFloppyBoardInformation
{
    /// <summary>Keys shown with a label of their own, or not at all; any other is shown under its own name</summary>
    static readonly HashSet<string> _standard =
    [
        RemoteFloppyBoardEntry.KEY_ERROR, RemoteFloppyBoardEntry.KEY_USB_VENDOR_ID,
        RemoteFloppyBoardEntry.KEY_USB_PRODUCT_ID, RemoteFloppyBoardEntry.KEY_USB_REVISION,
        RemoteFloppyBoardEntry.KEY_USB_MANUFACTURER, RemoteFloppyBoardEntry.KEY_USB_PRODUCT,
        RemoteFloppyBoardEntry.KEY_USB_SERIAL, RemoteFloppyBoardEntry.KEY_USB_SPEED,
        RemoteFloppyBoardEntry.KEY_FIRMWARE_NAME, RemoteFloppyBoardEntry.KEY_FIRMWARE_VERSION,
        RemoteFloppyBoardEntry.KEY_HARDWARE_VERSION, RemoteFloppyBoardEntry.KEY_FLUX_BUFFER_KIB,
        RemoteFloppyBoardEntry.KEY_DRIVES_MAX
    ];

    /// <summary>Title of the table, by the kind of board</summary>
    /// <param name="board">The board</param>
    /// <returns>The title, with markup</returns>
    public static string Title(RemoteFloppyBoard board)
    {
        return board.Entry.Fixed.board_type switch
        {
            AaruFloppyBoardType.KryoFlux     => UI.Title_KryoFlux_board,
            AaruFloppyBoardType.SuperCardPro => UI.Title_SuperCard_Pro_board,
            _                                => UI.Title_Greaseweazle_board
        };
    }

    /// <summary>
    ///     The rows of the table: where the board is, the standard keys with their own labels, the sample clock and the
    ///     packed encoding, every other key under its own name in the order the server sent them, and the server
    /// </summary>
    /// <param name="board">The board</param>
    /// <returns>The rows: labels with markup, values as plain text</returns>
    public static List<(string Label, string Value)> Rows(RemoteFloppyBoard board)
    {
        RemoteFloppyBoardEntry entry = board.Entry;

        List<(string Label, string Value)> rows =
        [
            (UI.Title_Path, board.Path),
            (UI.Title_USB_port, entry.Fixed.usb_port)
        ];

        void Add(string label, string key)
        {
            if(entry.Get(key) is { } value) rows.Add((label, value));
        }

        Add(UI.Title_Error, RemoteFloppyBoardEntry.KEY_ERROR);
        Add(UI.Title_Vendor_ID, RemoteFloppyBoardEntry.KEY_USB_VENDOR_ID);
        Add(UI.Title_Product_ID, RemoteFloppyBoardEntry.KEY_USB_PRODUCT_ID);
        Add(UI.Title_USB_revision, RemoteFloppyBoardEntry.KEY_USB_REVISION);
        Add(UI.Title_Manufacturer, RemoteFloppyBoardEntry.KEY_USB_MANUFACTURER);
        Add(UI.Title_Model, RemoteFloppyBoardEntry.KEY_USB_PRODUCT);
        Add(UI.Title_Serial_number, RemoteFloppyBoardEntry.KEY_USB_SERIAL);

        if(entry.Get(RemoteFloppyBoardEntry.KEY_USB_SPEED) is { } speed)
        {
            rows.Add((UI.Title_USB_speed, speed switch
                                          {
                                              "full" => UI.Usb_full_speed,
                                              "high" => UI.Usb_high_speed,
                                              _      => speed
                                          }));
        }

        string firmwareName    = entry.Get(RemoteFloppyBoardEntry.KEY_FIRMWARE_NAME);
        string firmwareVersion = entry.Get(RemoteFloppyBoardEntry.KEY_FIRMWARE_VERSION);

        if(firmwareName is not null || firmwareVersion is not null)
        {
            rows.Add((UI.Title_Firmware,
                      string.Join(" ", new[] { firmwareName, firmwareVersion }.Where(static s => s is not null))));
        }

        // A Greaseweazle protocol board is named by its model numbers, as locally
        if(byte.TryParse(entry.Get(RemoteFloppyBoardEntry.KEY_GW_HW_MODEL), out byte model) &&
           byte.TryParse(entry.Get(RemoteFloppyBoardEntry.KEY_GW_HW_SUBMODEL), out byte submodel))
        {
            rows.Add((UI.Title_Greaseweazle_model,
                      Models.Name(model, submodel) ?? string.Format(UI.Unknown_number_0, $"{model}.{submodel}")));
        }
        else
            Add(UI.Title_Hardware_version, RemoteFloppyBoardEntry.KEY_HARDWARE_VERSION);

        if(entry.Get(RemoteFloppyBoardEntry.KEY_FLUX_BUFFER_KIB) is { } buffer)
            rows.Add((UI.Title_Flux_buffer, $"{buffer} KiB"));

        if(entry.Fixed.queried != 0 && entry.Fixed.sample_frequency != 0)
            rows.Add((UI.Title_Sample_clock, $"{entry.Fixed.sample_frequency / 1e6:F6} MHz"));

        if(entry.Fixed.queried != 0)
        {
            string widths = string.Join(", ",
                                        Enumerable.Range(0, 8).Where(w => (entry.Fixed.packed_widths >> w & 1) != 0));

            rows.Add((UI.Title_Packed_flux_encoding,
                      board.HasPackedEncoding() ? string.Format(UI.Code_widths_0, widths) : UI.Not_supported));
        }

        rows.AddRange(entry.Values.Where(static pair => !_standard.Contains(pair.Key))
                           .Select(static pair => (pair.Key, pair.Value)));

        Aaru.Devices.Remote.Remote remote = board.Remote;

        rows.Add((UI.Title_Remote,
                  string.Format(UI.Remote_0_1_on_2_3_4_protocol_5, remote.ServerApplication, remote.ServerVersion,
                                remote.ServerOperatingSystem, remote.ServerOperatingSystemVersion,
                                remote.ServerArchitecture, remote.ServerProtocolVersion)));

        return rows;
    }
}