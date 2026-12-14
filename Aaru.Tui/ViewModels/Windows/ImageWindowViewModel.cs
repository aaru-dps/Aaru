// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Text User Interface.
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

using System.Collections.ObjectModel;
using System.Text;
using System.Windows.Input;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Core.Graphics;
using Aaru.Tui.Models;
using Aaru.Tui.ViewModels.Dialogs;
using Aaru.Tui.Views.Dialogs;
using Aaru.Tui.Views.Windows;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Humanizer;
using Prism.DryIoc;
using Partition = Aaru.CommonTypes.Partition;

namespace Aaru.Tui.ViewModels.Windows;

public sealed partial class ImageWindowViewModel : ViewModelBase
{
    /// <summary>Squares of the density scale of a disc view of flux</summary>
    const int DISC_SCALE_SQUARES = 8;

    readonly IRegionManager _regionManager;
    [ObservableProperty]
    public string _filePath = string.Empty;
    [ObservableProperty]
    string _filesystemInformation = string.Empty;
    IMediaImage _imageFormat = null!;
    [ObservableProperty]
    bool _isFilesystemInformationVisible;
    [ObservableProperty]
    bool _isPartitionInformationVisible;
    [ObservableProperty]
    bool _isStatusVisible;
    [ObservableProperty]
    ObservableCollection<FileSystemModelNode> _nodes = [];
    [ObservableProperty]
    string _partitionDescription = string.Empty;
    [ObservableProperty]
    string _partitionLength = string.Empty;
    [ObservableProperty]
    string _partitionName = string.Empty;
    [ObservableProperty]
    string _partitionOffset = string.Empty;
    [ObservableProperty]
    string _partitionScheme = string.Empty;
    [ObservableProperty]
    string _partitionSequence = string.Empty;
    [ObservableProperty]
    string _partitionSize = string.Empty;
    [ObservableProperty]
    string _partitionStart = string.Empty;
    [ObservableProperty]
    string _partitionType = string.Empty;
    [ObservableProperty]
    string? _status;
    [ObservableProperty]
    ObservableCollection<DiscSideModel> _discSides = [];
    [ObservableProperty]
    ObservableCollection<DiscLegendModel> _discLegend = [];
    [ObservableProperty]
    bool _hasDiscView;
    [ObservableProperty]
    ObservableCollection<IBrush> _discScale = [];
    [ObservableProperty]
    bool _hasDiscScale;

    /// <summary>What the density scale of a disc view of flux says before its colours</summary>
    public string DiscScaleLow =>
        $"{Aaru.Localization.Core.Disc_view_flux_density}: {Aaru.Localization.Core.Disc_view_density_low}";

    /// <summary>What the density scale of a disc view of flux says after its colours</summary>
    public string DiscScaleHigh => Aaru.Localization.Core.Disc_view_density_high;

    /// <summary>
    ///     Whether the floppy disc view is shown: when the image has one, in place of the information of a partition or
    ///     filesystem, while none is selected
    /// </summary>
    public bool IsDiscViewVisible => HasDiscView && !IsPartitionInformationVisible && !IsFilesystemInformationVisible;

    public ImageWindowViewModel(IRegionManager regionManager)
    {
        _regionManager = regionManager;
        ExitCommand    = new RelayCommand(Exit);
        BackCommand    = new RelayCommand(Back);
        HelpCommand    = new AsyncRelayCommand(HelpAsync);
    }

    public FileSystemModelNode? SelectedNode
    {
        get;
        set
        {
            SetProperty(ref field, value);

            if(field is null) return;

            if(field.Partition is not null && field.Filesystem is null)
            {
                IsPartitionInformationVisible = true;

                PartitionSequence = field.Partition.Value.Sequence.ToString();
                PartitionName     = field.Partition.Value.Name;
                PartitionType     = field.Partition.Value.Type;
                PartitionStart    = field.Partition.Value.Start.ToString();
                PartitionOffset   = ByteSize.FromBytes(field.Partition.Value.Offset).Humanize();

                PartitionLength = string.Format(Localization.Resources._0_sectors, field.Partition.Value.Length);

                PartitionSize        = ByteSize.FromBytes(field.Partition.Value.Size).Humanize();
                PartitionScheme      = field.Partition.Value.Scheme;
                PartitionDescription = field.Partition.Value.Description;

                OnPropertyChanged(nameof(PartitionSequence));
                OnPropertyChanged(nameof(PartitionName));
                OnPropertyChanged(nameof(PartitionType));
                OnPropertyChanged(nameof(PartitionStart));
                OnPropertyChanged(nameof(PartitionOffset));
                OnPropertyChanged(nameof(PartitionLength));
                OnPropertyChanged(nameof(PartitionSize));
                OnPropertyChanged(nameof(PartitionScheme));
                OnPropertyChanged(nameof(PartitionDescription));
            }
            else
                IsPartitionInformationVisible = false;

            if(field.Filesystem is not null)
            {
                IsFilesystemInformationVisible = true;
                FilesystemInformation          = field.FilesystemInformation ?? "";

                OnPropertyChanged(nameof(FilesystemInformation));
            }
            else
                IsFilesystemInformationVisible = false;

            OnPropertyChanged(nameof(IsPartitionInformationVisible));
            OnPropertyChanged(nameof(IsFilesystemInformationVisible));
            OnPropertyChanged(nameof(IsDiscViewVisible));
        }
    }

    public ICommand BackCommand { get; }
    public ICommand HelpCommand { get; }
    public ICommand ExitCommand { get; }

    void Back()
    {
        IRegion?                  region            = _regionManager.Regions["ContentRegion"];
        IRegionNavigationService? navigationService = region.NavigationService;

        if(navigationService?.Journal.CanGoBack == true)
            navigationService.Journal.GoBack();
        else
        {
            // No history - navigate directly to FileView
            _regionManager.RequestNavigate("ContentRegion", nameof(FileView));
        }
    }

    void Exit()
    {
        var lifetime = Application.Current!.ApplicationLifetime as IControlledApplicationLifetime;
        lifetime!.Shutdown();
    }

    /// <inheritdoc />
    public override void OnNavigatedTo(NavigationContext navigationContext)
    {
        _imageFormat = navigationContext.Parameters.GetValue<IMediaImage>("imageFormat");
        FilePath     = navigationContext.Parameters.GetValue<string>("filePath");

        _ = Task.Run(Worker);
    }

    Task HelpAsync()
    {
        AvaloniaObject? view = (Application.Current as PrismApplication)?.MainWindow;

        if(view is null) return Task.CompletedTask;

        var dialog = new ImageHelpDialog();
        dialog.DataContext = new ImageHelpDialogViewModel(dialog);

        return dialog.ShowDialog(view as Window);
    }

    void Worker()
    {
        IsStatusVisible = true;
        Status          = Localization.Resources.Loading_partitions;

        Nodes = [];

        List<Partition>? partitionsList = Core.Partitions.GetAll(_imageFormat);

        if(partitionsList.Count == 0)
        {
            partitionsList.Add(new Partition
            {
                Name   = Aaru.Localization.Core.Whole_device,
                Length = _imageFormat.Info.Sectors,
                Size   = _imageFormat.Info.Sectors * _imageFormat.Info.SectorSize
            });
        }

        var sequence = 0;

        Status = Localization.Resources.Loading_filesystems;

        PluginRegister plugins = PluginRegister.Singleton;

        foreach(Partition partition in partitionsList)
        {
            var node = new FileSystemModelNode(partition.Name ??
                                               string.Format(Localization.Resources.Partition_0, sequence))
            {
                Partition = partition
            };

            Core.Filesystems.Identify(_imageFormat, out List<string>? idPlugins, partition);

            if(idPlugins.Count > 0)
            {
                var subNodes = new ObservableCollection<FileSystemModelNode>();

                foreach(string pluginName in idPlugins)
                {
                    if(!plugins.Filesystems.TryGetValue(pluginName, out IFilesystem? fs)) continue;
                    if(fs is null) continue;

                    var fsNode = new FileSystemModelNode(fs.Name)
                    {
                        Partition  = partition,
                        Filesystem = fs
                    };

                    try
                    {
                        fs.GetInformation(_imageFormat, partition, Encoding.ASCII, out string? information, out _);

                        fsNode.FilesystemInformation = information;
                    }
                    catch(Exception ex)
                    {
                        SentrySdk.CaptureException(ex);
                    }

                    subNodes.Add(fsNode);
                }

                node.SubNodes = subNodes;
            }

            Nodes.Add(node);
            sequence++;
        }

        LoadDiscView();

        Status          = Localization.Resources.Done;
        IsStatusVisible = false;
    }

    /// <summary>
    ///     Builds the disc view of an image that holds flux captures or bitstreams, decoding its tracks if it holds no
    ///     sectors, and shows it
    /// </summary>
    void LoadDiscView()
    {
        bool hasFlux = _imageFormat is IFluxImage flux                                                &&
                       flux.GetAllFluxCaptures(out List<FluxCapture>? captures) == ErrorNumber.NoError &&
                       captures is { Count: > 0 };

        bool hasBitstreams = _imageFormat is IBitstreamImage bitstreamImage                                      &&
                             bitstreamImage.GetAllBitstreams(out List<BitstreamInfo>? bitstreams) ==
                             ErrorNumber.NoError &&
                             bitstreams is { Count: > 0 };

        if(!hasFlux && !hasBitstreams) return;

        Status = Localization.Resources.Drawing_disc_view;

        DiscView? view;

        try
        {
            view = DiscViewBuilder.FromImage(_imageFormat);
        }
        catch(Exception ex)
        {
            SentrySdk.CaptureException(ex);

            return;
        }

        if(view is null) return;

        List<DiscSideModel> sides = view.Sides.Select(side => new DiscSideModel
                                         {
                                             Side    = side,
                                             View    = view,
                                             Caption = string.Join('\n', DiscViewCaption.Lines(side, view.Kind))
                                         })
                                        .ToList();

        // Brushes belong to the thread that makes them: the interface's
        Dispatcher.UIThread.Post(() =>
        {
            // A view of flux shows densities, and only the tracks with none in these colours
            DiscViewArea[] areas = view.Kind == DiscViewKind.Flux
                                       ? [DiscViewArea.Unformatted, DiscViewArea.NotDumped]
                                       : Enum.GetValues<DiscViewArea>();

            List<DiscLegendModel> legend = areas.Select(static area =>
                                                {
                                                    Spectre.Console.Color colour = DiscViewText.Colour(area);

                                                    return new DiscLegendModel
                                                    {
                                                        Brush = new SolidColorBrush(Color.FromRgb(colour.R,
                                                            colour.G, colour.B)),
                                                        Name = DiscViewCaption.AreaName(area)
                                                    };
                                                })
                                               .ToList();

            DiscScale = new ObservableCollection<IBrush>(Enumerable.Range(0, DISC_SCALE_SQUARES)
                                                                  .Select(static i => DensityBrush(i)));

            DiscSides    = new ObservableCollection<DiscSideModel>(sides);
            DiscLegend   = new ObservableCollection<DiscLegendModel>(legend);
            HasDiscScale = view.Kind == DiscViewKind.Flux;
            HasDiscView  = true;
            OnPropertyChanged(nameof(IsDiscViewVisible));
        });
    }

    /// <summary>The brush of a square of the density scale of a disc view of flux, low to high</summary>
    static IBrush DensityBrush(int square)
    {
        SkiaSharp.SKColor colour = DiscViewPainter.DensityColor(square / (DISC_SCALE_SQUARES - 1.0));

        return new SolidColorBrush(Color.FromRgb(colour.Red, colour.Green, colour.Blue));
    }
}