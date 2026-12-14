// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : ImageDecodeViewModel.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : GUI view models.
//
// --[ Description ] ----------------------------------------------------------
//
//     View model of the window that decodes the flux captures and bitstreams of an image.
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
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Input;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.Core;
using Aaru.Flux.Recovery;
using Aaru.Gui.Localization;
using Aaru.Gui.Helpers;
using Aaru.Gui.Models;
using Aaru.Gui.ViewModels.Panels;
using Aaru.Gui.Views.Windows;
using Aaru.Images;
using Aaru.Localization;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Decode = Aaru.Core.Image.Decode;

namespace Aaru.Gui.ViewModels.Windows;

/// <summary>
///     Decodes the flux captures or bitstreams of an image into bitstreams, sectors or both: the window equivalent of
///     <c>aaru image decode</c>. Plan R42.
/// </summary>
public sealed partial class ImageDecodeViewModel : ViewModelBase
{
    // Size of the floppy drive, in inches, and the type it stands for
    static readonly (double Inches, FloppyDriveType Type)[] _driveSizes =
    [
        (2, FloppyDriveType.TwoInch), (2.5, FloppyDriveType.TwoAndHalfInch), (3, FloppyDriveType.ThreeInch),
        (3.25, FloppyDriveType.ThreeAndQuarterInch), (3.5, FloppyDriveType.ThreeAndHalfInch),
        (4, FloppyDriveType.FourInch), (5.25, FloppyDriveType.FiveAndQuarterInch), (8, FloppyDriveType.EightInch)
    ];

    readonly IBaseImage            _input;
    readonly DiscViewPaneViewModel _discViewModel;
    readonly DiscViewLiveFeed      _discViewFeed;
    readonly Window     _view;
    readonly List<ImagePluginModel> _allPlugins = [];
    bool                            _rebuildingPlugins;
    volatile bool       _aborted;
    Decode              _decoder;
    bool                _refreshing;
    bool                _ready;
    [ObservableProperty]
    bool _bitstreamsChecked;
    [ObservableProperty]
    bool _bitstreamsEnabled;
    [ObservableProperty]
    string _bitstreamsReason;
    [ObservableProperty]
    string _destinationText;
    [ObservableProperty]
    string _driveManufacturerText;
    [ObservableProperty]
    string _driveModelText;
    [ObservableProperty]
    string _driveSerialNumberText;
    [ObservableProperty]
    bool _keepBitstreamChecked;
    [ObservableProperty]
    bool _keepBitstreamEnabled;
    [ObservableProperty]
    string _keepBitstreamReason;
    [ObservableProperty]
    bool _keepFluxChecked;
    [ObservableProperty]
    bool _keepFluxEnabled;
    [ObservableProperty]
    string _keepFluxReason;
    [ObservableProperty]
    string _log;
    [ObservableProperty]
    string _outputOptionsText;
    [ObservableProperty]
    bool _optionsEnabled = true;
    [ObservableProperty]
    double _progressMaxValue = 1;
    [ObservableProperty]
    string _progressText;
    [ObservableProperty]
    double _progressValue;
    [ObservableProperty]
    bool _progressVisible;
    [ObservableProperty]
    bool _reconstructChecked;
    [ObservableProperty]
    bool _repairChecked;
    [ObservableProperty]
    bool _repairWeakChecksChecked;
    [ObservableProperty]
    bool _repairWeakChecksEnabled;
    [ObservableProperty]
    string _riskThresholdText;
    [ObservableProperty]
    string _riskWarningText;
    [ObservableProperty]
    bool _riskWarningVisible;
    [ObservableProperty]
    bool _running;
    [ObservableProperty]
    bool _sectorsChecked;
    [ObservableProperty]
    bool _sectorsEnabled;
    [ObservableProperty]
    string _sectorsReason;
    [ObservableProperty]
    string _selectedDriveType;
    [ObservableProperty]
    ImagePluginModel _selectedPlugin;
    [ObservableProperty]
    bool _sequenceDetectionChecked = true;
    [ObservableProperty]
    string _sourceText;
    [ObservableProperty]
    bool _spliceChecked;
    [ObservableProperty]
    bool _startEnabled;
    [ObservableProperty]
    bool _stopEnabled;
    [ObservableProperty]
    string _supportedOptionsText;
    [ObservableProperty]
    bool _supportedOptionsVisible;
    [ObservableProperty]
    string _validationText;
    [ObservableProperty]
    bool _votingChecked;

    /// <summary>Creates the window's view model</summary>
    /// <param name="input">Opened image, holding flux captures or bitstreams</param>
    /// <param name="imageSource">Path of the image</param>
    /// <param name="view">The window</param>
    public ImageDecodeViewModel(IBaseImage input, string imageSource, Window view)
    {
        _input            = input;
        _view             = view;
        _discViewModel    = new DiscViewPaneViewModel(view);
        _discViewFeed     = new DiscViewLiveFeed(_discViewModel);
        SourceText        = imageSource;
        RiskThresholdText = RecoveryOptions.CALIBRATED_RISK_THRESHOLD.ToString("G", Culture);
        Log               = "";
        PluginsList       = [];
        DriveTypes        = [GUIDecode.Label_Drive_type_not_given];

        foreach((double inches, FloppyDriveType _) in _driveSizes)
            DriveTypes.Add(string.Format(GUIDecode.Label_Drive_type_inches_0, inches.ToString("G", Culture)));

        SelectedDriveType = DriveTypes[0];

        // The tracks of the image are what a click on the disc view opens, as it fills while they are decoded
        _discViewModel.SetImage(input);

        // Only the formats that can hold something a decode writes; what is asked for narrows them down further
        foreach(IBaseWritableImage plugin in PluginRegister.Singleton.WritableImages.Values)
        {
            if(plugin is null || !DecodeCapabilities.Of(input, plugin).OutputUseful) continue;

            _allPlugins.Add(new ImagePluginModel
            {
                Plugin = plugin
            });
        }

        // Sectors, and bitstreams too from flux; what the output cannot hold is dropped by Refresh
        SectorsChecked    = true;
        BitstreamsChecked = DecodeOptions.HasFlux(input);

        RefreshPlugins();

        DestinationCommand = new AsyncRelayCommand(DestinationAsync);
        StartCommand       = new AsyncRelayCommand(StartAsync);
        StopCommand        = new RelayCommand(Stop);
        CloseCommand       = new RelayCommand(Close);
        DiscViewCommand    = new RelayCommand(() => DiscViewWindow.Open(_view, _discViewModel));

        _ready = true;
        ListSupportedOptions();
        Refresh();
    }

    static System.Globalization.CultureInfo Culture => System.Globalization.CultureInfo.CurrentCulture;

    /// <summary>The formats the output can be written in</summary>
    public ObservableCollection<ImagePluginModel> PluginsList { get; }

    /// <summary>Opens the disc view of the decode in a window, filled ring by ring as its tracks are decoded</summary>
    public ICommand DiscViewCommand { get; }

    /// <summary>The sizes of the drive that captured the flux, the first meaning none was given</summary>
    public ObservableCollection<string> DriveTypes { get; }

    /// <summary>Chooses the image to write</summary>
    public ICommand DestinationCommand { get; }

    /// <summary>Starts the decode</summary>
    public ICommand StartCommand { get; }

    /// <summary>Stops the decode</summary>
    public ICommand StopCommand { get; }

    /// <summary>Closes the window</summary>
    public ICommand CloseCommand { get; }

    /// <summary>The selected drive size, <see cref="FloppyDriveType.Unknown" /> if none</summary>
    FloppyDriveType DriveType
    {
        get
        {
            int index = DriveTypes.IndexOf(SelectedDriveType) - 1;

            return index >= 0 && index < _driveSizes.Length ? _driveSizes[index].Type : FloppyDriveType.Unknown;
        }
    }

    partial void OnSelectedPluginChanged(ImagePluginModel value)
    {
        // The list is being rebuilt: the selector goes through no format on its way, and what is asked for is kept
        if(_rebuildingPlugins) return;

        ListSupportedOptions();
        Refresh();
    }

    partial void OnBitstreamsCheckedChanged(bool value)
    {
        RefreshPlugins();
        Refresh();
    }

    partial void OnKeepBitstreamCheckedChanged(bool value)
    {
        RefreshPlugins();
        Refresh();
    }

    partial void OnSectorsCheckedChanged(bool value)
    {
        RefreshPlugins();
        Refresh();
    }

    partial void OnKeepFluxCheckedChanged(bool value)
    {
        RefreshPlugins();
        Refresh();
    }

    /// <summary>
    ///     Offers only the formats that can hold everything asked for: bitstreams, sectors, and the flux or bitstreams
    ///     kept. The format chosen stays chosen if it is still offered.
    /// </summary>
    void RefreshPlugins()
    {
        if(_refreshing) return;

        List<ImagePluginModel> wanted = _allPlugins.Where(p =>
        {
            DecodeCapabilities caps = DecodeCapabilities.Of(_input, p.Plugin);

            return (!BitstreamsChecked && !KeepBitstreamChecked || caps.OutputHoldsBitstreams) &&
                   (!SectorsChecked    || caps.OutputHoldsSectors)                             &&
                   (!KeepFluxChecked   || caps.OutputHoldsFlux);
        }).ToList();

        // Nothing holds all of it: leave the list as it is, Refresh drops what the format chosen cannot hold
        if(wanted.Count == 0 || wanted.SequenceEqual(PluginsList)) return;

        ImagePluginModel previous = SelectedPlugin;

        _rebuildingPlugins = true;

        try
        {
            PluginsList.Clear();

            foreach(ImagePluginModel plugin in wanted) PluginsList.Add(plugin);

            SelectedPlugin = previous is not null && wanted.Contains(previous)
                                 ? previous
                                 : wanted.FirstOrDefault(static p => p.Plugin is AaruFormat) ?? wanted[0];
        }
        finally
        {
            _rebuildingPlugins = false;
        }

        if(_ready) ListSupportedOptions();
    }
    partial void OnDestinationTextChanged(string value) => Refresh();
    partial void OnRiskThresholdTextChanged(string value) => Refresh();
    partial void OnVotingCheckedChanged(bool value) => Refresh();
    partial void OnSpliceCheckedChanged(bool value) => Refresh();
    partial void OnRunningChanged(bool value) => Refresh();

    partial void OnRepairCheckedChanged(bool value)
    {
        // Weak checks are repaired by repairing
        if(!value && RepairWeakChecksChecked) RepairWeakChecksChecked = false;

        Refresh();
    }

    partial void OnRepairWeakChecksCheckedChanged(bool value)
    {
        if(value && !RepairChecked) RepairChecked = true;
    }

    partial void OnReconstructCheckedChanged(bool value)
    {
        // The three techniques together, as the command's option does
        VotingChecked = value;
        SpliceChecked = value;
        RepairChecked = value;
    }

    /// <summary>The choices as they are now</summary>
    DecodeOptions Options => new()
    {
        Bitstreams        = BitstreamsChecked,
        Sectors           = SectorsChecked,
        KeepFlux          = KeepFluxChecked,
        KeepBitstream     = KeepBitstreamChecked,
        Voting            = VotingChecked,
        Splice            = SpliceChecked,
        Repair            = RepairChecked,
        RepairWeakChecks  = RepairWeakChecksChecked,
        SequenceDetection = SequenceDetectionChecked,
        RiskThreshold     = DecodeOptions.TryParseRisk(RiskThresholdText, out double risk) ? risk : 0,
        DriveManufacturer = string.IsNullOrWhiteSpace(DriveManufacturerText) ? null : DriveManufacturerText.Trim(),
        DriveModel        = string.IsNullOrWhiteSpace(DriveModelText) ? null : DriveModelText.Trim(),
        DriveSerialNumber = string.IsNullOrWhiteSpace(DriveSerialNumberText) ? null : DriveSerialNumberText.Trim(),
        DriveType         = DriveType,
        OutputOptions     = OutputOptionsText,
        OutputPath        = DestinationText
    };

    /// <summary>
    ///     Enables the choices the output format can hold and tells why it disables the others, before anything starts;
    ///     tells what is wrong with what was asked
    /// </summary>
    void Refresh()
    {
        if(_refreshing || !_ready) return;

        _refreshing = true;

        try
        {
            DecodeCapabilities caps = DecodeCapabilities.Of(_input, SelectedPlugin?.Plugin);

            // What the output format or the input cannot give is no longer asked for
            if(caps.BitstreamsReason    != null) BitstreamsChecked    = false;
            if(caps.SectorsReason       != null) SectorsChecked       = false;
            if(caps.KeepFluxReason      != null) KeepFluxChecked      = false;
            if(caps.KeepBitstreamReason != null) KeepBitstreamChecked = false;

            // Bitstreams are made or kept, not both
            BitstreamsReason = caps.BitstreamsReason ??
                               (KeepBitstreamChecked ? UI.Decode_bitstreams_made_or_kept_not_both : null);

            KeepBitstreamReason = caps.KeepBitstreamReason ??
                                  (BitstreamsChecked ? UI.Decode_bitstreams_made_or_kept_not_both : null);

            SectorsReason  = caps.SectorsReason;
            KeepFluxReason = caps.KeepFluxReason;

            BitstreamsEnabled       = BitstreamsReason    == null && !Running;
            KeepBitstreamEnabled    = KeepBitstreamReason == null && !Running;
            SectorsEnabled          = SectorsReason       == null && !Running;
            KeepFluxEnabled         = KeepFluxReason      == null && !Running;
            RepairWeakChecksEnabled = RepairChecked       && !Running;
            OptionsEnabled          = !Running;

            DecodeOptions options = Options;

            RiskWarningVisible = options.RiskAboveCalibrated;

            string warning = UI.Decode_risk_threshold_0_above_1_measured_wrong_more_often_WithMarkup;

            RiskWarningText = RiskWarningVisible
                                  ? string.Format(warning, options.RiskThreshold,
                                                  RecoveryOptions.CALIBRATED_RISK_THRESHOLD)
                                  : "";

            ValidationText = Validate(caps, options);
            StartEnabled   = !Running && ValidationText == null;
            StopEnabled    = Running;
            ValidationText ??= "";
        }
        finally
        {
            _refreshing = false;
        }
    }

    string Validate(DecodeCapabilities caps, DecodeOptions options)
    {
        if(SelectedPlugin is null) return GUIDecode.Message_Unable_to_create_output_format;

        if(!DecodeOptions.TryParseRisk(RiskThresholdText, out _))
            return GUIDecode.Message_Risk_threshold_must_be_a_number;

        string problem = options.Validate(caps);

        if(problem != null) return problem;

        if(string.IsNullOrWhiteSpace(DestinationText)) return GUIDecode.Message_Choose_output_file;

        return null;
    }

    /// <summary>Lists the options the selected format supports</summary>
    void ListSupportedOptions()
    {
        StringBuilder sb = new();

        if(SelectedPlugin?.Plugin?.SupportedOptions is { } supported)
        {
            foreach((string name, Type type, string description, object @default) in supported)
                sb.AppendLine($"{name} ({type.Name}, {@default}): {description}");
        }

        string list = sb.ToString().TrimEnd();

        SupportedOptionsText = list.Length > 0
                                   ? string.Format(GUIDecode.Label_Supported_options_0, Environment.NewLine + list)
                                   : "";

        SupportedOptionsVisible = list.Length > 0;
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
                    Patterns = SelectedPlugin.Plugin.KnownExtensions.Select(static e => "*" + e).ToList()
                }
            ]
        });

        if(result is null) return;

        string path = result.Path.LocalPath;

        if(string.IsNullOrEmpty(Path.GetExtension(path))) path += SelectedPlugin.Plugin.KnownExtensions.First();

        DestinationText = path;
    }

    async Task StartAsync()
    {
        DecodeOptions options = Options;

        if(File.Exists(options.OutputPath))
        {
            ValidationText = GUIDecode.Message_Output_file_exists;

            return;
        }

        IBaseWritableImage output = SelectedPlugin.Plugin;

        Decode decoder;

        try
        {
            decoder = options.CreateDecode(_input, output);
        }
        catch(Exception ex)
        {
            ValidationText = ex.Message;

            return;
        }

        // What cannot be done is refused before anything is decoded
        string problem = decoder.Check();

        if(problem != null)
        {
            ValidationText = problem;

            return;
        }

        _decoder        = decoder;
        _aborted        = false;
        Log             = "";
        ProgressValue   = 0;
        ProgressVisible = false;
        Running         = true;

        decoder.UpdateStatus         += AppendLog;
        decoder.ErrorMessage         += AppendLog;
        decoder.StoppingErrorMessage += AppendLog;
        decoder.InitProgress         += InitProgress;
        decoder.UpdateProgress       += UpdateProgress;
        decoder.EndProgress          += EndProgress;
        decoder.TrackDecoded         += _discViewFeed.AddSectors;

        // Every ring not dumped, filled as the tracks are decoded
        _discViewFeed.Begin(DiscViewLiveFeed.HeadsOf(_input));

        await Task.Run(() => Work(decoder));
    }

    void Work(Decode decoder)
    {
        ErrorNumber errno;

        try
        {
            errno = decoder.Start();
        }
        catch(Exception ex)
        {
            string message = ex.Message.Replace("[", "[[").Replace("]", "]]");

            AppendLog(string.Format(GUIDecode.Message_Decode_exception_0, message));
            errno = ErrorNumber.UnexpectedException;
        }

        decoder.UpdateStatus         -= AppendLog;
        decoder.ErrorMessage         -= AppendLog;
        decoder.StoppingErrorMessage -= AppendLog;
        decoder.InitProgress         -= InitProgress;
        decoder.UpdateProgress       -= UpdateProgress;
        decoder.EndProgress          -= EndProgress;
        decoder.TrackDecoded         -= _discViewFeed.AddSectors;

        // The report is among the status messages, before this one
        if(_aborted)
            AppendLog(GUIDecode.Message_Decode_aborted);
        else if(errno == ErrorNumber.NoError)
            AppendLog(UI.Decode_done);
        else
            AppendLog(string.Format(GUIDecode.Message_Decode_failed_0, errno));

        Dispatcher.UIThread.Post(() =>
        {
            _discViewFeed.End();
            ProgressVisible = false;
            _decoder        = null;
            Running         = false;
        });
    }

    void AppendLog(string text) => Dispatcher.UIThread.Post(() => Log += text + Environment.NewLine);

    void InitProgress() => Dispatcher.UIThread.Post(() =>
    {
        ProgressValue   = 0;
        ProgressVisible = true;
    });

    // Tracks are decoded many at a time: the bar never goes back
    void UpdateProgress(string text, long current, long maximum) => Dispatcher.UIThread.Post(() =>
    {
        ProgressVisible  = true;
        ProgressText     = text;
        ProgressMaxValue = Math.Max(maximum, 1);
        ProgressValue    = Math.Max(ProgressValue, current);
    });

    void EndProgress() => Dispatcher.UIThread.Post(() => ProgressVisible = false);

    /// <summary>Stops the decode, if it is running</summary>
    internal void Stop()
    {
        _aborted = true;
        _decoder?.Abort();
        StopEnabled = false;
    }

    void Close() => _view.Close();
}