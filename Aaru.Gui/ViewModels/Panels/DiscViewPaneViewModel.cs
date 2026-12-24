// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : DiscViewPaneViewModel.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : GUI view models.
//
// --[ Description ] ----------------------------------------------------------
//
//     View model of the disc view pane.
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
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Aaru.CommonTypes.Interfaces;
using Aaru.Core.Graphics;
using Aaru.Gui.Controls;
using Aaru.Gui.Localization;
using Aaru.Gui.Views.Windows;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sentry;

namespace Aaru.Gui.ViewModels.Panels;

/// <summary>An entry of the legend under the disc view: a colour and what it means</summary>
/// <param name="Name">What the colour means</param>
/// <param name="Brush">The colour, or the scale of colours</param>
/// <param name="Wide">Whether the swatch is a scale, wider than a single colour's</param>
public sealed record DiscViewLegendEntry(string Name, IBrush Brush, bool Wide = false);

/// <summary>
///     View model of the disc view pane: the view of a floppy disk as rings with its layers, caption, legend and
///     export. Built from an image off the UI thread, or given views as they grow while dumping or decoding.
/// </summary>
public sealed partial class DiscViewPaneViewModel : ViewModelBase
{
    /// <summary>Height of the exported pictures, as the CLI's default</summary>
    const int EXPORT_HEIGHT = 1080;

    readonly Window     _owner;
    IBaseImage          _image;

    [ObservableProperty]
    DiscView _view;
    [ObservableProperty]
    DiscView _densityView;
    [ObservableProperty]
    DiscViewTrackData _trackData;
    [ObservableProperty]
    bool _isBuilding;
    [ObservableProperty]
    bool _showSectorStatus = true;
    [ObservableProperty]
    bool _showFieldStructure = true;
    [ObservableProperty]
    bool _showFluxDensity = true;
    [ObservableProperty]
    bool _showWeakAreas = true;
    [ObservableProperty]
    bool _showIndexMark = true;
    [ObservableProperty]
    bool _hasDensity;
    [ObservableProperty]
    bool _hasView;
    [ObservableProperty]
    string _hoverText = "";
    [ObservableProperty]
    string _errorText = "";

    /// <summary>Creates the pane</summary>
    /// <param name="owner">Window the visualisers opened from the view belong to, and the file pickers</param>
    public DiscViewPaneViewModel(Window owner)
    {
        _owner           = owner;
        Captions         = [];
        Legend           = [];
        ExportPngCommand = new AsyncRelayCommand(ExportPngAsync, () => HasView);
        ExportSvgCommand = new AsyncRelayCommand(ExportSvgAsync, () => HasView);
        TrackData        = new DiscViewTrackData([], [], []);
    }

    /// <summary>The caption under each disc, a line each</summary>
    public IReadOnlyList<string> Captions { get; private set; }

    /// <summary>What the colours of the view mean</summary>
    public IReadOnlyList<DiscViewLegendEntry> Legend { get; private set; }

    /// <summary>Exports the view as a PNG</summary>
    public IAsyncRelayCommand ExportPngCommand { get; }

    /// <summary>Exports the view as an SVG</summary>
    public IAsyncRelayCommand ExportSvgCommand { get; }

    /// <summary>Whether an image can hold a disc view: it holds bitstreams or flux</summary>
    /// <param name="image">The image</param>
    /// <returns><c>true</c> if <see cref="Load" /> may find a view</returns>
    public static bool CanHaveView(IBaseImage image) =>
        image is not null && (DiscViewBuilder.HasBitstreams(image) || DiscViewBuilder.HasFlux(image));

    /// <summary>
    ///     Builds the view of an image off the UI thread and shows it, with the visualisers its tracks open in
    /// </summary>
    /// <param name="image">The image</param>
    /// <returns>The task that builds it</returns>
    public async Task Load(IBaseImage image)
    {
        _image    = image;
        IsBuilding = true;

        try
        {
            (DiscView view, DiscView density, DiscViewTrackData data) = await Task.Run(() =>
            {
                DiscView built = DiscViewBuilder.FromImage(image);

                // A view of sectors has the flux density of the same image as a layer, if it has flux
                DiscView flux = built is { Kind: DiscViewKind.Sectors } && image is IFluxImage fluxImage &&
                                DiscViewBuilder.HasFlux(image)
                                    ? DiscViewBuilder.FromFluxImage(fluxImage)
                                    : null;

                return (built, flux, new DiscViewTrackData(image));
            });

            TrackData = data;
            SetView(view, density);
        }
        catch(Exception ex)
        {
            SentrySdk.CaptureException(ex);
            ErrorText = ex.Message;
        }
        finally
        {
            IsBuilding = false;
        }
    }

    /// <summary>
    ///     Tells which image the tracks clicked are opened from, and which of them it can show: the view itself is not
    ///     changed
    /// </summary>
    /// <param name="image">The image</param>
    public void SetImage(IBaseImage image)
    {
        _image    = image;
        TrackData = new DiscViewTrackData(image);
    }

    /// <summary>Shows a view: its caption and legend are made, and the layers that apply are chosen</summary>
    /// <param name="view">The view, <c>null</c> to show nothing</param>
    /// <param name="density">A view of the flux of the same image for the flux density layer, or <c>null</c></param>
    public void SetView(DiscView view, DiscView density = null)
    {
        bool first = View is null;

        Captions = view is null
                       ? []
                       : view.Sides.Select(s => string.Join(Environment.NewLine,
                                                            DiscViewCaption.Lines(s, view.Kind)))
                             .ToList();

        Legend = view is null ? [] : MakeLegend(view.Kind);

        OnPropertyChanged(nameof(Captions));
        OnPropertyChanged(nameof(Legend));

        HasDensity = view is not null && (view.Kind == DiscViewKind.Flux || density is not null);

        // A view of sectors shows its sectors; the flux under them is for the user to turn on
        if(first && view is not null) ShowFluxDensity = view.Kind == DiscViewKind.Flux;

        DensityView = density;
        View        = view;
        HasView     = view is not null;

        ExportPngCommand.NotifyCanExecuteChanged();
        ExportSvgCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Entries of the legend of a kind of view</summary>
    static List<DiscViewLegendEntry> MakeLegend(DiscViewKind kind)
    {
        List<DiscViewLegendEntry> entries = [];

        if(kind == DiscViewKind.Flux)
        {
            entries.Add(new DiscViewLegendEntry($"{Aaru.Localization.Core.Disc_view_flux_density}: " +
                                                $"{Aaru.Localization.Core.Disc_view_density_low} - " +
                                                Aaru.Localization.Core.Disc_view_density_high,
                                                DensityScale(), true));

            foreach(DiscViewArea area in new[] { DiscViewArea.Unformatted, DiscViewArea.NotDumped })
                entries.Add(new DiscViewLegendEntry(DiscViewCaption.AreaName(area), Brush(area)));

            return entries;
        }

        foreach(DiscViewArea area in Enum.GetValues<DiscViewArea>())
            entries.Add(new DiscViewLegendEntry(DiscViewCaption.AreaName(area), Brush(area)));

        return entries;
    }

    static IBrush Brush(DiscViewArea area)
    {
        SkiaSharp.SKColor color = DiscViewPainter.Color(area);

        return new SolidColorBrush(Color.FromRgb(color.Red, color.Green, color.Blue));
    }

    static IBrush DensityScale()
    {
        LinearGradientBrush brush = new()
        {
            StartPoint = new Avalonia.RelativePoint(0, 0, Avalonia.RelativeUnit.Relative),
            EndPoint   = new Avalonia.RelativePoint(1, 0, Avalonia.RelativeUnit.Relative)
        };

        for(int i = 0; i <= 4; i++)
        {
            SkiaSharp.SKColor color = DiscViewPainter.DensityColor(i / 4.0);
            brush.GradientStops.Add(new GradientStop(Color.FromRgb(color.Red, color.Green, color.Blue), i / 4.0));
        }

        return brush;
    }

    /// <summary>Opens a track the user chose in a visualiser</summary>
    /// <param name="e">What was chosen</param>
    public void OpenTrack(DiscViewTrackEventArgs e)
    {
        if(_image is null) return;

        switch(e.Target)
        {
            case DiscViewTarget.Flux:
                FluxViewer.Open(_owner, _image, e.Head, e.Track, e.SubTrack);

                break;
            case DiscViewTarget.Bitstream:
                BitstreamViewer.Open(_owner, _image, e.Head, e.Track, e.SubTrack);

                break;
            default:
                SectorViewer viewer = SectorViewer.Open(_owner, _image, e.Head, e.Track, e.SubTrack);

                if(e.SectorId is { } id && viewer.DataContext is ViewModels.Windows.SectorViewerViewModel model)
                    model.SelectSector(id);

                break;
        }
    }

    Task ExportPngAsync() => ExportAsync(GUIDiscView.Title_Export_PNG, GUIDiscView.FilePicker_PNG_image, "*.png",
                                         "image/png", "png", static (view, stream) =>
                                             DiscViewPainter.WriteTo(view, EXPORT_HEIGHT, stream));

    Task ExportSvgAsync() => ExportAsync(GUIDiscView.Title_Export_SVG, GUIDiscView.FilePicker_SVG_image, "*.svg",
                                         "image/svg+xml", "svg", static (view, stream) =>
                                             DiscViewPainter.WriteSvg(view, EXPORT_HEIGHT, stream));

    async Task ExportAsync(string title, string typeName, string pattern, string mime, string extension,
                           Action<DiscView, Stream> write)
    {
        DiscView view = View;

        if(view is null || _owner is null) return;

        IStorageFile file = await _owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = title,
            DefaultExtension = extension,
            SuggestedFileName = "disc-view." + extension,
            FileTypeChoices =
            [
                new FilePickerFileType(typeName)
                {
                    Patterns  = [pattern],
                    MimeTypes = [mime]
                }
            ]
        });

        if(file is null) return;

        try
        {
            await Task.Run(() =>
            {
                using FileStream stream = new(file.Path.LocalPath, FileMode.Create, FileAccess.Write);
                write(view, stream);
            });

            ErrorText = "";
        }
        catch(Exception ex)
        {
            SentrySdk.CaptureException(ex);
            ErrorText = string.Format(GUIDiscView.Message_Export_failed_0, ex.Message);
        }
    }
}