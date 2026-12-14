// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : SectorViewerViewModel.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : GUI view models.
//
// --[ Description ] ----------------------------------------------------------
//
//     View model of the sector viewer window.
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

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Core.Image.SectorView;
using Aaru.Flux.Recovery;
using Aaru.Gui.Controls;
using Aaru.Gui.Helpers;
using Aaru.Gui.Localization;
using Aaru.Gui.Models;
using Avalonia.Media;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Aaru.Gui.ViewModels.Windows;

/// <summary>
///     The sectors of a floppy track in physical order, with their status, where each came from, their data, and how
///     each revolution read them
/// </summary>
public sealed partial class SectorViewerViewModel : ViewModelBase
{
    readonly IBaseImage _image;
    readonly uint       _head;
    readonly ushort     _track;
    readonly byte       _subTrack;

    FloppyTrack          _decoded;
    SectorViewTrack      _track0;
    byte[]               _trackData;
    FloppySectorInfo[]   _trackSectors;
    bool                 _fluxAvailable;
    int                  _generation;

    [ObservableProperty]
    string _title;
    [ObservableProperty]
    string _encodingText;
    [ObservableProperty]
    string _dataRateText;
    [ObservableProperty]
    string _rotationText;
    [ObservableProperty]
    string _sectorsText;
    [ObservableProperty]
    string _summaryText;
    [ObservableProperty]
    string _provenanceText;
    [ObservableProperty]
    bool _hasLayout;
    [ObservableProperty]
    bool _isDecoding;
    [ObservableProperty]
    bool _reconstructedWarningVisible;
    [ObservableProperty]
    SectorViewerRowModel _selectedRow;
    [ObservableProperty]
    byte[] _hexData = [];
    [ObservableProperty]
    List<ColorRange> _hexHighlights = [];
    [ObservableProperty]
    string _hexHeader;
    [ObservableProperty]
    string _hexNote;
    [ObservableProperty]
    string _readsNote;
    [ObservableProperty]
    bool _showTwins = true;
    [ObservableProperty]
    bool _voting;
    [ObservableProperty]
    bool _splice;
    [ObservableProperty]
    bool _repair;

    /// <summary>Opens the sector viewer on a track</summary>
    /// <param name="image">The image</param>
    /// <param name="head">Physical head</param>
    /// <param name="track">Physical track</param>
    /// <param name="subTrack">Quarter or half step, 0 normally</param>
    public SectorViewerViewModel(IBaseImage image, uint head, ushort track, byte subTrack)
    {
        _image    = image;
        _head     = head;
        _track    = track;
        _subTrack = subTrack;

        Title = subTrack == 0
                    ? string.Format(GUISectorViewer.Title_Track_0_head_1, track, head)
                    : string.Format(GUISectorViewer.Title_Track_0_head_1_step_2, track, head, subTrack);

        DecodeFluxCommand = new RelayCommand(DecodeFlux, () => FluxAvailable && !IsDecoding);

        _fluxAvailable = SectorViewFlux.HasFlux(image, head, track, subTrack);

        LoadLayout();

        if(_fluxAvailable)
            DecodeFlux();
    }

    /// <summary>Sectors of the track, in physical order; twins only if <see cref="ShowTwins" /></summary>
    public ObservableCollection<SectorViewerRowModel> Sectors { get; } = [];

    /// <summary>How each revolution read the selected sector</summary>
    public ObservableCollection<SectorViewerReadModel> Reads { get; } = [];

    /// <summary>Decodes the flux of the track again, with the reconstruction switches chosen</summary>
    public ICommand DecodeFluxCommand { get; }

    /// <summary>Whether the image holds flux of the track, so how its sectors were obtained can be told</summary>
    public bool FluxAvailable => _fluxAvailable;

    /// <summary>The track, as the viewer lists it</summary>
    public SectorViewTrack Track => _track0;

    partial void OnShowTwinsChanged(bool value)
    {
        Refill();
    }

    partial void OnSelectedRowChanged(SectorViewerRowModel value)
    {
        ShowSelected();
    }

    partial void OnIsDecodingChanged(bool value)
    {
        (DecodeFluxCommand as RelayCommand)?.NotifyCanExecuteChanged();
    }

    /// <summary>Selects the first sector of the track whose ID has a sector number, and shows it</summary>
    /// <param name="idSector">Sector number (R) of the ID field</param>
    /// <returns><c>true</c> if the track has such a sector</returns>
    public bool SelectSector(ushort idSector)
    {
        SectorViewerRowModel found = Sectors.FirstOrDefault(r => r.Row.Sector.IdSector == idSector);

        if(found is null && !ShowTwins)
        {
            ShowTwins = true;
            found     = Sectors.FirstOrDefault(r => r.Row.Sector.IdSector == idSector);
        }

        if(found is null) return false;

        SelectedRow = found;

        return true;
    }

    void LoadLayout()
    {
        FloppyTrackInfo     info    = default;
        FloppySectorInfo[]  sectors = [];

        HasLayout = _image is IFloppyImage floppy;

        lock(_image)
        {
            if(_image is IFloppyImage image                                                                      &&
               image.GetFloppyTrackLayout(_head, _track, _subTrack, out info, out sectors) == ErrorNumber.NoError)
            {
                if(image.ReadFloppyTrack(_head, _track, _subTrack, out byte[] buffer, out FloppySectorInfo[] read) ==
                   ErrorNumber.NoError)
                {
                    _trackData    = buffer;
                    _trackSectors = read;
                }
            }
            else
                HasLayout = false;
        }

        _track0 = SectorViewBuilder.Build(info, sectors ?? []);

        if(!HasLayout)
        {
            ProvenanceText = _fluxAvailable ? GUISectorViewer.Note_Decoding_flux
                                            : GUISectorViewer.Note_Track_has_no_layout;

            SectorsText = "0";

            return;
        }

        ProvenanceText = _fluxAvailable ? GUISectorViewer.Note_Decoding_flux
                                        : GUISectorViewer.Note_Stored_sectors_only;

        ShowHeader();
        Refill();
    }

    void ShowHeader()
    {
        FloppyTrackInfo info = _track0.Info;

        EncodingText = (info.Flags & FloppyTrackFlags.Unformatted) != 0
                           ? GUISectorViewer.Value_Unformatted
                           : info.Encoding == FloppyEncoding.Unknown
                               ? GUISectorViewer.Value_Unknown
                               : LocalizedEnumHelper.GetLocalizedDescription(info.Encoding);

        DataRateText = info.DataRateKbps == 0
                           ? GUISectorViewer.Value_Unknown
                           : string.Format(GUISectorViewer.Value_Data_rate_0, info.DataRateKbps);

        RotationText = info.Rpm == 0
                           ? GUISectorViewer.Value_Unknown
                           : string.Format(GUISectorViewer.Value_Rotation_0, info.Rpm);

        SectorsText = _track0.Rows.Count.ToString(CultureInfo.CurrentCulture);

        int recovered = _track0.Count(SectorViewStatus.Voted)    + _track0.Count(SectorViewStatus.Spliced) +
                        _track0.Count(SectorViewStatus.Repaired);

        SummaryText = string.Format(GUISectorViewer.Summary_Counts_0_1_2_3_4_5, _track0.Count(SectorViewStatus.Good),
                                    recovered, _track0.Count(SectorViewStatus.Weak),
                                    _track0.Count(SectorViewStatus.Bad), _track0.Count(SectorViewStatus.NotFound),
                                    _track0.Count(SectorViewStatus.WrittenOver));

        ReconstructedWarningVisible = recovered > 0;
    }

    void Refill()
    {
        int selected = SelectedRow?.Row.Slot ?? -1;

        Sectors.Clear();

        if(_track0 is null) return;

        foreach(SectorViewRow row in _track0.Rows)
        {
            if(!ShowTwins && row.Occurrence > 0) continue;

            Sectors.Add(Model(row));
        }

        SelectedRow = Sectors.FirstOrDefault(r => r.Row.Slot == selected) ?? Sectors.FirstOrDefault();
    }

    void DecodeFlux()
    {
        if(!_fluxAvailable || IsDecoding) return;

        IsDecoding     = true;
        ProvenanceText = GUISectorViewer.Note_Decoding_flux;

        int generation = ++_generation;

        RecoveryOptions options = new()
        {
            Voting = Voting,
            Splice = Splice,
            Repair = Repair
        };

        Task.Run(() =>
        {
            try
            {
                return SectorViewFlux.Decode(_image, _head, _track, _subTrack, options);
            }
            catch(Exception)
            {
                return null;
            }
        }).ContinueWith(task =>
        {
            Dispatcher.UIThread.Post(() => DecodingDone(generation, task.Result));
        });
    }

    void DecodingDone(int generation, SectorViewDecoding decoding)
    {
        if(generation != _generation) return;

        IsDecoding = false;

        // An image with flux and no sectors: the layout and the data are what decoding the flux gives
        if(!HasLayout && decoding?.Floppy is { } floppy)
        {
            _decoded      = floppy;
            _trackData    = floppy.Data;
            _trackSectors = floppy.Sectors;
            HasLayout     = true;
            _track0       = SectorViewBuilder.Build(floppy.Info, floppy.Sectors);
        }
        else
        {
            // The rows are rebuilt from the layout, so a previous decoding's refinements do not stay
            _track0 = SectorViewBuilder.Build(_track0.Info, _decoded?.Sectors ?? LayoutSectors());
        }

        if(decoding is null)
            ProvenanceText = GUISectorViewer.Note_Flux_not_decoded;
        else
        {
            SectorViewFlux.Apply(_track0, decoding);
            ProvenanceText = string.Format(GUISectorViewer.Note_Flux_decoded_0_revolutions,
                                           decoding.PerRevolution.Count);
        }

        ShowHeader();
        Refill();
    }

    FloppySectorInfo[] LayoutSectors()
    {
        lock(_image)
        {
            if(_image is IFloppyImage floppy &&
               floppy.GetFloppyTrackLayout(_head, _track, _subTrack, out _, out FloppySectorInfo[] sectors) ==
               ErrorNumber.NoError)
                return sectors;
        }

        return [];
    }

    void ShowSelected()
    {
        Reads.Clear();
        HexHighlights = [];
        HexData       = [];
        HexNote       = null;
        ReadsNote     = null;

        if(SelectedRow is null) return;

        SectorViewRow row = SelectedRow.Row;

        HexHeader = string.Format(GUISectorViewer.Header_Data_of_sector_0, SelectedRow.Id);

        byte[] data = [];

        if(_trackData is not null && _trackSectors is not null && row.Slot < _trackSectors.Length)
        {
            FloppySectorInfo info = _trackSectors[row.Slot];

            if(info.Length > 0 && info.Offset + info.Length <= _trackData.Length)
                data = _trackData.AsSpan((int)info.Offset, (int)info.Length).ToArray();
        }

        HexData = data;

        if(data.Length == 0)
            HexNote = GUISectorViewer.Note_Sector_has_no_data;
        else if((row.Sector.Flags & FloppySectorFlags.Weak) != 0)
        {
            HexHighlights = WeakRanges(row.Slot, data.Length);

            if(HexHighlights.Count > 0) HexNote = GUISectorViewer.Note_Weak_bytes_highlighted;
        }

        if(!_track0.ProvenanceKnown)
            ReadsNote = _fluxAvailable ? GUISectorViewer.Note_Decoding_flux : GUISectorViewer.Note_Stored_sectors_only;
        else if(!row.ProvenanceKnown)
            ReadsNote = GUISectorViewer.Note_Sector_not_in_flux;

        foreach(SectorRevolutionRead read in row.Reads)
        {
            Reads.Add(new SectorViewerReadModel
            {
                Revolution = (read.Index + 1).ToString(CultureInfo.CurrentCulture),
                Capture    = $"{read.Capture}.{read.CaptureRevolution + 1}",
                Read       = read.Read switch
                             {
                                 SectorViewRead.Ok       => GUISectorViewer.Read_OK,
                                 SectorViewRead.CrcError => GUISectorViewer.Read_CRC_error,
                                 SectorViewRead.NotSeen  => GUISectorViewer.Read_Not_seen,
                                 _                       => GUISectorViewer.Read_Unknown
                             },
                Decoder = read.Tier == '\0' ? string.Empty : DecoderName(read.Tier),
                Kept    = read.Kept ? GUISectorViewer.Value_Yes : string.Empty
            });
        }
    }

    List<ColorRange> WeakRanges(int slot, int length)
    {
        List<ColorRange> ranges = [];

        byte[]      mask = null;
        ErrorNumber errno;

        if(_decoded is not null)
        {
            _decoded.WeakMasks.TryGetValue((uint)slot, out mask);
            errno = ErrorNumber.NoError;
        }
        else
        {
            lock(_image)
            {
                errno = _image is IFloppyImage floppy
                            ? floppy.ReadFloppySectorTag(_head, _track, _subTrack, (uint)slot,
                                                         SectorTagType.FloppyWeakMask, out mask)
                            : ErrorNumber.NotSupported;

                if(errno != ErrorNumber.NoError) mask = null;
            }
        }

        if(mask is null) return ranges;

        int start = -1;

        // One bit per bit of data, most significant first: a byte is weak if any of its bits is
        for(int i = 0; i <= length; i++)
        {
            bool weak = i < length && i < mask.Length && mask[i] != 0;

            if(weak && start < 0) start = i;

            if(weak || start < 0) continue;

            ranges.Add(new ColorRange
            {
                Start = start,
                End   = i - 1,
                Color = Brushes.DeepPink
            });

            start = -1;
        }

        return ranges;
    }

    static string DecoderName(char tier)
    {
        return tier switch
               {
                   'A' => GUISectorViewer.Decoder_A,
                   'B' => GUISectorViewer.Decoder_B,
                   'E' => GUISectorViewer.Decoder_E,
                   _   => tier.ToString()
               };
    }

    static SectorViewerRowModel Model(SectorViewRow row)
    {
        FloppySectorInfo sector = row.Sector;

        string status = row.Status switch
                        {
                            SectorViewStatus.Good        => GUISectorViewer.Status_Good,
                            SectorViewStatus.Voted       => GUISectorViewer.Status_Voted,
                            SectorViewStatus.Spliced     => GUISectorViewer.Status_Spliced,
                            SectorViewStatus.Repaired    => GUISectorViewer.Status_Repaired,
                            SectorViewStatus.Weak        => GUISectorViewer.Status_Weak,
                            SectorViewStatus.Bad         => GUISectorViewer.Status_Bad,
                            SectorViewStatus.NotFound    => GUISectorViewer.Status_Not_found,
                            _                            => GUISectorViewer.Status_Written_over
                        };

        if(row.Status is SectorViewStatus.Voted or SectorViewStatus.Spliced or SectorViewStatus.Repaired)
            status = string.Format(GUISectorViewer.Status_0_risk_1,
                                   status,
                                   row.Risk.ToString("0.0e+0", CultureInfo.CurrentCulture));

        string source = !row.ProvenanceKnown
                            ? GUISectorViewer.Source_Unknown
                            : row.Revolution == -1
                                ? row.Tier == '\0'
                                      ? GUISectorViewer.Source_Several_revolutions
                                      : string.Format(GUISectorViewer.Source_Several_revolutions_decoder_0,
                                                      DecoderName(row.Tier))
                                : row.Revolution < 0
                                    ? GUISectorViewer.Source_Unknown
                                    : row.Tier == '\0'
                                        ? string.Format(GUISectorViewer.Source_Revolution_0, row.Revolution + 1)
                                        : string.Format(GUISectorViewer.Source_Revolution_0_decoder_1,
                                                        row.Revolution + 1, DecoderName(row.Tier));

        return new SectorViewerRowModel
        {
            Row = row,
            Slot = (row.Slot + 1).ToString(CultureInfo.CurrentCulture),
            Id = $"{sector.IdCylinder}/{sector.IdHead}/{sector.IdSector}/{sector.IdSizeCode}",
            Status = status,
            StatusBrush = new SolidColorBrush(row.Status switch
                                              {
                                                  SectorViewStatus.Good => Color.Parse("#3FBF7F"),
                                                  SectorViewStatus.Voted or SectorViewStatus.Spliced or
                                                      SectorViewStatus.Repaired => Color.Parse("#C77DDB"),
                                                  SectorViewStatus.Weak      => Color.Parse("#FF3D9A"),
                                                  SectorViewStatus.Bad       => Color.Parse("#D7263D"),
                                                  SectorViewStatus.WrittenOver => Color.Parse("#8A4FBF"),
                                                  _                          => Color.Parse("#8A8A8A")
                                              }),
            Flags = Flags(row),
            Address = sector.AddressKind switch
                      {
                          FloppyAddressKind.User     => GUISectorViewer.Address_User,
                          FloppyAddressKind.Overflow => GUISectorViewer.Address_Overflow,
                          FloppyAddressKind.Negative => GUISectorViewer.Address_Negative,
                          _                          => GUISectorViewer.Address_None
                      },
            Crc = row.IdCrcError && row.DataCrcError ? GUISectorViewer.Crc_ID_and_data_error
                  : row.IdCrcError                   ? GUISectorViewer.Crc_ID_error
                  : row.DataCrcError                 ? GUISectorViewer.Crc_Data_error
                                                     : GUISectorViewer.Crc_OK,
            BitOffset = sector.BitOffset.ToString(CultureInfo.CurrentCulture),
            Length    = sector.Length.ToString(CultureInfo.CurrentCulture),
            Source    = source
        };
    }

    static string Flags(SectorViewRow row)
    {
        FloppySectorFlags flags = row.Sector.Flags;
        List<string>      names = [];

        if((flags & FloppySectorFlags.DeletedMark) != 0) names.Add(GUISectorViewer.Flag_Deleted_mark);
        if((flags & FloppySectorFlags.NoDataField) != 0) names.Add(GUISectorViewer.Flag_No_data_field);
        if((flags & FloppySectorFlags.NoIdField) != 0) names.Add(GUISectorViewer.Flag_No_ID_field);
        if((flags & FloppySectorFlags.Weak) != 0) names.Add(GUISectorViewer.Flag_Weak);
        if((flags & FloppySectorFlags.IdMismatch) != 0) names.Add(GUISectorViewer.Flag_ID_mismatch);
        if((flags & FloppySectorFlags.NoSizeCode) != 0) names.Add(GUISectorViewer.Flag_No_size_code);
        if((flags & FloppySectorFlags.DataWrapsIndex) != 0) names.Add(GUISectorViewer.Flag_Data_wraps_index);
        if(row.Occurrence > 0) names.Add(string.Format(GUISectorViewer.Flag_Twin_0, row.Occurrence));

        return string.Join(", ", names);
    }
}