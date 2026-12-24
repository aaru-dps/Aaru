// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FluxViewerViewModel.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : GUI view models.
//
// --[ Description ] ----------------------------------------------------------
//
//     View model of the flux visualiser window.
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
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Core.Graphics;
using Aaru.Flux;
using Aaru.Gui.Localization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Aaru.Gui.ViewModels.Windows;

/// <summary>View model of the flux visualiser: one track of a flux image, its histogram, intervals and disc</summary>
public sealed partial class FluxViewerViewModel : ViewModelBase
{
    readonly IFluxImage            _flux;
    readonly List<FluxCapture>     _captures = [];
    CancellationTokenSource        _loading;
    bool                           _updatingSelectors;
    FluxTrackView                  _view;

    [ObservableProperty]
    string _title = "";
    [ObservableProperty]
    string _message = "";
    [ObservableProperty]
    bool _hasFlux;
    [ObservableProperty]
    bool _isLoading;
    [ObservableProperty]
    string _headerTrack = "";
    [ObservableProperty]
    string _headerCaptures = "";
    [ObservableProperty]
    string _headerRevolutions = "";
    [ObservableProperty]
    string _headerRotation = "";
    [ObservableProperty]
    string _headerTransitions = "";
    [ObservableProperty]
    string _headerResolution = "";
    [ObservableProperty]
    string _headerFamily = "";
    [ObservableProperty]
    List<uint> _heads = [];
    [ObservableProperty]
    List<ushort> _tracks = [];
    [ObservableProperty]
    List<byte> _subTracks = [];
    [ObservableProperty]
    List<uint> _captureIndexes = [];
    [ObservableProperty]
    List<string> _revolutionChoices = [];
    [ObservableProperty]
    uint _selectedHead;
    [ObservableProperty]
    ushort _selectedTrack;
    [ObservableProperty]
    byte _selectedSubTrack;
    [ObservableProperty]
    uint _selectedCapture;
    [ObservableProperty]
    int _selectedRevolution;
    [ObservableProperty]
    bool _overlay = true;
    [ObservableProperty]
    bool _logarithmic;
    [ObservableProperty]
    int _measureIndex;
    [ObservableProperty]
    IReadOnlyList<FluxRevolutionSeries> _revolutions = [];
    [ObservableProperty]
    FluxSelection _selection;
    [ObservableProperty]
    double _longestInterval = 10000;
    [ObservableProperty]
    string _hoverText = "";

    /// <summary>Design-time constructor</summary>
    public FluxViewerViewModel() {}

    /// <summary>Opens a track of a flux image</summary>
    /// <param name="image">Image, it must implement <see cref="IFluxImage" /></param>
    /// <param name="head">Head</param>
    /// <param name="track">Track</param>
    /// <param name="subTrack">Sub-track</param>
    public FluxViewerViewModel(IBaseImage image, uint head, ushort track, byte subTrack)
    {
        _flux = image as IFluxImage;

        _updatingSelectors = true;
        _selectedHead      = head;
        _selectedTrack     = track;
        _selectedSubTrack  = subTrack;
        _title             = string.Format(GUIFluxViewer.Title_Flux_viewer, head, track);
        _headerTrack       = string.Format(GUIFluxViewer.Header_Track_0_1, head, track);

        if(_flux is null || _flux.GetAllFluxCaptures(out List<FluxCapture> captures) != ErrorNumber.NoError ||
           captures is null)
        {
            _message = GUIFluxViewer.Message_Not_flux_image;
            _updatingSelectors = false;

            return;
        }

        _captures.AddRange(captures);
        _heads = _captures.Select(static c => c.Head).Append(head).Distinct().Order().ToList();
        FillTracks();
        FillCaptures(true);
        _updatingSelectors = false;

        _ = LoadAsync();
    }

    /// <summary>Whether the image holds flux, and so the selectors apply</summary>
    public bool HasImage => _flux is not null;

    /// <summary>Index of the radius measure of the disc view: 0 interval, 1 density</summary>
    public FluxPolarMeasure Measure => MeasureIndex == 1 ? FluxPolarMeasure.Density : FluxPolarMeasure.Interval;

    /// <summary>Tracks and sub-tracks of the selected head</summary>
    void FillTracks()
    {
        Tracks = _captures.Where(c => c.Head == SelectedHead)
                          .Select(static c => c.Track)
                          .Append(SelectedTrack)
                          .Distinct()
                          .Order()
                          .ToList();

        SubTracks = _captures.Where(c => c.Head == SelectedHead && c.Track == SelectedTrack)
                             .Select(static c => c.SubTrack)
                             .Append(SelectedSubTrack)
                             .Distinct()
                             .Order()
                             .ToList();
    }

    /// <summary>Captures of the selected track, selecting the first if requested or if the selected is not there</summary>
    void FillCaptures(bool selectFirst)
    {
        CaptureIndexes = _captures.Where(c => c.Head == SelectedHead && c.Track == SelectedTrack &&
                                              c.SubTrack == SelectedSubTrack)
                                  .Select(static c => c.CaptureIndex)
                                  .Order()
                                  .ToList();

        if(selectFirst || !CaptureIndexes.Contains(SelectedCapture))
            SelectedCapture = CaptureIndexes.Count > 0 ? CaptureIndexes[0] : 0;
    }

    partial void OnSelectedHeadChanged(uint value)
    {
        if(_updatingSelectors) return;

        _updatingSelectors = true;

        // Keep the track if the head has it, else the first
        FillTracks();
        SelectedTrack = Tracks.Contains(SelectedTrack) || Tracks.Count == 0 ? SelectedTrack : Tracks[0];
        FillTracks();
        SelectedSubTrack = SubTracks.Contains(SelectedSubTrack) || SubTracks.Count == 0 ? SelectedSubTrack : SubTracks[0];
        FillCaptures(true);
        _updatingSelectors = false;

        _ = LoadAsync();
    }

    partial void OnSelectedTrackChanged(ushort value)
    {
        if(_updatingSelectors) return;

        _updatingSelectors = true;
        FillTracks();
        SelectedSubTrack = SubTracks.Contains(SelectedSubTrack) || SubTracks.Count == 0 ? SelectedSubTrack : SubTracks[0];
        FillCaptures(true);
        _updatingSelectors = false;

        _ = LoadAsync();
    }

    partial void OnSelectedSubTrackChanged(byte value)
    {
        if(_updatingSelectors) return;

        _updatingSelectors = true;
        FillCaptures(true);
        _updatingSelectors = false;

        _ = LoadAsync();
    }

    partial void OnSelectedCaptureChanged(uint value)
    {
        if(!_updatingSelectors) _ = LoadAsync();
    }

    partial void OnSelectedRevolutionChanged(int value)
    {
        if(!_updatingSelectors && _view is not null) _ = SelectRevolutionAsync();
    }

    /// <summary>Reads the selected capture and shows it</summary>
    async Task LoadAsync()
    {
        _loading?.Cancel();

        CancellationTokenSource source = new();
        _loading = source;
        CancellationToken token = source.Token;

        Title        = string.Format(GUIFluxViewer.Title_Flux_viewer, SelectedHead, SelectedTrack);
        HeaderTrack  = string.Format(GUIFluxViewer.Header_Track_0_1, SelectedHead, SelectedTrack);
        IsLoading    = true;
        HasFlux      = false;
        Message      = GUIFluxViewer.Message_Loading_flux;

        FluxCapture capture = _captures.FirstOrDefault(c => c.Head == SelectedHead && c.Track == SelectedTrack &&
                                                            c.SubTrack == SelectedSubTrack &&
                                                            c.CaptureIndex == SelectedCapture);

        int captureCount = _captures.Count(c => c.Head == SelectedHead && c.Track == SelectedTrack &&
                                                c.SubTrack == SelectedSubTrack);

        HeaderCaptures = string.Format(GUIFluxViewer.Header_Captures_0, captureCount);

        if(capture is null)
        {
            Clear(GUIFluxViewer.Message_No_flux);

            return;
        }

        (FluxTrackView view, FluxSelection selection, string error) result =
            await Task.Run(() => Read(capture, token), token).ConfigureAwait(true);

        if(token.IsCancellationRequested) return;

        IsLoading = false;

        if(result.view is null)
        {
            Clear(result.error ?? GUIFluxViewer.Message_No_flux);

            return;
        }

        _view = result.view;

        _updatingSelectors = true;

        RevolutionChoices = new[] { GUIFluxViewer.Item_All_revolutions }
                           .Concat(Enumerable.Range(1, _view.Revolutions.Length)
                                             .Select(static r => string.Format(GUIFluxViewer.Item_Revolution_0, r)))
                           .ToList();

        // Setting the choices clears the selection of the combo box: select again
        SelectedRevolution = -1;
        SelectedRevolution = 0;
        _updatingSelectors = false;

        HeaderRevolutions  = string.Format(GUIFluxViewer.Header_Revolutions_0, _view.Revolutions.Length);
        HeaderResolution   = string.Format(GUIFluxViewer.Header_Resolution_0, _view.Resolution);
        Message            = "";
        HasFlux            = true;

        Show(result.selection, _view.Revolutions);
    }

    /// <summary>Reads a capture and prepares it, off the UI thread</summary>
    (FluxTrackView view, FluxSelection selection, string error) Read(FluxCapture capture, CancellationToken token)
    {
        try
        {
            ErrorNumber error;
            ulong       indexResolution, dataResolution;
            byte[]      indexBuffer,     dataBuffer;

            // The image may be in use by other windows
            lock(_flux)
            {
                error = _flux.ReadFluxCapture(capture.Head, capture.Track, capture.SubTrack, capture.CaptureIndex,
                                              out indexResolution, out dataResolution, out indexBuffer,
                                              out dataBuffer);
            }

            if(error != ErrorNumber.NoError)
                return (null, null, string.Format(GUIFluxViewer.Message_Error_reading_flux_0, error));

            token.ThrowIfCancellationRequested();

            List<Revolution> revolutions = FluxTrack.Revolutions(dataResolution,
                                                                 FluxCodec.Decode(dataBuffer),
                                                                 indexResolution,
                                                                 FluxCodec.Decode(indexBuffer));

            if(revolutions.Count == 0) return (null, null, GUIFluxViewer.Message_No_flux);

            FluxTrackView view = FluxTrackView.Build(revolutions, dataResolution);

            token.ThrowIfCancellationRequested();

            return (view, view.Analyze(-1), null);
        }
        catch(OperationCanceledException)
        {
            return (null, null, null);
        }
        catch(Exception ex)
        {
            return (null, null, string.Format(GUIFluxViewer.Message_Error_reading_flux_0, ex.Message));
        }
    }

    /// <summary>Shows no flux, with the reason</summary>
    void Clear(string message)
    {
        _view             = null;
        IsLoading         = false;
        HasFlux           = false;
        Message           = message;
        Revolutions       = [];
        Selection         = null;
        RevolutionChoices = [];
        HeaderRevolutions = "";
        HeaderRotation    = "";
        HeaderTransitions = "";
        HeaderResolution  = "";
        HeaderFamily      = "";
    }

    /// <summary>Analyzes the chosen revolution, or all, off the UI thread</summary>
    async Task SelectRevolutionAsync()
    {
        FluxTrackView view     = _view;
        int           chosen   = SelectedRevolution - 1;
        FluxSelection selection = await Task.Run(() => view.Analyze(chosen)).ConfigureAwait(true);

        if(view != _view || chosen != SelectedRevolution - 1) return;

        Show(selection, view.Select(chosen).ToArray());
    }

    /// <summary>Puts a selection on screen: plots and header</summary>
    void Show(FluxSelection selection, IReadOnlyList<FluxRevolutionSeries> revolutions)
    {
        Revolutions     = revolutions;
        Selection       = selection;
        LongestInterval = selection.Histogram.Total == 0 ? 10000 : selection.Histogram.Limit;

        FluxStatistics statistics = selection.Statistics;

        HeaderRotation    = string.Format(GUIFluxViewer.Header_Rotation_0, statistics.Rpm);
        HeaderTransitions = string.Format(GUIFluxViewer.Header_Transitions_0, statistics.TransitionsPerRevolution);
        HeaderFamily = string.Format(GUIFluxViewer.Header_Family_0_1_2,
                                     FamilyName(statistics.Family),
                                     statistics.CellTime,
                                     statistics.BandFit);
    }

    /// <summary>Localised name of an encoding family</summary>
    public static string FamilyName(EncodingFamily family)
    {
        return family switch
               {
                   EncodingFamily.Fm  => GUIFluxViewer.Family_Fm,
                   EncodingFamily.Mfm => GUIFluxViewer.Family_Mfm,
                   EncodingFamily.Gcr => GUIFluxViewer.Family_Gcr,
                   EncodingFamily.None => GUIFluxViewer.Family_None,
                   _                  => GUIFluxViewer.Family_Unknown
               };
    }
}