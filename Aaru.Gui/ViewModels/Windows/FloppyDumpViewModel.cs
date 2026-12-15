// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FloppyDumpViewModel.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : GUI windows.
//
// --[ Description ] ----------------------------------------------------------
//
//     View model of the floppy dump window: every floppy option of the dump command, and the dump itself.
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
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Metadata;
using Aaru.Core;
using Aaru.Core.Devices.Dumping;
using Aaru.Core.Devices.FloppyBoards;
using Aaru.Core.Devices.KryoFlux;
using Aaru.Devices.Greaseweazle;
using Aaru.Devices.KryoFlux;
using Aaru.Gui.Helpers;
using Aaru.Gui.Localization;
using Aaru.Gui.Models;
using Aaru.Gui.ViewModels.Panels;
using Aaru.Gui.Views.Windows;
using Aaru.Images;
using Aaru.Localization;
using Aaru.Logging;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MsBox.Avalonia;
using MsBox.Avalonia.Enums;
using Spectre.Console;
using Dump = Aaru.Core.Devices.Dumping.Dump;
using SuperCardProBoard = Aaru.Devices.SuperCardPro.SuperCardProBoard;
using SuperCardProBoards = Aaru.Devices.SuperCardPro.SuperCardProBoards;
using SuperCardProConnection = Aaru.Devices.SuperCardPro.Connection;
using SuperCardProProtocol = Aaru.Devices.SuperCardPro.Protocol;

namespace Aaru.Gui.ViewModels.Windows;

/// <summary>
///     The floppy dump window: every floppy option of the <c>media dump</c> command, with the command's defaults and
///     checks, and the dump of a floppy through a KryoFlux board or a Greaseweazle
/// </summary>
public sealed partial class FloppyDumpViewModel : ViewModelBase
{
    readonly string _devicePath;
    readonly Window                _view;
    readonly DiscViewPaneViewModel _discViewModel;
    readonly DiscViewLiveFeed      _discViewFeed;
    [ObservableProperty]
    bool _closeVisible = true;
    [ObservableProperty]
    bool _createGraph = true;
    [ObservableProperty]
    bool _decodeBitstreams = true;
    [ObservableProperty]
    bool _decodeSectors = true;
    [ObservableProperty]
    bool _decodeNoteVisible;
    [ObservableProperty]
    double _dimensions = 1080;
    [ObservableProperty]
    string _destination;
    [ObservableProperty]
    bool _destinationEnabled = true;
    Dump _dumper;
    [ObservableProperty]
    double _firstTrack;
    [ObservableProperty]
    bool _findLastTrack = true;
    [ObservableProperty]
    bool _force;
    [ObservableProperty]
    string _driveManufacturer;
    [ObservableProperty]
    string _driveModel;
    [ObservableProperty]
    string _driveSerial;
    [ObservableProperty]
    string _imageOptions;
    [ObservableProperty]
    double _lastTrack = FloppyDrives.STANDARD_LAST_TRACK;
    [ObservableProperty]
    string _log = "";
    [ObservableProperty]
    double _maxRetryPasses = Dump.DEFAULT_MAX_RETRY_PASSES;
    [ObservableProperty]
    bool _noSequenceDetection;
    [ObservableProperty]
    bool _optionsVisible = true;
    [ObservableProperty]
    bool _playSound = true;
    [ObservableProperty]
    bool _progress1Visible;
    [ObservableProperty]
    bool _progress2Visible;
    [ObservableProperty]
    bool _progressVisible;
    [ObservableProperty]
    string _progressText;
    [ObservableProperty]
    double _progressValue;
    [ObservableProperty]
    double _progressMaxValue = 1;
    [ObservableProperty]
    bool _progressIndeterminate;
    [ObservableProperty]
    string _progress2Text;
    [ObservableProperty]
    double _progress2Value;
    [ObservableProperty]
    double _progress2MaxValue = 1;
    [ObservableProperty]
    bool _reconstruct;
    [ObservableProperty]
    bool _repair;
    [ObservableProperty]
    bool _repairWeakChecks;
    [ObservableProperty]
    bool _resume = true;
    [ObservableProperty]
    string _resumeNote;
    [ObservableProperty]
    double _retryPasses = 3;
    [ObservableProperty]
    bool _retryPassesAutomatic = true;
    [ObservableProperty]
    double _revolutions = 5;
    [ObservableProperty]
    string _riskThreshold = "0.0001";
    [ObservableProperty]
    Choice<int> _selectedDrive;
    [ObservableProperty]
    Choice<FloppyDriveType> _selectedDriveType;
    [ObservableProperty]
    Choice<int> _selectedHeads;
    [ObservableProperty]
    ImagePluginModel _selectedPlugin;
    [ObservableProperty]
    LocalizedEnumValue<FloppyDensityLine> _selectedDensity;
    [ObservableProperty]
    LocalizedEnumValue<FloppyFluxPacking> _selectedPacking;
    [ObservableProperty]
    LocalizedEnumValue<FloppyStepping> _selectedStep;
    [ObservableProperty]
    bool _splice;
    [ObservableProperty]
    bool _startVisible = true;
    [ObservableProperty]
    bool _stopEnabled;
    [ObservableProperty]
    bool _stopVisible;
    [ObservableProperty]
    double _tries = 3;
    [ObservableProperty]
    bool _voting;

    /// <summary>Creates the view model</summary>
    /// <param name="view">The window</param>
    /// <param name="devicePath">Path of the board, as the device list gives it</param>
    public FloppyDumpViewModel(Window view, string devicePath)
    {
        _view              = view;
        _devicePath        = devicePath;
        _discViewModel     = new DiscViewPaneViewModel(view);
        _discViewFeed      = new DiscViewLiveFeed(_discViewModel);

        StartCommand       = new AsyncRelayCommand(StartAsync);
        StopCommand        = new RelayCommand(Stop);
        CloseCommand       = new RelayCommand(() => _view.Close());
        DiscViewCommand    = new RelayCommand(() => DiscViewWindow.Open(_view, _discViewModel));
        DestinationCommand = new AsyncRelayCommand(DestinationAsync);

        PluginsList = [];

        foreach(IBaseWritableImage plugin in PluginRegister.Singleton.WritableImages.Values)
        {
            // A floppy dump keeps flux: only images that hold it are offered
            if(plugin is IWritableFluxImage)
            {
                PluginsList.Add(new ImagePluginModel
                {
                    Plugin = plugin
                });
            }
        }

        SelectedPlugin = PluginsList.FirstOrDefault(static p => p.Plugin is AaruFormat) ?? PluginsList.FirstOrDefault();

        Drives =
        [
            new Choice<int>(GUIFloppyDump.Option_Drive_automatic, -1),
            new Choice<int>(string.Format(UI.Floppy_drive_0, 0), 0),
            new Choice<int>(string.Format(UI.Floppy_drive_0, 1), 1)
        ];

        HeadsList =
        [
            new Choice<int>(GUIFloppyDump.Option_Heads_automatic, 0),
            new Choice<int>("1", 1),
            new Choice<int>("2", 2)
        ];

        DriveTypes = [new Choice<FloppyDriveType>(GUIFloppyDump.Option_Drive_type_unknown, FloppyDriveType.Unknown)];

        foreach(FloppyDriveType type in Enum.GetValues<FloppyDriveType>()
                                            .Where(static t => t != FloppyDriveType.Unknown))
            DriveTypes.Add(new Choice<FloppyDriveType>($"{type.Inches()}\"", type));

        Steps     = LocalizedEnumHelper.GetLocalizedValues<FloppyStepping>().ToList();
        Densities = LocalizedEnumHelper.GetLocalizedValues<FloppyDensityLine>().ToList();
        Packings  = LocalizedEnumHelper.GetLocalizedValues<FloppyFluxPacking>().ToList();

        SelectedDrive     = Drives[0];
        SelectedHeads     = HeadsList[0];
        SelectedDriveType = DriveTypes[0];
        SelectedStep      = Steps[0];
        SelectedDensity   = Densities[0];
        SelectedPacking   = Packings[0];
        Title             = GUIFloppyDump.Title_Floppy_dump;
    }

    /// <summary>Window title</summary>
    public string Title { get; }

    /// <summary>Writable images that hold flux</summary>
    public ObservableCollection<ImagePluginModel> PluginsList { get; }

    /// <summary>Drives to dump</summary>
    public List<Choice<int>> Drives { get; }

    /// <summary>Opens the disc view of the disk being dumped in a window, filled ring by ring as its tracks are dumped</summary>
    public ICommand DiscViewCommand { get; }

    /// <summary>Heads to read</summary>
    public List<Choice<int>> HeadsList { get; }

    /// <summary>Sizes of the drive</summary>
    public List<Choice<FloppyDriveType>> DriveTypes { get; }

    /// <summary>Steppings</summary>
    public List<LocalizedEnumValue<FloppyStepping>> Steps { get; }

    /// <summary>Levels of the density line</summary>
    public List<LocalizedEnumValue<FloppyDensityLine>> Densities { get; }

    /// <summary>Packings of the flux</summary>
    public List<LocalizedEnumValue<FloppyFluxPacking>> Packings { get; }

    /// <summary>Starts the dump</summary>
    public ICommand StartCommand { get; }

    /// <summary>Stops the dump</summary>
    public ICommand StopCommand { get; }

    /// <summary>Closes the window</summary>
    public ICommand CloseCommand { get; }

    /// <summary>Chooses where the image is written</summary>
    public ICommand DestinationCommand { get; }

    partial void OnSelectedPluginChanged(ImagePluginModel value) => DecodeNoteVisible = value?.Plugin is not AaruFormat;

    /// <summary>What the window asks for, as the dump command would have it</summary>
    internal FloppyDumpSettings BuildSettings()
    {
        // Numbers come from numeric boxes that can hold fractions or nothing
        static int Int(double value) => double.IsNaN(value) ? -1 : (int)Math.Round(value);

        double risk = double.NaN;

        if(!string.IsNullOrWhiteSpace(RiskThreshold))
        {
            double.TryParse(RiskThreshold.Trim().Replace(',', '.'),
                            NumberStyles.Float,
                            CultureInfo.InvariantCulture,
                            out risk);
        }

        return new FloppyDumpSettings
        {
            OutputPath          = Destination,
            AaruFormat          = SelectedPlugin?.Plugin is AaruFormat,
            FormatHoldsFlux     = SelectedPlugin?.Plugin is IWritableFluxImage,
            FormatOptions       = ImageOptions,
            Drive               = SelectedDrive?.Value ?? -1,
            FirstTrack          = Int(FirstTrack),
            LastTrack           = FindLastTrack ? -1 : Int(LastTrack),
            Heads               = SelectedHeads?.Value ?? 0,
            Revolutions         = Int(Revolutions),
            Tries               = Int(Tries),
            RetryPasses         = RetryPassesAutomatic ? null : Int(RetryPasses),
            MaxRetryPasses      = Int(MaxRetryPasses),
            Step                = SelectedStep?.Value    ?? FloppyStepping.Auto,
            Density             = SelectedDensity?.Value ?? FloppyDensityLine.Auto,
            Packed              = SelectedPacking?.Value ?? FloppyFluxPacking.Auto,
            DriveManufacturer   = string.IsNullOrWhiteSpace(DriveManufacturer) ? null : DriveManufacturer,
            DriveModel          = string.IsNullOrWhiteSpace(DriveModel) ? null : DriveModel,
            DriveSerial         = string.IsNullOrWhiteSpace(DriveSerial) ? null : DriveSerial,
            DriveType           = SelectedDriveType?.Value ?? FloppyDriveType.Unknown,
            DecodeBitstreams    = DecodeBitstreams,
            DecodeSectors       = DecodeSectors,
            Reconstruct         = Reconstruct,
            Voting              = Voting,
            Splice              = Splice,
            Repair              = Repair,
            RepairWeakChecks    = RepairWeakChecks,
            NoSequenceDetection = NoSequenceDetection,
            RiskThreshold       = risk,
            Resume              = Resume,
            Force               = Force,
            CreateGraph         = CreateGraph,
            Dimensions          = Int(Dimensions),
            Sound               = PlaySound
        };
    }

    async Task DestinationAsync()
    {
        if(SelectedPlugin is null) return;

        IStorageFile result = await _view.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = UI.Dialog_Choose_destination_file,
            FileTypeChoices =
            [
                new FilePickerFileType(SelectedPlugin.Plugin.Name)
                {
                    Patterns = SelectedPlugin.Plugin.KnownExtensions.Select(static e => $"*{e}").ToList()
                }
            ]
        });

        if(result is null) return;

        string path = result.Path.LocalPath;

        if(string.IsNullOrEmpty(Path.GetExtension(path))) path += SelectedPlugin.Plugin.KnownExtensions.First();

        Destination = path;
        CheckResumeFile();
    }

    /// <summary>Looks for the resume file of the image: a dump that was started is resumed by default</summary>
    void CheckResumeFile()
    {
        ResumeNote = null;

        switch(FloppyResumeProbe.Probe(new FloppyDumpSettings
        {
            OutputPath = Destination
        }.OutputPrefix))
        {
            case FloppyResumeState.Floppy:
                Resume     = true;
                ResumeNote = GUIFloppyDump.Message_Resume_found;

                break;
            case FloppyResumeState.Other:
                ResumeNote = GUIFloppyDump.Message_Resume_not_floppy;

                break;
            case FloppyResumeState.Invalid:
                ResumeNote = GUIFloppyDump.Message_Resume_invalid;

                break;
        }
    }

    internal void Stop()
    {
        if(_dumper is null) return;

        StopEnabled = false;
        AppendLog(GUIFloppyDump.Message_Stopping);
        _dumper.Abort();
    }

    async Task StartAsync()
    {
        if(string.IsNullOrEmpty(Destination))
        {
            await ShowError(GUIFloppyDump.Message_Choose_destination);

            return;
        }

        FloppyDumpSettings settings = BuildSettings();
        string             invalid  = settings.Validate();

        if(invalid is not null)
        {
            await ShowError(invalid);

            return;
        }

        if(SelectedPlugin is null)
        {
            await ShowError(UI.Cannot_open_output_plugin);

            return;
        }

        Dictionary<string, string> options = Options.Parse(settings.FormatOptions);

        if(settings.RetryPasses is not null && settings.MaxRetryPasses != Dump.DEFAULT_MAX_RETRY_PASSES)
            AppendLog(UI.Maximum_retry_passes_ignored_when_retry_passes_given);

        Statistics.AddCommand("dump-media");

        Log             = "";
        CloseVisible    = false;
        StartVisible    = false;
        StopVisible     = true;
        StopEnabled     = false;
        ProgressVisible = true;
        OptionsVisible  = false;

        IBaseWritableImage plugin = SelectedPlugin.Plugin;

        // Every ring not dumped, filled as the tracks are
        _discViewFeed.Begin(settings.Heads == 1 ? 1 : 2);

        _ = Task.Run(() => Work(settings, plugin, options));
    }

    Task ShowError(string text) =>
        MessageBoxManager.GetMessageBoxStandard(UI.Title_Error, text, ButtonEnum.Ok, Icon.Error)
                         .ShowWindowDialogAsync(_view);

    void AppendLog(string markup) => Dispatcher.UIThread.Post(() => Log += markup + Environment.NewLine);

    void AppendError(string markup) => AppendLog($"[red]{markup}[/]");

    void SetBusy(string text) => Dispatcher.UIThread.Post(() =>
    {
        Progress1Visible      = text is not null;
        ProgressIndeterminate = true;
        ProgressText          = text;
    });

    /// <summary>
    ///     The dump, on a worker thread: the board is opened, dumped through and given back as the command does
    /// </summary>
    void Work(FloppyDumpSettings settings, IBaseWritableImage plugin, Dictionary<string, string> options)
    {
        try
        {
            DumpDisk(settings, plugin, options);
        }
        finally
        {
            _dumper = null;

            Dispatcher.UIThread.Post(() =>
            {
                _discViewFeed.End();
                CloseVisible     = true;
                StopVisible      = false;
                Progress1Visible = false;
                Progress2Visible = false;
            });
        }
    }

    void DumpDisk(FloppyDumpSettings settings, IBaseWritableImage plugin, Dictionary<string, string> options)
    {
        AvaloniaBoardUser user = new(_view, AppendLog, AppendError, SetBusy);

        ErrorNumber resumed = FloppyResumeLoader.Load(settings.ToResumeRequest(), user, out Resume resume);

        if(resumed != ErrorNumber.NoError) return;

        Board?             kryoFlux     = Boards.Find(_devicePath);
        GreaseweazleBoard? greaseweazle = kryoFlux is null ? GreaseweazleBoards.Find(_devicePath) : null;

        SuperCardProBoard? superCardPro =
            kryoFlux is null && greaseweazle is null ? SuperCardProBoards.Find(_devicePath) : null;

        if(kryoFlux is null && greaseweazle is null && superCardPro is null)
        {
            user.Error(GUIFloppyDump.Message_Board_not_found);

            return;
        }

        AppendLog(kryoFlux is not null
                      ? UI.Using_KryoFlux_device_WithMarkup
                      : greaseweazle is not null
                          ? UI.Using_Greaseweazle_device_WithMarkup
                          : UI.Using_SuperCard_Pro_device_WithMarkup);

        SetBusy(GUIFloppyDump.Message_Opening_board);

        string       boardPath  = null;
        IFloppyBoard connection = null;
        ErrorNumber  opened;

        if(kryoFlux is { } board)
        {
            opened     = KryoFluxBoardOpener.Open(board, user, out Board running, out Connection maatConnection);
            boardPath  = running.Path;
            connection = maatConnection;
        }
        else if(greaseweazle is { } greaseweazleBoard)
        {
            opened = GreaseweazleBoardOpener.Open(greaseweazleBoard, user, out Connection greaseweazleConnection,
                                                  out FirmwareInfo firmware);

            if(opened == ErrorNumber.NoError && !GreaseweazleBoardOpener.IsUsable(firmware, user))
            {
                greaseweazleConnection.Dispose();
                greaseweazleConnection = null;
                opened                 = ErrorNumber.NotSupported;
            }

            boardPath  = greaseweazleBoard.Path;
            connection = greaseweazleConnection;
        }
        else
        {
            opened = SuperCardProBoardOpener.Open(superCardPro.Value, user,
                                                  out SuperCardProConnection superCardProConnection,
                                                  out byte hardware, out byte firmware);

            if(opened == ErrorNumber.NoError)
            {
                AppendLog(string.Format(UI.Using_SuperCard_Pro_hardware_0_firmware_1_WithMarkup,
                                        SuperCardProProtocol.Version(hardware),
                                        SuperCardProProtocol.Version(firmware)));
            }

            boardPath  = superCardPro.Value.Path;
            connection = superCardProConnection;
        }

        SetBusy(null);

        if(opened != ErrorNumber.NoError) return;

        // A KryoFlux board runs Ma'at, loaded by Aaru; a Greaseweazle, its own firmware; a SuperCard Pro was told
        if(connection is Connection greaseweazleProtocol &&
           greaseweazleProtocol.GetFirmwareInfo(out FirmwareInfo version) == ErrorNumber.NoError)
        {
            AppendLog(string.Format(kryoFlux is not null
                                        ? UI.Using_Maat_firmware_version_0_WithMarkup
                                        : UI.Using_Greaseweazle_firmware_version_0_WithMarkup,
                                    $"{version.Major}.{version.Minor}"));
        }

        AppendLog(string.Format(UI.Output_image_format_0, plugin.Name));

        // Only a KryoFlux board runs Ma'at, loaded by Aaru, and is given back to its boot ROM
        Connection maat = kryoFlux is not null ? connection as Connection : null;

        using(connection)
        {
            // The drive asked for; when resuming, the one the dump was started on; else the one holding a disk
            int drive = settings.Drive;

            if(drive < 0 && resume?.Floppy is { Dumped.Count: > 0 } started) drive = started.Parameters.Unit;

            if(drive < 0) drive = FloppyDrives.Choose(connection, user);

            if(drive < 0)
            {
                if(maat is not null) Maat.Release(maat);

                return;
            }

            AppendLog(string.Format(UI.Floppy_dumping_disk_in_drive_0_WithMarkup, drive));

            Dump dumper = new(connection, plugin, settings.ToDumpOptions(boardPath, (byte)drive, options, resume));

            dumper.UpdateStatus         += AppendLog;
            dumper.ErrorMessage         += AppendError;
            dumper.StoppingErrorMessage += user.Error;
            dumper.Question             += question => user.Confirm(question);

            // The disc view fills as tracks are dumped, and as they are decoded when decoding is on
            dumper.TrackDumped  += _discViewFeed.AddFlux;
            dumper.TrackDecoded += _discViewFeed.AddSectors;

            dumper.InitProgress   += () => Dispatcher.UIThread.Post(() => Progress1Visible = true);
            dumper.EndProgress    += () => Dispatcher.UIThread.Post(() => Progress1Visible = false);
            dumper.InitProgress2  += () => Dispatcher.UIThread.Post(() => Progress2Visible = true);
            dumper.EndProgress2   += () => Dispatcher.UIThread.Post(() => Progress2Visible = false);
            dumper.PulseProgress  += SetBusy;

            dumper.UpdateProgress += (text, current, maximum) => Dispatcher.UIThread.Post(() =>
            {
                ProgressText          = text;
                ProgressIndeterminate = false;
                ProgressMaxValue      = maximum;
                ProgressValue         = current;
            });

            dumper.UpdateProgress2 += (text, current, maximum) => Dispatcher.UIThread.Post(() =>
            {
                Progress2Text     = text;
                Progress2MaxValue = maximum;
                Progress2Value    = current;
            });

            _dumper = dumper;
            Dispatcher.UIThread.Post(() => StopEnabled = true);

            dumper.Start();

            // A KryoFlux board is left as it is found when plugged in, for other software and the next session
            if(maat is not null) Maat.Release(maat);

            if(settings.Sound) Sound.PlayTaDa();
        }
    }
}