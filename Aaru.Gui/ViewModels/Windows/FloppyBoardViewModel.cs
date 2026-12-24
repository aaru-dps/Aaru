// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FloppyBoardViewModel.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : GUI windows.
//
// --[ Description ] ----------------------------------------------------------
//
//     View model of the floppy board window: what the board is, and the drives it has.
//
// --[ License ] --------------------------------------------------------------
//
//     This program is free software: you can redistribute it and/or modify
//     it under the terms of the GNU General public License as
//     published by the Free Software Foundation, either version 3 of the
//     License, or (at your option) any later version.
//
//     This program is distributed in the hope that it will be useful,
//     but WITHOUT ANY WARRANTY; without even the implied warranty of
//     MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
//     GNU General public License for more details.
//
//     You should have received a copy of the GNU General public License
//     along with this program.  If not, see <http://www.gnu.org/licenses/>.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using Aaru.CommonTypes.Enums;
using Aaru.Core;
using Aaru.Core.Devices.FloppyBoards;
using Aaru.Core.Devices.KryoFlux;
using Aaru.Devices.Greaseweazle;
using Aaru.Devices.KryoFlux;
using Aaru.Devices.Remote;
using Aaru.Gui.Helpers;
using Aaru.Gui.Localization;
using Aaru.Gui.Models;
using Aaru.Gui.Views.Windows;
using Aaru.Localization;
using Avalonia.Controls;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MsBox.Avalonia;
using MsBox.Avalonia.Enums;
using Spectre.Console;
using DriveProber = Aaru.Core.Devices.KryoFlux.Drives;
using GreaseweazleModels = Aaru.Devices.Greaseweazle.Models;
using SuperCardProBoard = Aaru.Devices.SuperCardPro.SuperCardProBoard;
using SuperCardProBoards = Aaru.Devices.SuperCardPro.SuperCardProBoards;
using SuperCardProConnection = Aaru.Devices.SuperCardPro.Connection;
using SuperCardProProtocol = Aaru.Devices.SuperCardPro.Protocol;

namespace Aaru.Gui.ViewModels.Windows;

/// <summary>
///     The floppy board window, as <c>device info</c> shows a board: what it is and the drives it has. A KryoFlux board
///     gets Ma'at loaded and is given back to its boot ROM afterwards. From here, a floppy is dumped.
/// </summary>
public sealed partial class FloppyBoardViewModel : ViewModelBase
{
    readonly string _devicePath;
    readonly Window _view;
    [ObservableProperty]
    string _boardTitle;
    [ObservableProperty]
    bool _canDump;
    [ObservableProperty]
    ObservableCollection<FloppyDriveRow> _drives = [];
    [ObservableProperty]
    ObservableCollection<FloppyBoardInfoRow> _info = [];
    [ObservableProperty]
    bool _hasDrives;
    [ObservableProperty]
    bool _isBusy;
    [ObservableProperty]
    string _busyText;
    [ObservableProperty]
    string _log;
    bool _loading;

    /// <summary>Creates the view model</summary>
    /// <param name="view">The window</param>
    /// <param name="devicePath">Path of the board, as the device list gives it</param>
    public FloppyBoardViewModel(Window view, string devicePath)
    {
        _view          = view;
        _devicePath    = devicePath;
        _boardTitle    = GUIFloppyDump.Title_Floppy_board;
        DumpCommand    = new RelayCommand(Dump);
        RefreshCommand = new RelayCommand(LoadData);
        CloseCommand   = new RelayCommand(() => _view.Close());
    }

    /// <summary>Opens the dump window for this board</summary>
    public ICommand DumpCommand { get; }

    /// <summary>Asks the board again</summary>
    public ICommand RefreshCommand { get; }

    /// <summary>Closes the window</summary>
    public ICommand CloseCommand { get; }

    /// <summary>Opens the board and asks it what it is, in the background</summary>
    public void LoadData()
    {
        if(_loading) return;

        _loading = true;
        _        = Task.Run(Load);
    }

    void Dump()
    {
        FloppyDump dumpView = new()
        {
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };

        dumpView.DataContext = new FloppyDumpViewModel(dumpView, _devicePath);
        _                    = dumpView.ShowDialog(_view);
    }

    void Load()
    {
        Dispatcher.UIThread.Post(() =>
        {
            IsBusy  = true;
            CanDump = false;
            Log     = "";
            Info      = [];
            Drives    = [];
            HasDrives = false;
        });

        try
        {
            AvaloniaBoardUser user = new(_view, AppendLog, AppendLog, SetBusy);

            // A board on a remote is looked for there, and only there
            if(RemoteFloppyBoards.TryParseUri(_devicePath, out _, out _))
            {
                if(RemoteFloppyBoards.Find(_devicePath) is { } remote)
                    LoadRemote(remote, user);
                else
                    user.Error(GUIFloppyDump.Message_Board_not_found);
            }
            else if(Boards.Find(_devicePath) is { } kryoFlux)
                LoadKryoFlux(kryoFlux, user);
            else if(GreaseweazleBoards.Find(_devicePath) is { } greaseweazle)
                LoadGreaseweazle(greaseweazle, user);
            else if(SuperCardProBoards.Find(_devicePath) is { } superCardPro)
                LoadSuperCardPro(superCardPro, user);
            else
                user.Error(GUIFloppyDump.Message_Board_not_found);
        }
        finally
        {
            _loading = false;
            Dispatcher.UIThread.Post(() => IsBusy = false);
        }
    }

    void SetBusy(string text) => Dispatcher.UIThread.Post(() => BusyText = text);

    void AppendLog(string markup) => Dispatcher.UIThread.Post(() => Log += markup + Environment.NewLine);

    static string Plain(string markup) => Markup.Remove(markup);

    void LoadKryoFlux(Board board, AvaloniaBoardUser user)
    {
        SetBusy(GUIFloppyDump.Message_Opening_board);

        ErrorNumber errno = KryoFluxBoardOpener.Open(board, user, out board, out Connection connection);

        if(errno != ErrorNumber.NoError) return;

        using(connection)
        {
            errno = connection.GetFirmwareInfo(out FirmwareInfo firmware);

            if(errno != ErrorNumber.NoError)
            {
                user.Error(string.Format(UI.Could_not_open_device_error_0, Error.Print(errno)));

                return;
            }

            bool maat = connection.GetMaatExtensions(out MaatExtensions extensions);

            List<FloppyBoardInfoRow> rows =
            [
                new(Plain(UI.Title_Path), board.Path),
                new(Plain(UI.Title_USB_port), board.UsbPort),
                new(Plain(UI.Title_Serial_number), board.Serial),
                new(Plain(UI.Title_Firmware), $"{(maat ? "Ma'at" : "Greaseweazle")} {firmware.Major}.{firmware.Minor}"),
                new(Plain(UI.Title_Greaseweazle_model), $"{firmware.HardwareModel}.{firmware.HardwareSubmodel}"),
                new(Plain(UI.Title_Sample_clock), $"{firmware.SampleFrequency / 1e6:F6} MHz"),
                new(Plain(UI.Title_Flux_buffer), $"{firmware.UsbBufferKb} KiB")
            ];

            if(maat)
            {
                string widths = string.Join(", ",
                                            Enumerable.Range(0, 8).Where(w => (extensions.PackedWidths >> w & 1) != 0));

                rows.Add(new FloppyBoardInfoRow(Plain(UI.Title_Packed_flux_encoding),
                                                (extensions.Features & 1) != 0
                                                    ? string.Format(UI.Code_widths_0, widths)
                                                    : UI.Not_supported));
            }

            Publish(UI.Title_KryoFlux_board, rows);
            ShowDrives(connection, firmware.SampleFrequency);

            // The board is left as it is found when plugged in, for other software and the next session
            if(maat) Maat.Release(connection);
        }

        Dispatcher.UIThread.Post(() => CanDump = true);
    }

    void LoadGreaseweazle(GreaseweazleBoard board, AvaloniaBoardUser user)
    {
        SetBusy(GUIFloppyDump.Message_Opening_board);

        ErrorNumber errno = GreaseweazleBoardOpener.Open(board, user, out Connection connection,
                                                         out FirmwareInfo firmware);

        if(errno != ErrorNumber.NoError) return;

        using(connection)
        {
            string model = GreaseweazleModels.Name(firmware.HardwareModel, firmware.HardwareSubmodel) ??
                           string.Format(UI.Unknown_number_0, $"{firmware.HardwareModel}.{firmware.HardwareSubmodel}");

            string version = $"{firmware.Major}.{firmware.Minor}";
            string mcu = GreaseweazleModels.Microcontroller(firmware) ??
                         string.Format(UI.Unknown_number_0, firmware.McuId);

            List<FloppyBoardInfoRow> rows =
            [
                new(Plain(UI.Title_Path), board.Path),
                new(Plain(UI.Title_USB_port), board.UsbPort),
                new(Plain(UI.Title_Serial_number), board.Serial),
                new(Plain(UI.Title_Greaseweazle_model), model),
                new(Plain(UI.Title_Firmware),
                    firmware.IsMainFirmware != 0 ? version : string.Format(UI.Firmware_0_bootloader, version)),
                new(Plain(UI.Title_USB_speed),
                    firmware.UsbSpeed switch
                    {
                        0 => UI.Usb_full_speed,
                        1 => UI.Usb_high_speed,
                        _ => string.Format(UI.Unknown_number_0, firmware.UsbSpeed)
                    }),
                new(Plain(UI.Title_Microcontroller),
                    string.Format(UI.Microcontroller_0_at_1_MHz_2_KiB_of_SRAM, mcu, firmware.McuMhz,
                                  firmware.McuSramKb))
            ];

            // The bootloader sends no sample clock
            if(firmware.IsMainFirmware != 0)
                rows.Add(new FloppyBoardInfoRow(Plain(UI.Title_Sample_clock),
                                                $"{firmware.SampleFrequency / 1e6:F6} MHz"));

            rows.Add(new FloppyBoardInfoRow(Plain(UI.Title_Flux_buffer), $"{firmware.UsbBufferKb} KiB"));
            rows.Add(new FloppyBoardInfoRow(Plain(UI.Title_Floppy_bus), UI.Floppy_bus_IBM_PC_drives_0_and_1));
            rows.Add(new FloppyBoardInfoRow(Plain(UI.Title_Packed_flux_encoding), UI.Not_supported));

            Publish(UI.Title_Greaseweazle_board, rows);

            if(!GreaseweazleBoardOpener.IsUsable(firmware, user)) return;

            ShowDrives(connection, firmware.SampleFrequency);
        }

        Dispatcher.UIThread.Post(() => CanDump = true);
    }

    void LoadSuperCardPro(SuperCardProBoard board, AvaloniaBoardUser user)
    {
        SetBusy(GUIFloppyDump.Message_Opening_board);

        ErrorNumber errno = SuperCardProBoardOpener.Open(board, user, out SuperCardProConnection connection,
                                                         out byte hardware, out byte firmware);

        if(errno != ErrorNumber.NoError) return;

        using(connection)
        {
            List<FloppyBoardInfoRow> rows =
            [
                new(Plain(UI.Title_Path), board.Path),
                new(Plain(UI.Title_USB_port), board.UsbPort),
                new(Plain(UI.Title_Serial_number), board.Serial),
                new(Plain(UI.Title_Hardware_version), SuperCardProProtocol.Version(hardware)),
                new(Plain(UI.Title_Firmware), SuperCardProProtocol.Version(firmware)),
                new(Plain(UI.Title_Sample_clock), $"{SuperCardProProtocol.SAMPLE_FREQUENCY / 1e6:F6} MHz"),
                new(Plain(UI.Title_Flux_buffer), $"{SuperCardProProtocol.RAM_SIZE / 1024} KiB"),
                new(Plain(UI.Title_Floppy_bus), UI.Floppy_bus_IBM_PC_drives_0_and_1),
                new(Plain(UI.Title_Packed_flux_encoding), UI.Not_supported)
            ];

            Publish(UI.Title_SuperCard_Pro_board, rows);
            ShowDrives(connection, SuperCardProProtocol.SAMPLE_FREQUENCY);
        }

        Dispatcher.UIThread.Post(() => CanDump = true);
    }

    /// <summary>
    ///     A board on a remote, shown as <c>device info</c> shows it: one table from what the server tells of it,
    ///     whatever the board. A KryoFlux board gets Ma'at loaded and is given back to its boot ROM afterwards.
    /// </summary>
    void LoadRemote(RemoteFloppyBoardDescriptor found, AvaloniaBoardUser user)
    {
        SetBusy(GUIFloppyDump.Message_Opening_board);

        ErrorNumber errno = RemoteFloppyBoardOpener.Open(found, user, out RemoteFloppyBoard board);

        if(errno != ErrorNumber.NoError) return;

        using(board)
        {
            List<FloppyBoardInfoRow> rows = [];

            foreach((string label, string value) in RemoteFloppyBoardInformation.Rows(board))
                rows.Add(new FloppyBoardInfoRow(Plain(label), value));

            Publish(RemoteFloppyBoardInformation.Title(board), rows);

            if(!RemoteFloppyBoardOpener.IsUsable(board, user)) return;

            board.GetSampleFrequency(out uint sampleFrequency);
            ShowDrives(board, sampleFrequency);

            // The board is left as it is found when plugged in, for other software and the next session
            if(board.Entry.Fixed.board_type == AaruFloppyBoardType.KryoFlux) Maat.Release(board);
        }

        Dispatcher.UIThread.Post(() => CanDump = true);
    }

    void Publish(string title, List<FloppyBoardInfoRow> rows) => Dispatcher.UIThread.Post(() =>
    {
        BoardTitle = Plain(title);
        Info       = new ObservableCollection<FloppyBoardInfoRow>(rows);
    });

    /// <summary>Shows the drives a board has on each select line of a PC cable, and what they hold</summary>
    void ShowDrives(IFloppyBoard connection, uint sampleFrequency)
    {
        SetBusy(Plain(UI.Looking_for_drives_on_board_WithMarkup));

        DriveProbe[] probed = DriveProber.Probe(connection, sampleFrequency);

        List<FloppyDriveRow> rows = probed.Select(static drive => new FloppyDriveRow(drive.Unit.ToString(),
                                                      drive.Answers ? UI.Drive_found : UI.No_drive,
                                                      !drive.Answers
                                                          ? ""
                                                          : drive.Rpm is { } rpm
                                                              ? string.Format(UI.Rpm_0, rpm)
                                                              : drive.RevolutionTooLong
                                                                  ? UI.Revolution_too_long_for_board
                                                                  : UI.No_index_pulses_no_disk,
                                                      drive.WriteProtected switch
                                                      {
                                                          true  => UI.Write_protected,
                                                          false => UI.Writable,
                                                          _     => ""
                                                      }))
                                          .ToList();

        Dispatcher.UIThread.Post(() =>
        {
            Drives    = new ObservableCollection<FloppyDriveRow>(rows);
            HasDrives = rows.Count > 0;
        });

        if(probed.Any(static d => d.Overflowed)) AppendLog(Plain(UI.Flux_overflowed_try_another_USB_port_WithMarkup));
    }
}