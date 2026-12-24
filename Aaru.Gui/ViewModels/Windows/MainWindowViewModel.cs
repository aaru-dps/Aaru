// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : MainWindowViewModel.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : GUI view models.
//
// --[ Description ] ----------------------------------------------------------
//
//     Main window view model.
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
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Interop;
using Aaru.CommonTypes.Structs;
using Aaru.Core;
using Aaru.Core.Image;
using Aaru.Database;
using Aaru.Gui.Models;
using Aaru.Gui.ViewModels.Dialogs;
using Aaru.Gui.Controls;
using Aaru.Gui.ViewModels.Panels;
using Aaru.Gui.Views.Dialogs;
using Aaru.Gui.Views.Panels;
using Aaru.Gui.Views.Windows;
using Aaru.Localization;
using Aaru.Logging;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Svg;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JetBrains.Annotations;
using MsBox.Avalonia;
using MsBox.Avalonia.Base;
using MsBox.Avalonia.Dto;
using MsBox.Avalonia.Enums;
using MsBox.Avalonia.Models;
using Spectre.Console;
using ArchiveInfo = Aaru.Gui.Views.Panels.ArchiveInfo;
using Console = Aaru.Gui.Views.Dialogs.Console;
using FileSystem = Aaru.CommonTypes.AaruMetadata.FileSystem;
using ImageInfo = Aaru.Gui.Views.Panels.ImageInfo;
using Partition = Aaru.CommonTypes.Partition;
using PlatformID = Aaru.CommonTypes.Interop.PlatformID;

namespace Aaru.Gui.ViewModels.Windows;

public partial class MainWindowViewModel : ViewModelBase
{
    const    string   MODULE_NAME = "Main Window ViewModel";
    readonly SvgImage _genericFolderIcon;
    readonly SvgImage _genericHddIcon;
    readonly SvgImage _genericOpticalIcon;
    readonly SvgImage _genericTapeIcon;
    readonly Window   _view;
    ArchiveModel      _archive;
    List<(string name, string displayName)> _availableEncodings;
    [ObservableProperty]
    bool _archiveLoaded;
    Console _console;
    [ObservableProperty]
    [CanBeNull]
    object _contentPanel;
    [ObservableProperty]
    bool _devicesSupported;
    ImageModel _image;
    [ObservableProperty]
    bool _imageLoaded;
    [ObservableProperty]
    string _title;
    [ObservableProperty]
    ObservableCollection<RootModel> _treeRoot;

    public MainWindowViewModel(Window view)
    {
        AboutCommand                = new AsyncRelayCommand(AboutAsync);
        EncodingsCommand            = new AsyncRelayCommand(EncodingsAsync);
        PluginsCommand              = new AsyncRelayCommand(PluginsAsync);
        StatisticsCommand           = new AsyncRelayCommand(StatisticsAsync);
        ExitCommand                 = new RelayCommand(Exit);
        SettingsCommand             = new AsyncRelayCommand(SettingsAsync);
        ConsoleCommand              = new RelayCommand(Console);
        OpenCommand                 = new AsyncRelayCommand(OpenAsync);
        // Images with only flux captures can only be converted, and verified if their format supports it
        CalculateEntropyCommand     = new RelayCommand(CalculateEntropy,     () => ImageLoaded && !IsFluxOnly);
        VerifyImageCommand          = new RelayCommand(VerifyImage,          () => ImageLoaded && CanVerify);
        ChecksumImageCommand        = new RelayCommand(ChecksumImage,        () => ImageLoaded && !IsFluxOnly);
        ConvertImageCommand         = new RelayCommand(ConvertImage,         () => ImageLoaded);
        DecodeImageCommand          = new RelayCommand(DecodeImage,          () => ImageLoaded && CanDecodeImage);
        FloppyDiscViewCommand       = new RelayCommand(FloppyDiscView,       () => ImageLoaded && HasFloppyDiscView);
        FloppyLayoutCommand = new RelayCommand(() => FloppyLayoutWindow.Open(_view, _image?.Image),
                                               () => ImageLoaded && FloppyLayoutTables.HasLayout(_image?.Image));
        FloppyFluxCommand           = new RelayCommand(() => OpenFloppyViewer(DiscViewTarget.Flux),
                                                       () => ImageLoaded && HasFloppyTracks(DiscViewTarget.Flux));
        FloppyBitstreamCommand = new RelayCommand(() => OpenFloppyViewer(DiscViewTarget.Bitstream),
                                                  () => ImageLoaded && HasFloppyTracks(DiscViewTarget.Bitstream));
        FloppySectorsCommand = new RelayCommand(() => OpenFloppyViewer(DiscViewTarget.Sectors),
                                                () => ImageLoaded && HasFloppyTracks(DiscViewTarget.Sectors));
        CreateSidecarCommand        = new RelayCommand(CreateSidecar,        () => ImageLoaded && !IsFluxOnly);
        ViewImageSectorsCommand     = new RelayCommand(ViewImageSectors,     () => ImageLoaded && !IsFluxOnly);
        DecodeImageMediaTagsCommand = new RelayCommand(DecodeImageMediaTags, () => ImageLoaded && !IsFluxOnly);
        OpenMhddLogCommand          = new AsyncRelayCommand(OpenMhddLogAsync);
        OpenIbgLogCommand           = new AsyncRelayCommand(OpenIbgLogAsync);
        ConnectToRemoteCommand      = new AsyncRelayCommand(ConnectToRemoteAsync);
        OpenDeviceCommand           = new RelayCommand(OpenDevice);
        ImageMetadataCommand        = new AsyncRelayCommand(ImageMetadataAsync);
        CreateMetadataCommand       = new AsyncRelayCommand(CreateMetadataAsync);
        EditMetadataCommand         = new AsyncRelayCommand(EditMetadataAsync);
        ChangeNamespaceCommand      = new AsyncRelayCommand<MountChoiceModel>(ChangeNamespaceAsync);
        ChangeEncodingCommand       = new AsyncRelayCommand<MountChoiceModel>(ChangeEncodingAsync);

        _genericHddIcon = new SvgImage
        {
            Source =
                SvgSource.Load(AssetLoader.Open(new Uri("avares://Aaru.Gui/Assets/Icons/oxygen/drive-harddisk.svg")))
        };

        _genericOpticalIcon = new SvgImage
        {
            Source =
                SvgSource.Load(AssetLoader.Open(new Uri("avares://Aaru.Gui/Assets/Icons/oxygen/drive-optical.svg")))
        };

        _genericTapeIcon = new SvgImage
        {
            Source = SvgSource.Load(AssetLoader.Open(new Uri("avares://Aaru.Gui/Assets/Icons/oxygen/media-tape.svg")))
        };

        _genericFolderIcon = new SvgImage
        {
            Source =
                SvgSource.Load(AssetLoader.Open(new Uri("avares://Aaru.Gui/Assets/Icons/oxygen/inode-directory.svg")))
        };

        if(DetectOS.GetRealPlatformID() is PlatformID.Win32NT or PlatformID.Linux) DevicesSupported = true;

        TreeRoot =
        [
            new RootModel
            {
                Name = UI.Nothing_opened
            }
        ];

        _view = view;
        Title = "Aaru";
    }

    public ICommand OpenCommand                 { get; }
    public ICommand SettingsCommand             { get; }
    public ICommand ExitCommand                 { get; }
    public ICommand ConsoleCommand              { get; }
    public ICommand EncodingsCommand            { get; }
    public ICommand PluginsCommand              { get; }
    public ICommand StatisticsCommand           { get; }
    public ICommand AboutCommand                { get; }
    public ICommand CalculateEntropyCommand     { get; }
    public ICommand VerifyImageCommand          { get; }
    public ICommand ChecksumImageCommand        { get; }
    public ICommand ConvertImageCommand         { get; }
    public ICommand DecodeImageCommand          { get; }
    public ICommand FloppyDiscViewCommand       { get; }
    public ICommand FloppyLayoutCommand         { get; }
    public ICommand FloppyFluxCommand           { get; }
    public ICommand FloppyBitstreamCommand      { get; }
    public ICommand FloppySectorsCommand        { get; }
    public ICommand CreateSidecarCommand        { get; }
    public ICommand ViewImageSectorsCommand     { get; }
    public ICommand DecodeImageMediaTagsCommand { get; }
    public ICommand OpenMhddLogCommand          { get; }
    public ICommand OpenIbgLogCommand           { get; }
    public ICommand ConnectToRemoteCommand      { get; }
    public ICommand OpenDeviceCommand           { get; }
    public ICommand ImageMetadataCommand        { get; }
    public ICommand CreateMetadataCommand       { get; }
    public ICommand EditMetadataCommand         { get; }
    public ICommand ChangeNamespaceCommand      { get; }
    public ICommand ChangeEncodingCommand       { get; }

    public bool NativeMenuSupported
    {
        get
        {
            Window mainWindow = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)
              ?.MainWindow;

            return mainWindow is not null && NativeMenu.GetIsNativeMenuExported(mainWindow);
        }
    }

    public object TreeViewSelectedItem
    {
        get;
        set
        {
            if(value == field) return;

            SetProperty(ref field, value);

            ContentPanel = value switch
                           {
                               // Flux images have no information panel yet
                               ImageModel { ViewModel: not null } imageModel => new ImageInfo
                               {
                                   DataContext = imageModel.ViewModel
                               },
                               PartitionModel partitionModel => new Views.Panels.Partition
                               {
                                   DataContext = partitionModel.ViewModel
                               },
                               FileSystemModel fileSystemModel => new Views.Panels.FileSystem
                               {
                                   DataContext = fileSystemModel.ViewModel
                               },
                               SubdirectoryModel subdirectoryModel => new Subdirectory
                               {
                                   DataContext = new SubdirectoryViewModel(subdirectoryModel, _view)
                               },
                               ArchiveModel archiveModel => new ArchiveInfo
                               {
                                   DataContext = archiveModel.ViewModel
                               },
                               ArchiveSubdirectoryModel archiveSubdirectoryModel => new ArchiveSubdirectory
                               {
                                   DataContext = new ArchiveSubdirectoryViewModel(archiveSubdirectoryModel, _view)
                               },
                               _ => null
                           };
        }
    }

    Task ImageMetadataAsync()
    {
        var dialog = new ImageMetadata();
        dialog.DataContext = new ImageMetadataViewModel(dialog);

        return dialog.ShowDialog(_view);
    }

    Task CreateMetadataAsync()
    {
        var dialog = new MetadataEditor();

        return dialog.ShowDialog(_view);
    }

    async Task EditMetadataAsync()
    {
        var    lifetime   = Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime;
        Window mainWindow = lifetime?.MainWindow;

        if(mainWindow == null) return;

        IReadOnlyList<IStorageFile> files =
            await mainWindow.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title         = "Open Metadata File",
                AllowMultiple = false,
                FileTypeFilter = new[]
                {
                    new FilePickerFileType("JSON")
                    {
                        Patterns = new[]
                        {
                            "*.json"
                        }
                    }
                }
            });

        if(files.Count == 0) return;

        string filePath = files[0].Path.LocalPath;
        var    dialog   = new MetadataEditor(filePath);
        await dialog.ShowDialog(_view);
    }

    static void OpenDevice()
    {
        var deviceListWindow = new DeviceList();

        deviceListWindow.DataContext = new DeviceListViewModel(deviceListWindow);

        deviceListWindow.Show();
    }

    async Task ConnectToRemoteAsync()
    {
        IMsBox<string> msbox = MessageBoxManager.GetMessageBoxCustom(new MessageBoxCustomParams
        {
            ContentTitle = UI.Connect_to_AaruRemote,
            ButtonDefinitions =
            [
                new ButtonDefinition
                {
                    Name      = UI.ButtonLabel_Connect,
                    IsDefault = true
                },
                new ButtonDefinition
                {
                    Name     = UI.ButtonLabel_Cancel,
                    IsCancel = true
                }
            ],
            CanResize        = false,
            CloseOnClickAway = false,
            InputParams = new InputParams
            {
                Label        = UI.Address_IP_or_hostname,
                DefaultValue = "",
                Multiline    = false
            },
            ContentMessage = UI.Introduce_AaruRemote_server_address,
            MinWidth       = 400
        });

        string result = await msbox.ShowWindowDialogAsync(_view);

        if(result != UI.ButtonLabel_Connect) return;

        var deviceListWindow = new DeviceList
        {
            WindowStartupLocation = WindowStartupLocation.CenterScreen
        };

        deviceListWindow.DataContext = new DeviceListViewModel(deviceListWindow, msbox.InputValue);

        deviceListWindow.Show();
    }

    async Task OpenMhddLogAsync()
    {
        IReadOnlyList<IStorageFile> result = await _view.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title          = UI.Choose_MHDD_log_to_open,
            AllowMultiple  = false,
            FileTypeFilter = [FilePickerFileTypes.MhddLogFiles]
        });

        // Exit if user did not select exactly one file
        if(result.Count != 1) return;

        var mhddLogViewWindow = new MhddLogView();

        mhddLogViewWindow.DataContext = new MhddLogViewModel(mhddLogViewWindow, result[0].Path.LocalPath);

        mhddLogViewWindow.Show();
    }

    async Task OpenIbgLogAsync()
    {
        IReadOnlyList<IStorageFile> result = await _view.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title          = UI.Choose_IMGBurn_log_to_open,
            AllowMultiple  = false,
            FileTypeFilter = [FilePickerFileTypes.IbgLogFiles]
        });

        // Exit if user did not select exactly one file
        if(result.Count != 1) return;

        var ibgLogViewWindow = new IbgLogView();

        ibgLogViewWindow.DataContext = new IbgLogViewModel(ibgLogViewWindow, result[0].Path.LocalPath);

        ibgLogViewWindow.Show();
    }


    async Task OpenAsync()
    {
        // Open file picker dialog to allow user to select an image file
        // TODO: Extensions
        IReadOnlyList<IStorageFile> result = await _view.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title          = UI.Dialog_Choose_file_to_open,
            AllowMultiple  = false,
            FileTypeFilter = [FilePickerFileTypes.All]
        });

        // Exit if user did not select exactly one file
        if(result.Count != 1) return;

        // Get the appropriate filter plugin for the selected file
        IFilter inputFilter = PluginRegister.Singleton.GetFilter(result[0].Path.LocalPath);

        // Show error if no suitable filter plugin is found
        if(inputFilter == null)
        {
            IMsBox<ButtonResult> msbox = MessageBoxManager.GetMessageBoxStandard(UI.Title_Error,
                UI.Cannot_open_specified_file,
                ButtonEnum.Ok,
                Icon.Error);

            await msbox.ShowAsync();

            return;
        }

        try
        {
            // Detect the image format of the selected file
            IBaseImage baseImage = ImageFormat.Detect(inputFilter);

            if(baseImage is IFluxImage and not IMediaImage)
            {
                await OpenFluxImageAsync(baseImage, inputFilter, result[0].Path.LocalPath);

                return;
            }

            if(baseImage is not IMediaImage imageFormat)
            {
                // Try archive format as fallback
                IArchive archiveFormat = ArchiveFormat.Detect(inputFilter);

                if(archiveFormat is null)
                {
                    IMsBox<ButtonResult> msbox = MessageBoxManager.GetMessageBoxStandard(UI.Title_Error,
                        UI.Image_format_not_identified,
                        ButtonEnum.Ok,
                        Icon.Error);

                    await msbox.ShowAsync();

                    return;
                }

                await OpenArchiveAsync(archiveFormat, inputFilter, result[0].Path.LocalPath);

                return;
            }

            AaruLogging.WriteLine(UI.Image_format_identified_by_0_1, Markup.Escape(imageFormat.Name), imageFormat.Id);

            try
            {
                // Open the image file
                ErrorNumber opened = imageFormat.Open(inputFilter);

                if(opened != ErrorNumber.NoError)
                {
                    IMsBox<ButtonResult> msbox = MessageBoxManager.GetMessageBoxStandard(UI.Title_Error,
                        string.Format(UI.Error_0_opening_image_format, opened),
                        ButtonEnum.Ok,
                        Icon.Error);

                    await msbox.ShowAsync();

                    AaruLogging.Error(UI.Unable_to_open_image_format);
                    AaruLogging.Error(UI.No_error_given);

                    return;
                }

                var imageModel = new ImageModel
                {
                    Path      = result[0].Path.LocalPath,
                    Icon      = GetMediaIcon(imageFormat.Info),
                    FileName  = Path.GetFileName(result[0].Path.LocalPath),
                    Image     = imageFormat,
                    ViewModel = new ImageInfoViewModel(result[0].Path.LocalPath, inputFilter, imageFormat, _view),
                    Filter    = inputFilter
                };

                // Serializes the filesystem browsing on this image, as the tree lists directories in the background
                SemaphoreSlim imageLock = new(1, 1);

                // Extract all partitions from the image
                List<Partition> partitions = Core.Partitions.GetAll(imageFormat);
                Core.Partitions.AddSchemesToStats(partitions);

                var            checkRaw = false;
                List<string>   idPlugins;
                PluginRegister plugins = PluginRegister.Singleton;

                // Process partitions or raw device if no partitions found
                if(partitions.Count == 0)
                {
                    AaruLogging.Debug(MODULE_NAME, UI.No_partitions_found);

                    checkRaw = true;
                }
                else
                {
                    AaruLogging.WriteLine(UI._0_partitions_found, partitions.Count);

                    // Scheme used by the optical image plugins for their tracks, shown with a friendlier name
                    string opticalTrackScheme = imageFormat is IOpticalMediaImage { Partitions.Count: > 0 } opticalImage
                                                    ? opticalImage.Partitions[0].Scheme
                                                    : null;

                    // Group partitions by scheme and process each one
                    foreach(string scheme in partitions.Select(static p => p.Scheme).Distinct().Order())
                    {
                        // TODO: Add icons to partition schemes
                        var schemeModel = new PartitionSchemeModel
                        {
                            Name = opticalTrackScheme != null && scheme == opticalTrackScheme
                                       ? UI.Optical_disc_partitions
                                       : scheme
                        };

                        foreach(Partition partition in partitions.Where(p => p.Scheme == scheme)
                                                                 .OrderBy(static p => p.Start))
                        {
                            var partitionModel = new PartitionModel
                            {
                                // TODO: Add icons to partition types
                                Name      = $"{partition.Name} ({partition.Type})",
                                Partition = partition,
                                ViewModel = new PartitionViewModel(partition)
                            };

                            AaruLogging.WriteLine(UI.Identifying_filesystems_on_partition);

                            // Identify all filesystems on this partition
                            Core.Filesystems.Identify(imageFormat, out idPlugins, partition);

                            if(idPlugins.Count == 0)
                                AaruLogging.WriteLine(UI.Filesystem_not_identified);
                            else
                            {
                                AaruLogging.WriteLine(string.Format(UI.Identified_by_0_plugins, idPlugins.Count));

                                // Mount and create models for each identified filesystem
                                foreach(string pluginName in idPlugins)
                                {
                                    if(!plugins.Filesystems.TryGetValue(pluginName, out IFilesystem fs)) continue;
                                    if(fs is null) continue;

                                    partitionModel.FileSystems.Add(CreateFileSystemModel(fs,
                                                                       imageFormat,
                                                                       partition,
                                                                       imageLock));
                                }
                            }

                            schemeModel.Partitions.Add(partitionModel);
                        }

                        imageModel.PartitionSchemesOrFileSystems.Add(schemeModel);
                    }
                }

                // If no partitions were found, check the raw device
                if(checkRaw)
                {
                    var wholePart = new Partition
                    {
                        Name   = Aaru.Localization.Core.Whole_device,
                        Length = imageFormat.Info.Sectors,
                        Size   = imageFormat.Info.Sectors * imageFormat.Info.SectorSize
                    };

                    Core.Filesystems.Identify(imageFormat, out idPlugins, wholePart);

                    if(idPlugins.Count == 0)
                        AaruLogging.WriteLine(UI.Filesystem_not_identified);
                    else
                    {
                        AaruLogging.WriteLine(string.Format(UI.Identified_by_0_plugins, idPlugins.Count));

                        // Mount and create models for each identified filesystem on raw device
                        foreach(string pluginName in idPlugins)
                        {
                            if(!plugins.Filesystems.TryGetValue(pluginName, out IFilesystem fs)) continue;
                            if(fs is null) continue;

                            imageModel.PartitionSchemesOrFileSystems.Add(CreateFileSystemModel(fs,
                                                                             imageFormat,
                                                                             wholePart,
                                                                             imageLock));
                        }
                    }
                }

                // Update statistics and populate the tree view with the opened image
                Statistics.AddMediaFormat(imageFormat.Format);
                Statistics.AddMedia(imageFormat.Info.MediaType, false);
                Statistics.AddFilter(inputFilter.Name);

                // Close any previously opened image or archive before replacing the tree
                _image?.Filter?.Close();
                _image = null;
                _archive?.Archive?.Close();
                _archive      = null;
                ArchiveLoaded = false;

                TreeRoot.Clear();
                TreeRoot.Add(imageModel);
                Title       = $"Aaru - {imageModel.FileName}";
                _image      = imageModel;
                ImageLoaded = true;
                UpdateImageCommands();
            }
            catch(Exception ex)
            {
                IMsBox<ButtonResult> msbox = MessageBoxManager.GetMessageBoxStandard(UI.Title_Error,
                    UI.Unable_to_open_image_format,
                    ButtonEnum.Ok,
                    Icon.Error);

                await msbox.ShowAsync();

                AaruLogging.Error(UI.Unable_to_open_image_format);
                AaruLogging.Error(Aaru.Localization.Core.Error_0, ex.Message);
                AaruLogging.Exception(ex, Aaru.Localization.Core.Error_0, ex.Message);
            }
        }
        catch(Exception ex)
        {
            IMsBox<ButtonResult> msbox = MessageBoxManager.GetMessageBoxStandard(UI.Title_Error,
                UI.Exception_reading_file,
                ButtonEnum.Ok,
                Icon.Error);

            await msbox.ShowAsync();

            AaruLogging.Error(string.Format(UI.Error_reading_file_0, ex.Message));
            AaruLogging.Exception(ex, UI.Error_reading_file_0, ex.Message);
        }

        Statistics.AddCommand("image-info");
    }

    /// <summary>Gets the icon for the media an image contains</summary>
    /// <param name="info">Image information</param>
    /// <returns>Icon for the media type, or a generic one for its kind of media if there is none</returns>
    Avalonia.Media.IImage GetMediaIcon(CommonTypes.Structs.ImageInfo info)
    {
        // Check if we're using dark theme
        bool isDarkTheme = _view.ActualThemeVariant == ThemeVariant.Dark;

        // Build the appropriate SVG path based on theme
        string svgPath = isDarkTheme
                             ? $"avares://Aaru.Gui/Assets/Logos/Media/Dark/{info.MediaType}.svg"
                             : $"avares://Aaru.Gui/Assets/Logos/Media/{info.MediaType}.svg";

        var mediaResource = new Uri(svgPath);

        // Fallback to light theme version if dark version doesn't exist
        if(isDarkTheme && !AssetLoader.Exists(mediaResource))
            mediaResource = new Uri($"avares://Aaru.Gui/Assets/Logos/Media/{info.MediaType}.svg");

        if(AssetLoader.Exists(mediaResource))
        {
            return new SvgImage
            {
                Source = SvgSource.Load(AssetLoader.Open(mediaResource))
            };
        }

        return info.MetadataMediaType switch
               {
                   MetadataMediaType.BlockMedia  => _genericHddIcon,
                   MetadataMediaType.OpticalDisc => _genericOpticalIcon,
                   MetadataMediaType.LinearMedia => _genericTapeIcon,
                   _                             => _genericFolderIcon
               };
    }

    /// <summary>Opens an image that only contains flux captures, showing only its name in the tree for now</summary>
    /// <param name="fluxImage">Detected flux image plugin</param>
    /// <param name="inputFilter">Filter to open the image with</param>
    /// <param name="path">Path to the image</param>
    async Task OpenFluxImageAsync(IBaseImage fluxImage, IFilter inputFilter, string path)
    {
        AaruLogging.WriteLine(UI.Image_format_identified_by_0_1, Markup.Escape(fluxImage.Name), fluxImage.Id);

        try
        {
            ErrorNumber opened = fluxImage.Open(inputFilter);

            if(opened != ErrorNumber.NoError)
            {
                IMsBox<ButtonResult> msbox = MessageBoxManager.GetMessageBoxStandard(UI.Title_Error,
                    string.Format(UI.Error_0_opening_image_format, opened),
                    ButtonEnum.Ok,
                    Icon.Error);

                await msbox.ShowAsync();

                AaruLogging.Error(UI.Unable_to_open_image_format);
                AaruLogging.Error(UI.No_error_given);

                return;
            }

            var imageModel = new ImageModel
            {
                Path     = path,
                Icon     = GetMediaIcon(fluxImage.Info),
                FileName = Path.GetFileName(path),
                Image    = fluxImage,
                Filter   = inputFilter
            };

            Statistics.AddMediaFormat(fluxImage.Format);
            Statistics.AddMedia(fluxImage.Info.MediaType, false);
            Statistics.AddFilter(inputFilter.Name);

            // Close any previously opened image or archive before replacing the tree
            _image?.Filter?.Close();
            _archive?.Archive?.Close();
            _archive      = null;
            ArchiveLoaded = false;

            TreeRoot.Clear();
            TreeRoot.Add(imageModel);
            Title = $"Aaru - {imageModel.FileName}";

            _image      = imageModel;
            ImageLoaded = true;
            UpdateImageCommands();
        }
        catch(Exception ex)
        {
            IMsBox<ButtonResult> msbox = MessageBoxManager.GetMessageBoxStandard(UI.Title_Error,
                UI.Unable_to_open_image_format,
                ButtonEnum.Ok,
                Icon.Error);

            await msbox.ShowAsync();

            AaruLogging.Error(UI.Unable_to_open_image_format);
            AaruLogging.Error(Aaru.Localization.Core.Error_0, ex.Message);
            AaruLogging.Exception(ex, Aaru.Localization.Core.Error_0, ex.Message);
        }
    }

    /// <summary>Gets the information of a filesystem, mounts it if possible and creates its tree model</summary>
    /// <param name="fs">Filesystem plugin that identified the filesystem</param>
    /// <param name="imageFormat">Image the filesystem lives on</param>
    /// <param name="partition">Partition the filesystem lives on</param>
    /// <param name="imageLock">Serializes every access to the image</param>
    /// <returns>The filesystem model, with its root directory being listed in the background</returns>
    FileSystemModel CreateFileSystemModel(IFilesystem   fs, IMediaImage imageFormat, Partition partition,
                                          SemaphoreSlim imageLock)
    {
        fs.GetInformation(imageFormat, partition, null, out string information, out FileSystem fsMetadata);

        var rofs = fs as IReadOnlyFilesystem;

        if(rofs != null)
        {
            ErrorNumber error = rofs.Mount(imageFormat, partition, null, [], null);

            if(error != ErrorNumber.NoError) rofs = null;
        }

        var filesystemModel = new FileSystemModel
        {
            VolumeName         = BuildVolumeName(rofs?.Metadata, fsMetadata),
            Filesystem         = fs,
            ReadOnlyFilesystem = rofs,
            ViewModel          = new FileSystemViewModel(rofs?.Metadata ?? fsMetadata, information),
            Image              = imageFormat,
            Partition          = partition,
            PluginLock         = imageLock,
            Information        = information
        };

        if(rofs != null)
        {
            AddNamespaces(filesystemModel, ChangeNamespaceCommand);
            AddRootDirectory(filesystemModel);

            Statistics.AddCommand("ls");
        }

        // The encoding also changes the information of filesystems that cannot be mounted
        AddEncodings(filesystemModel, ChangeEncodingCommand);

        Statistics.AddFilesystem(rofs?.Metadata.Type ?? fsMetadata.Type);

        return filesystemModel;
    }

    /// <summary>Gets every encoding Aaru can use, by name and display name, sorted by display name</summary>
    /// <remarks>Claunia.Encoding is searched first when resolving a name, so its encodings replace any with the same name</remarks>
    static List<(string name, string displayName)> GetAvailableEncodings()
    {
        Dictionary<string, string> encodings = new(StringComparer.OrdinalIgnoreCase);

        foreach(EncodingInfo info in Encoding.GetEncodings()) encodings[info.Name] = info.GetEncoding().EncodingName;

        foreach(Claunia.Encoding.EncodingInfo info in Claunia.Encoding.Encoding.GetEncodings())
            encodings[info.Name] = info.DisplayName;

        return encodings.Select(static e => (e.Key, e.Value))
                        .OrderBy(static e => e.Value, StringComparer.CurrentCulture)
                        .ToList();
    }

    /// <summary>Fills the encodings a filesystem can be read with</summary>
    /// <param name="filesystemModel">Filesystem</param>
    /// <param name="changeCommand">Command that reads the filesystem again with an encoding</param>
    void AddEncodings(FileSystemModel filesystemModel, ICommand changeCommand)
    {
        _availableEncodings ??= GetAvailableEncodings();

        filesystemModel.Encodings.Add(new MountChoiceModel
        {
            Name       = null,
            Header     = UI.Default_encoding,
            FileSystem = filesystemModel,
            Command    = changeCommand,
            IsChecked  = true
        });

        foreach((string name, string displayName) in _availableEncodings)
        {
            filesystemModel.Encodings.Add(new MountChoiceModel
            {
                Name       = name,
                Header     = $"{displayName} ({name})",
                FileSystem = filesystemModel,
                Command    = changeCommand
            });
        }
    }

    /// <summary>Builds the name shown in the tree for a filesystem</summary>
    /// <param name="mountedMetadata">Metadata of the mounted filesystem, <c>null</c> if it could not be mounted</param>
    /// <param name="fsMetadata">Metadata given by the filesystem information</param>
    static string BuildVolumeName(FileSystem mountedMetadata, FileSystem fsMetadata)
    {
        if(mountedMetadata?.VolumeName is not null) return $"{mountedMetadata.VolumeName} ({mountedMetadata.Type})";

        return fsMetadata.VolumeName is null ? fsMetadata.Type : $"{fsMetadata.VolumeName} ({fsMetadata.Type})";
    }

    /// <summary>Fills the namespaces a mounted filesystem offers, when it offers more than one</summary>
    /// <param name="filesystemModel">Mounted filesystem</param>
    /// <param name="changeCommand">Command that mounts the filesystem again with a namespace</param>
    static void AddNamespaces(FileSystemModel filesystemModel, ICommand changeCommand)
    {
        Dictionary<string, string> namespaces = filesystemModel.ReadOnlyFilesystem.Namespaces;

        if(namespaces is null || namespaces.Count < 2) return;

        filesystemModel.Namespaces.Add(new MountChoiceModel
        {
            Name       = null,
            Header     = UI.Default_namespace,
            FileSystem = filesystemModel,
            Command    = changeCommand,
            IsChecked  = true
        });

        foreach(KeyValuePair<string, string> ns in namespaces.OrderBy(static n => n.Key, StringComparer.Ordinal))
        {
            filesystemModel.Namespaces.Add(new MountChoiceModel
            {
                Name       = ns.Key,
                Header     = $"{ns.Value} ({ns.Key})",
                FileSystem = filesystemModel,
                Command    = changeCommand
            });
        }
    }

    /// <summary>Adds the root directory of a mounted filesystem to the tree and lists it in the background</summary>
    static void AddRootDirectory(FileSystemModel filesystemModel)
    {
        SubdirectoryModel root = new()
        {
            Name       = "/",
            Path       = "",
            Plugin     = filesystemModel.ReadOnlyFilesystem,
            PluginLock = filesystemModel.PluginLock
        };

        filesystemModel.Roots.Add(root);
        _ = root.LoadSubdirectoriesAsync();
    }

    /// <summary>Mounts a filesystem again with the chosen namespace and lists its directories again</summary>
    /// <param name="choice">Chosen namespace</param>
    Task ChangeNamespaceAsync(MountChoiceModel choice)
    {
        FileSystemModel filesystemModel = choice?.FileSystem;

        if(filesystemModel?.ReadOnlyFilesystem is null) return Task.CompletedTask;

        if(choice.Name != filesystemModel.Namespace)
            return RemountAsync(filesystemModel, choice.Name, filesystemModel.EncodingName);

        // The menu toggles the radio item by itself, so put the checkmark back where it belongs
        choice.IsChecked = true;

        return Task.CompletedTask;
    }

    /// <summary>Reads a filesystem again with the chosen encoding, mounting it again if it can be mounted</summary>
    /// <param name="choice">Chosen encoding</param>
    Task ChangeEncodingAsync(MountChoiceModel choice)
    {
        FileSystemModel filesystemModel = choice?.FileSystem;

        if(filesystemModel is null) return Task.CompletedTask;

        if(choice.Name != filesystemModel.EncodingName)
            return RemountAsync(filesystemModel, filesystemModel.Namespace, choice.Name);

        // The menu toggles the radio item by itself, so put the checkmark back where it belongs
        choice.IsChecked = true;

        return Task.CompletedTask;
    }

    /// <summary>
    ///     Gets the information of a filesystem again and, when it can be mounted, unmounts it and mounts it again with
    ///     the given namespace and encoding, listing its directories again. Goes back to the previous ones on failure.
    /// </summary>
    /// <param name="filesystemModel">Filesystem</param>
    /// <param name="namespaceName">Namespace to mount with, <c>null</c> for the plugin's default</param>
    /// <param name="encodingName">Encoding to read with, <c>null</c> for the plugin's default</param>
    async Task RemountAsync(FileSystemModel filesystemModel, string namespaceName, string encodingName)
    {
        IReadOnlyFilesystem rofs             = filesystemModel.ReadOnlyFilesystem;
        string              previousNs       = filesystemModel.Namespace;
        Encoding            previousEncoding = filesystemModel.Encoding;
        Encoding            encoding         = null;
        ErrorNumber         error            = ErrorNumber.NoError;
        bool                mounted          = true;
        string              information      = null;
        FileSystem          fsMetadata       = null;

        if(encodingName is not null)
        {
            try
            {
                encoding = Claunia.Encoding.Encoding.GetEncoding(encodingName);
            }
            catch(ArgumentException)
            {
                error = ErrorNumber.EncodingUnknown;
            }
        }

        if(error == ErrorNumber.NoError)
        {
            await filesystemModel.PluginLock.WaitAsync();

            try
            {
                await Task.Run(() =>
                {
                    rofs?.Unmount();

                    filesystemModel.Filesystem.GetInformation(filesystemModel.Image,
                                                              filesystemModel.Partition,
                                                              encoding,
                                                              out information,
                                                              out fsMetadata);

                    if(rofs is null) return;

                    error = rofs.Mount(filesystemModel.Image,
                                       filesystemModel.Partition,
                                       encoding,
                                       [],
                                       namespaceName);

                    if(error == ErrorNumber.NoError) return;

                    // Go back to what worked
                    filesystemModel.Filesystem.GetInformation(filesystemModel.Image,
                                                              filesystemModel.Partition,
                                                              previousEncoding,
                                                              out information,
                                                              out fsMetadata);

                    mounted = rofs.Mount(filesystemModel.Image,
                                         filesystemModel.Partition,
                                         previousEncoding,
                                         [],
                                         previousNs) ==
                              ErrorNumber.NoError;
                });
            }
            finally
            {
                filesystemModel.PluginLock.Release();
            }
        }

        if(error == ErrorNumber.NoError)
        {
            filesystemModel.Namespace    = namespaceName;
            filesystemModel.EncodingName = encodingName;
            filesystemModel.Encoding     = encoding;
        }

        foreach(MountChoiceModel item in filesystemModel.Namespaces)
            item.IsChecked = item.Name == filesystemModel.Namespace;

        foreach(MountChoiceModel item in filesystemModel.Encodings)
            item.IsChecked = item.Name == filesystemModel.EncodingName;

        // Information was read again, either with the new choice or with the previous one
        if(information is not null)
        {
            filesystemModel.Information = information;
            filesystemModel.VolumeName  = BuildVolumeName(mounted ? rofs?.Metadata : null, fsMetadata);

            filesystemModel.ViewModel =
                new FileSystemViewModel((mounted ? rofs?.Metadata : null) ?? fsMetadata, information);
        }

        if(rofs is not null && information is not null)
        {
            filesystemModel.Roots.Clear();

            // When not even the previous choice could be mounted again, there is nothing left to browse
            if(mounted) AddRootDirectory(filesystemModel);
        }

        RefreshSelection(filesystemModel);

        if(error == ErrorNumber.NoError) return;

        string message = namespaceName != previousNs
                             ? string.Format(UI.Unable_to_mount_filesystem_with_namespace_0_error_1,
                                             namespaceName ?? UI.Default_namespace,
                                             error)
                             : string.Format(UI.Unable_to_mount_filesystem_with_encoding_0_error_1,
                                             encodingName ?? UI.Default_encoding,
                                             error);

        AaruLogging.Error(message);

        IMsBox<ButtonResult> msbox =
            MessageBoxManager.GetMessageBoxStandard(UI.Title_Error, message, ButtonEnum.Ok, Icon.Error);

        await msbox.ShowAsync();
    }

    /// <summary>
    ///     When the selected tree item belongs to a filesystem whose directories were replaced, selects the filesystem
    ///     itself so the panel does not show stale contents
    /// </summary>
    void RefreshSelection(FileSystemModel filesystemModel)
    {
        bool selectedInFilesystem = TreeViewSelectedItem switch
                                    {
                                        FileSystemModel selected => selected == filesystemModel,
                                        SubdirectoryModel selected => selected.Plugin ==
                                                                      filesystemModel.ReadOnlyFilesystem,
                                        _ => false
                                    };

        if(!selectedInFilesystem) return;

        TreeViewSelectedItem = null;
        TreeViewSelectedItem = filesystemModel;
    }

    async Task OpenArchiveAsync(IArchive archiveFormat, IFilter inputFilter, string path)
    {
        AaruLogging.WriteLine(UI.Archive_format_identified_by_0_1, Markup.Escape(archiveFormat.Name), archiveFormat.Id);

        try
        {
            ErrorNumber opened = archiveFormat.Open(inputFilter, null);

            if(opened != ErrorNumber.NoError)
            {
                IMsBox<ButtonResult> msbox = MessageBoxManager.GetMessageBoxStandard(UI.Title_Error,
                    string.Format(UI.Error_0_opening_archive_format, opened),
                    ButtonEnum.Ok,
                    Icon.Error);

                await msbox.ShowAsync();

                AaruLogging.Error(UI.Unable_to_open_archive_format);
                AaruLogging.Error(UI.No_error_given);

                return;
            }

            var archiveModel = new ArchiveModel
            {
                Path      = path,
                FileName  = Path.GetFileName(path),
                Icon      = _genericFolderIcon,
                Archive   = archiveFormat,
                Filter    = inputFilter,
                ViewModel = new ArchiveInfoViewModel(path, inputFilter, archiveFormat)
            };

            var rootDir = new ArchiveSubdirectoryModel
            {
                Name    = "/",
                Path    = "",
                Archive = archiveFormat
            };

            bool supportsSubdirs =
                archiveFormat.ArchiveFeatures.HasFlag(ArchiveSupportedFeature.SupportsSubdirectories);

            for(var entryNumber = 0; entryNumber < archiveFormat.NumberOfEntries; entryNumber++)
            {
                ErrorNumber nameErr = archiveFormat.GetFilename(entryNumber, out string entryName);

                if(nameErr != ErrorNumber.NoError || string.IsNullOrEmpty(entryName)) continue;

                archiveFormat.Stat(entryNumber, out FileEntryInfo stat);

                if(!supportsSubdirs || !entryName.Contains('/'))
                {
                    rootDir.Entries.Add(new ArchiveFileModel
                    {
                        EntryNumber = entryNumber,
                        Name        = entryName,
                        Stat        = stat
                    });

                    continue;
                }

                string[]                 parts   = entryName.Split('/');
                ArchiveSubdirectoryModel current = rootDir;

                for(var i = 0; i < parts.Length - 1; i++)
                {
                    string part = parts[i];

                    if(string.IsNullOrEmpty(part)) continue;

                    ArchiveSubdirectoryModel child = current.Subdirectories.FirstOrDefault(s => s.Name == part);

                    if(child == null)
                    {
                        child = new ArchiveSubdirectoryModel
                        {
                            Name    = part,
                            Path    = string.Join('/', parts, 0, i + 1),
                            Archive = archiveFormat
                        };

                        current.Subdirectories.Add(child);
                    }

                    current = child;
                }

                // If the entry itself is a directory (trailing slash) skip adding as a file
                string leaf = parts[^1];

                if(string.IsNullOrEmpty(leaf))
                {
                    // Entry represents a directory; ensure it's present as subdirectory
                    continue;
                }

                current.Entries.Add(new ArchiveFileModel
                {
                    EntryNumber = entryNumber,
                    Name        = leaf,
                    Stat        = stat
                });
            }

            archiveModel.Roots.Add(rootDir);

            Statistics.AddFilter(inputFilter.Name);

            // Close any previously opened image or archive before replacing the tree
            _image?.Filter?.Close();
            _archive?.Archive?.Close();

            TreeRoot.Clear();
            TreeRoot.Add(archiveModel);
            Title         = $"Aaru - {archiveModel.FileName}";
            _image        = null;
            ImageLoaded   = false;
            _archive      = archiveModel;
            ArchiveLoaded = true;

            Statistics.AddCommand("archive-info");
        }
        catch(Exception ex)
        {
            IMsBox<ButtonResult> msbox = MessageBoxManager.GetMessageBoxStandard(UI.Title_Error,
                UI.Unable_to_open_archive_format,
                ButtonEnum.Ok,
                Icon.Error);

            await msbox.ShowAsync();

            AaruLogging.Error(UI.Unable_to_open_archive_format);
            AaruLogging.Error(Aaru.Localization.Core.Error_0, ex.Message);
            AaruLogging.Exception(ex, Aaru.Localization.Core.Error_0, ex.Message);
        }
    }

    Task AboutAsync()
    {
        var dialog = new About();
        dialog.DataContext = new AboutViewModel(dialog);

        return dialog.ShowDialog(_view);
    }

    Task EncodingsAsync()
    {
        var dialog = new Encodings();
        dialog.DataContext = new EncodingsViewModel(dialog);

        return dialog.ShowDialog(_view);
    }

    Task PluginsAsync()
    {
        var dialog = new PluginsDialog();
        dialog.DataContext = new PluginsViewModel(dialog);

        return dialog.ShowDialog(_view);
    }

    async Task StatisticsAsync()
    {
        await using var ctx = AaruContext.Create(Settings.Settings.LocalDbPath);

        if(!ctx.Commands.Any()     &&
           !ctx.Filesystems.Any()  &&
           !ctx.Filters.Any()      &&
           !ctx.MediaFormats.Any() &&
           !ctx.Medias.Any()       &&
           !ctx.Partitions.Any()   &&
           !ctx.SeenDevices.Any())
        {
            await MessageBoxManager.GetMessageBoxStandard(UI.Title_Warning, UI.There_are_no_statistics)
                                   .ShowWindowDialogAsync(_view);

            return;
        }

        var dialog = new StatisticsDialog();
        dialog.DataContext = new StatisticsViewModel(dialog);
        await dialog.ShowDialog(_view);
    }

    internal Task SettingsAsync()
    {
        var dialog = new SettingsDialog();
        dialog.DataContext = new SettingsViewModel(dialog, false);

        return dialog.ShowDialog(_view);
    }

    internal void Exit()
    {
        _image?.Filter?.Close();
        _image = null;
        _archive?.Archive?.Close();
        _archive = null;

        (Application.Current?.ApplicationLifetime as ClassicDesktopStyleApplicationLifetime)?.Shutdown();
    }

    /// <summary>Whether the opened image only contains flux captures</summary>
    bool IsFluxOnly => _image?.Image is IFluxImage and not IMediaImage;

    /// <summary>Whether the opened image can be verified, flux only images only if their format supports it</summary>
    bool CanVerify => !IsFluxOnly || _image?.Image is IVerifiableImage or IVerifiableSectorsImage;

    partial void OnImageLoadedChanged(bool value) => UpdateImageCommands();

    /// <summary>Enables or disables the image commands for the opened image</summary>
    void UpdateImageCommands()
    {
        (CalculateEntropyCommand as IRelayCommand)?.NotifyCanExecuteChanged();
        (VerifyImageCommand as IRelayCommand)?.NotifyCanExecuteChanged();
        (ChecksumImageCommand as IRelayCommand)?.NotifyCanExecuteChanged();
        (ConvertImageCommand as IRelayCommand)?.NotifyCanExecuteChanged();
        (DecodeImageCommand as IRelayCommand)?.NotifyCanExecuteChanged();
        (FloppyDiscViewCommand as IRelayCommand)?.NotifyCanExecuteChanged();
        (FloppyLayoutCommand as IRelayCommand)?.NotifyCanExecuteChanged();
        (FloppyFluxCommand as IRelayCommand)?.NotifyCanExecuteChanged();
        (FloppyBitstreamCommand as IRelayCommand)?.NotifyCanExecuteChanged();
        (FloppySectorsCommand as IRelayCommand)?.NotifyCanExecuteChanged();

        HasFloppyViews = ImageLoaded                                     &&
                         (HasFloppyDiscView                              ||
                          FloppyLayoutTables.HasLayout(_image?.Image)    ||
                          HasFloppyTracks(DiscViewTarget.Flux)           ||
                          HasFloppyTracks(DiscViewTarget.Bitstream)      ||
                          HasFloppyTracks(DiscViewTarget.Sectors));

        OnPropertyChanged(nameof(HasFloppyViews));
        (CreateSidecarCommand as IRelayCommand)?.NotifyCanExecuteChanged();
        (ViewImageSectorsCommand as IRelayCommand)?.NotifyCanExecuteChanged();
        (DecodeImageMediaTagsCommand as IRelayCommand)?.NotifyCanExecuteChanged();
    }

    void Console()
    {
        if(_console is null)
        {
            _console             = new Console();
            _console.DataContext = new ConsoleViewModel(_console);
        }

        _console.Show();
    }

    void CalculateEntropy()
    {
        if(_image is not {} imageModel) return;

        var imageEntropyWindow = new ImageEntropy();
        imageEntropyWindow.DataContext = new ImageEntropyViewModel((IMediaImage)imageModel.Image, imageEntropyWindow);

        imageEntropyWindow.Show();
    }

    void VerifyImage()
    {
        if(_image is not {} imageModel) return;

        var imageVerifyWindow = new ImageVerify();
        imageVerifyWindow.DataContext = new ImageVerifyViewModel(imageModel.Image, imageVerifyWindow);

        imageVerifyWindow.Show();
    }

    void ChecksumImage()
    {
        if(_image is not {} imageModel) return;

        var imageChecksumWindow = new ImageChecksum();
        imageChecksumWindow.DataContext =
            new ImageChecksumViewModel((IMediaImage)imageModel.Image, imageChecksumWindow);

        imageChecksumWindow.Show();
    }

    void ConvertImage()
    {
        if(_image is not {} imageModel) return;

        var imageConvertWindow = new ImageConvert();

        imageConvertWindow.DataContext =
            new ImageConvertViewModel(imageModel.Image, imageModel.Path, imageConvertWindow);

        imageConvertWindow.Show();
    }

    /// <summary>Whether the opened image holds flux captures or bitstreams, so it can be decoded</summary>
    bool CanDecodeImage => _image?.Image is {} image && Models.DecodeOptions.CanDecode(image);

    /// <summary>Whether the opened image can show a disc view</summary>
    bool HasFloppyDiscView => DiscViewPaneViewModel.CanHaveView(_image?.Image);

    /// <summary>Whether a visualiser has something to show for the opened image</summary>
    /// <param name="target">The visualiser</param>
    bool HasFloppyTracks(DiscViewTarget target) =>
        _image?.Image is {} image && new DiscViewTrackData(image).First(target) is not null;

    /// <summary>Whether any of the disc view and the flux, bitstream and sector visualisers is available</summary>
    public bool HasFloppyViews { get; private set; }

    void FloppyDiscView()
    {
        if(_image is not {} imageModel) return;

        DiscViewPaneViewModel discView = new(_view);

        DiscViewWindow.Open(_view, discView);
        _ = discView.Load(imageModel.Image);
    }

    /// <summary>Opens a visualiser on the first track of the opened image it has something to show for</summary>
    /// <param name="target">The visualiser</param>
    void OpenFloppyViewer(DiscViewTarget target)
    {
        if(_image is not {} imageModel                                    ||
           new DiscViewTrackData(imageModel.Image).First(target) is not { } first)
            return;

        switch(target)
        {
            case DiscViewTarget.Flux:
                FluxViewer.Open(_view, imageModel.Image, first.head, first.track, first.subTrack);

                break;
            case DiscViewTarget.Bitstream:
                BitstreamViewer.Open(_view, imageModel.Image, first.head, first.track, first.subTrack);

                break;
            default:
                SectorViewer.Open(_view, imageModel.Image, first.head, first.track, first.subTrack);

                break;
        }
    }

    void DecodeImage()
    {
        if(_image is not {} imageModel) return;

        ImageDecode imageDecodeWindow = new();

        imageDecodeWindow.DataContext = new ImageDecodeViewModel(imageModel.Image, imageModel.Path, imageDecodeWindow);

        imageDecodeWindow.Show();
    }

    void CreateSidecar()
    {
        if(_image is not {} imageModel) return;

        var imageSidecarWindow = new ImageSidecar();

        // TODO: Pass thru chosen default encoding
        imageSidecarWindow.DataContext =
            new ImageSidecarViewModel((IMediaImage)imageModel.Image,
                                      imageModel.Path,
                                      imageModel.Filter.Id,
                                      null,
                                      imageSidecarWindow);

        imageSidecarWindow.Show();
    }

    void ViewImageSectors()
    {
        if(_image is not {} imageModel) return;

        new ViewSector
        {
            DataContext = new ViewSectorViewModel((IMediaImage)imageModel.Image)
        }.Show();
    }

    void DecodeImageMediaTags()
    {
        if(_image is not {} imageModel) return;

        new DecodeMediaTags
        {
            DataContext = new DecodeMediaTagsViewModel((IMediaImage)imageModel.Image)
        }.Show();
    }
}