// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : BitstreamViewerViewModel.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : GUI view models.
//
// --[ Description ] ----------------------------------------------------------
//
//     Bitstream visualiser window.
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
using System.Collections.ObjectModel;
using System.Globalization;
using System.Threading.Tasks;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Core.Graphics;
using Aaru.Gui.Localization;
using Aaru.Gui.Models;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Aaru.Gui.ViewModels.Windows;

/// <summary>What the window is asked to do to the cell view</summary>
public enum BitstreamZoomAction
{
    /// <summary>Zoom in</summary>
    In,
    /// <summary>Zoom out</summary>
    Out,
    /// <summary>Fit the whole track</summary>
    Fit
}

/// <summary>
///     Shows the cells of one track of an image: the bitstream the image stores for it or, if it holds only flux, the
///     track decoded in memory. Loading runs off the UI thread.
/// </summary>
public sealed partial class BitstreamViewerViewModel : ViewModelBase
{
    readonly IBaseImage _image;
    readonly uint       _head;
    readonly ushort     _track;
    readonly byte       _subTrack;

    [ObservableProperty]
    string _goToText = "";
    [ObservableProperty]
    string _goToError = "";
    [ObservableProperty]
    string _hoverText = "";
    [ObservableProperty]
    bool _isBusy = true;
    [ObservableProperty]
    string _message = GUIBitstreamViewer.Status_Reading;
    [ObservableProperty]
    int _selectedSectorIndex = -1;
    [ObservableProperty]
    bool _showAgreement = true;
    [ObservableProperty]
    bool _showClock = true;
    [ObservableProperty]
    bool _showFields = true;
    [ObservableProperty]
    bool _showWeak = true;
    [ObservableProperty]
    string _title;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasView))]
    [NotifyPropertyChangedFor(nameof(HasClock))]
    [NotifyPropertyChangedFor(nameof(HasAgreement))]
    [NotifyPropertyChangedFor(nameof(HasWeak))]
    BitstreamView _view;
    [ObservableProperty]
    string _viewText = "";

    /// <summary>Opens the bitstream of a track of an image</summary>
    /// <param name="image">Image</param>
    /// <param name="head">Physical head</param>
    /// <param name="track">Physical track</param>
    /// <param name="subTrack">Quarter or half step, 0 normally</param>
    public BitstreamViewerViewModel(IBaseImage image, uint head, ushort track, byte subTrack)
    {
        _image    = image;
        _head     = head;
        _track    = track;
        _subTrack = subTrack;

        Title = string.Format(GUIBitstreamViewer.Window_title_0_1, head, track);

        GoToCommand = new RelayCommand(GoTo);

        ZoomInCommand  = new RelayCommand(() => ZoomRequested?.Invoke(this, BitstreamZoomAction.In));
        ZoomOutCommand = new RelayCommand(() => ZoomRequested?.Invoke(this, BitstreamZoomAction.Out));
        FitCommand     = new RelayCommand(() => ZoomRequested?.Invoke(this, BitstreamZoomAction.Fit));

        // The window is only a design-time one without an image
        if(image is null) return;

        _ = Task.Run(Load);
    }

    /// <summary>Design-time constructor</summary>
    public BitstreamViewerViewModel() : this(null, 0, 0, 0) {}

    /// <summary>Whether there are cells to show</summary>
    public bool HasView => View != null;

    /// <summary>Whether clock cells are told apart for this encoding</summary>
    public bool HasClock => View?.HasClock == true;

    /// <summary>Whether revolutions could be compared</summary>
    public bool HasAgreement => View?.Agreement != null;

    /// <summary>Whether the track has weak cells</summary>
    public bool HasWeak => View?.WeakCells > 0;

    /// <summary>What the track is: the header</summary>
    public ObservableCollection<DpmSummaryModel> Summary { get; } = [];

    /// <summary>The sectors found on the track, to go to one</summary>
    public ObservableCollection<string> Sectors { get; } = [];

    /// <summary>Goes to the cell or sector typed</summary>
    public IRelayCommand GoToCommand { get; }

    /// <summary>Zooms in</summary>
    public IRelayCommand ZoomInCommand { get; }

    /// <summary>Zooms out</summary>
    public IRelayCommand ZoomOutCommand { get; }

    /// <summary>Fits the whole track</summary>
    public IRelayCommand FitCommand { get; }

    /// <summary>Raised when the cell view must scroll to a cell: the cell and whether to pick it</summary>
    public event EventHandler<(long cell, bool select)> GoToRequested;

    /// <summary>Raised when the cell view must zoom</summary>
    public event EventHandler<BitstreamZoomAction> ZoomRequested;

    void Load()
    {
        BitstreamViewResult result;

        try
        {
            if(BitstreamViewLoader.HasBitstream(_image, _head, _track, _subTrack))
            {
                lock(_image) result = BitstreamViewLoader.Load(_image, _head, _track, _subTrack);
            }
            else
            {
                if(BitstreamViewLoader.HasFlux(_image, _head, _track, _subTrack))
                    Dispatcher.UIThread.Post(() => Message = GUIBitstreamViewer.Status_Decoding_flux);

                lock(_image) result = BitstreamViewLoader.Load(_image, _head, _track, _subTrack);
            }
        }
        catch(Exception ex)
        {
            result = new BitstreamViewResult(BitstreamViewStatus.ReadError, null, ErrorNumber.InvalidArgument);

            Dispatcher.UIThread.Post(() => Message = string.Format(GUIBitstreamViewer.Status_Read_error_0, ex.Message));

            Dispatcher.UIThread.Post(() => IsBusy = false);

            return;
        }

        Dispatcher.UIThread.Post(() => Loaded(result));
    }

    void Loaded(BitstreamViewResult result)
    {
        IsBusy = false;

        switch(result.Status)
        {
            case BitstreamViewStatus.Loaded:
                Message = "";
                FillSummary(result.View);
                FillSectors(result.View);
                View = result.View;

                break;
            case BitstreamViewStatus.NothingForTrack:
                Message = GUIBitstreamViewer.Status_Nothing_for_track;

                break;
            case BitstreamViewStatus.NothingRecorded:
                Message = GUIBitstreamViewer.Status_Nothing_recorded;

                break;
            default:
                Message = string.Format(GUIBitstreamViewer.Status_Read_error_0, result.Error);

                break;
        }
    }

    void Add(string label, string value)
    {
        Summary.Add(new DpmSummaryModel
        {
            Label = label,
            Value = value
        });
    }

    /// <summary>The header of the view: what the track is and where it comes from</summary>
    void FillSummary(BitstreamView view)
    {
        BitstreamInfo info = view.Info;

        Summary.Clear();

        Add(GUIBitstreamViewer.Header_Encoding, Helpers.LocalizedEnumHelper.GetLocalizedDescription(info.Encoding));
        Add(GUIBitstreamViewer.Header_Cells, info.BitLength.ToString("N0", CultureInfo.CurrentCulture));

        Add(GUIBitstreamViewer.Header_Cell_time,
            info.NominalCellTime == 0
                ? GUIBitstreamViewer.Value_Unknown
                : string.Format(GUIBitstreamViewer.Value_Cell_time_0, info.NominalCellTime / 1000.0));

        Add(GUIBitstreamViewer.Header_Construction, Construction(info.Construction));

        Add(GUIBitstreamViewer.Header_Origin,
            view.Origin == BitstreamOrigin.Stored
                ? GUIBitstreamViewer.Value_Origin_stored
                : GUIBitstreamViewer.Value_Origin_decoded);

        Add(GUIBitstreamViewer.Header_Weak_mask,
            view.WeakCells > 0
                ? string.Format(GUIBitstreamViewer.Value_Weak_0_1, view.WeakCells,
                                (double)view.WeakCells / Math.Max(1, view.Length))
                : GUIBitstreamViewer.Value_None);

        Add(GUIBitstreamViewer.Header_Write_splice,
            info.Flags.HasFlag(BitstreamFlags.HasWriteSplice)
                ? string.Format(GUIBitstreamViewer.Value_Write_splice_at_0, info.WriteSplice)
                : GUIBitstreamViewer.Value_None);

        if(view.Revolutions > 0)
            Add(GUIBitstreamViewer.Header_Revolutions,
                string.Format(GUIBitstreamViewer.Value_Revolutions_0, view.Revolutions));

        if(info.Agreement != 0xFFFF)
            Add(GUIBitstreamViewer.Header_Agreement,
                string.Format(GUIBitstreamViewer.Value_Agreement_stored_0, info.Agreement / 10000.0));

        for(int i = 0; i < view.Sources.Length; i++)
        {
            BitstreamSource s = view.Sources[i];

            Add(i == 0 ? GUIBitstreamViewer.Header_Sources : "",
                string.Format(GUIBitstreamViewer.Value_Source_0_1_2_3, s.CaptureIndex, s.Revolution, s.FirstCell,
                              s.LastCell));
        }

        if(view.Sectors.Count > 0)
        {
            int failed = 0;

            foreach(BitstreamSector sector in view.Sectors)
                if(!sector.Valid)
                    failed++;

            Add(GUIBitstreamViewer.Header_Sectors,
                string.Format(GUIBitstreamViewer.Value_Sectors_0_1, view.Sectors.Count, failed));
        }
    }

    void FillSectors(BitstreamView view)
    {
        Sectors.Clear();

        foreach(BitstreamSector s in view.Sectors)
        {
            string text = string.Format(GUIBitstreamViewer.Sector_item_0_1_2, s.Number, s.Cylinder, s.Head);

            if(!s.Valid) text += ", " + GUIBitstreamViewer.Sector_failed;

            if(s.Deleted) text += ", " + GUIBitstreamViewer.Sector_deleted;

            if(s.Occurrence > 0) text += ", " + string.Format(GUIBitstreamViewer.Sector_repeated_0, s.Occurrence);

            Sectors.Add(text);
        }
    }

    static string Construction(BitstreamConstruction construction)
    {
        return construction switch
               {
                   BitstreamConstruction.SingleRevolution => GUIBitstreamViewer.Construction_Single_revolution,
                   BitstreamConstruction.Composite        => GUIBitstreamViewer.Construction_Composite,
                   BitstreamConstruction.Consensus        => GUIBitstreamViewer.Construction_Consensus,
                   BitstreamConstruction.Imported         => GUIBitstreamViewer.Construction_Imported,
                   BitstreamConstruction.Joint            => GUIBitstreamViewer.Construction_Joint,
                   _                                      => GUIBitstreamViewer.Construction_Unknown
               };
    }

    /// <summary>What a kind of field is called</summary>
    public static string KindName(BitstreamRegionKind kind)
    {
        return kind switch
               {
                   BitstreamRegionKind.Sync         => GUIBitstreamViewer.Legend_Sync,
                   BitstreamRegionKind.AddressMark  => GUIBitstreamViewer.Legend_Address_mark,
                   BitstreamRegionKind.AddressField => GUIBitstreamViewer.Legend_Address_field,
                   BitstreamRegionKind.AddressCrc   => GUIBitstreamViewer.Legend_Address_check,
                   BitstreamRegionKind.DataMark     => GUIBitstreamViewer.Legend_Data_mark,
                   BitstreamRegionKind.Data         => GUIBitstreamViewer.Legend_Data,
                   BitstreamRegionKind.DataCrc      => GUIBitstreamViewer.Legend_Data_check,
                   _                                => GUIBitstreamViewer.Legend_Gap
               };
    }

    /// <summary>What is known of a cell: role, field, sector, the byte it is in, weakness and agreement</summary>
    /// <param name="cell">Cell, -1 for none</param>
    /// <returns>The readout, empty for no cell</returns>
    public string Describe(long cell)
    {
        if(View is not { } view || cell < 0 || cell >= view.Length) return "";

        System.Collections.Generic.List<string> parts =
        [
            string.Format(GUIBitstreamViewer.Hover_Cell_0_1, cell, view.Length)
        ];

        if(view.HasClock)
            parts.Add(view.IsClock(cell) ? GUIBitstreamViewer.Hover_Clock : GUIBitstreamViewer.Hover_Data);

        parts.Add(view[cell] ? GUIBitstreamViewer.Hover_Transition : GUIBitstreamViewer.Hover_No_transition);

        int r = view.RegionAt(cell);

        if(r >= 0)
        {
            BitstreamRegion region = view.Regions[r];
            BitstreamSector sector = view.Sectors[region.Sector];

            parts.Add(KindName(region.Kind) +
                      (region.Valid ? "" : " (" + GUIBitstreamViewer.Legend_Check_failed + ")"));
            parts.Add(string.Format(GUIBitstreamViewer.Hover_Sector_0_1_2, sector.Number, sector.Cylinder,
                                    sector.Head));
        }
        else
            parts.Add(GUIBitstreamViewer.Legend_Gap);

        byte value = view.RawByte(cell, out long first);

        parts.Add(string.Format(GUIBitstreamViewer.Hover_Byte_0_1_2, value, first, first + 15));

        if(view.IsWeak(cell)) parts.Add(GUIBitstreamViewer.Hover_Weak);

        byte agreement = view.AgreementAt(cell);

        if(agreement != 255) parts.Add(string.Format(GUIBitstreamViewer.Hover_Agreement_0, agreement));

        return string.Join(" · ", parts);
    }

    partial void OnSelectedSectorIndexChanged(int value)
    {
        if(View is null || value < 0 || value >= View.Sectors.Count) return;

        GoToRequested?.Invoke(this, (View.Sectors[value].FirstCell % Math.Max(1, View.Length), true));
    }

    void GoTo()
    {
        GoToError = "";

        if(View is null || string.IsNullOrWhiteSpace(GoToText)) return;

        if(View.TryResolve(GoToText, out long cell, out int _))
        {
            GoToRequested?.Invoke(this, (cell, true));

            return;
        }

        string text = GoToText.Trim();

        if(text.Length > 1 && text[0] is 's' or 'S' && int.TryParse(text[1..], out int number))
            GoToError = string.Format(GUIBitstreamViewer.Error_Sector_not_found_0, number);
        else if(long.TryParse(text, out long _) || text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            GoToError = string.Format(GUIBitstreamViewer.Error_Cell_out_of_range_0, View.Length);
        else
            GoToError = GUIBitstreamViewer.Error_Not_a_cell_or_sector;
    }
}
