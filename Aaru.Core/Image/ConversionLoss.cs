// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : ConversionLoss.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Core algorithms.
//
// --[ Description ] ----------------------------------------------------------
//
//     Finds what information would be lost converting an image to a format.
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

using System.Collections.Generic;
using System.Linq;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Localization;

namespace Aaru.Core.Image;

/// <summary>Kind of information that would be lost converting an image</summary>
public enum ConversionLossKind
{
    /// <summary>The output format does not support the media type</summary>
    MediaType,
    /// <summary>A media tag</summary>
    MediaTag,
    /// <summary>A sector tag</summary>
    SectorTag,
    /// <summary>More than one session</summary>
    Sessions,
    /// <summary>A hidden track before the first track</summary>
    HiddenTracks,
    /// <summary>More than one track</summary>
    MultipleTracks,
    /// <summary>Audio tracks</summary>
    AudioTracks,
    /// <summary>Track indexes</summary>
    Indexes,
    /// <summary>Track pregaps</summary>
    Pregaps,
    /// <summary>Sectors before LBA 0</summary>
    NegativeSectors,
    /// <summary>Sectors after the media reported size</summary>
    OverflowSectors,
    /// <summary>Data Position Measurement</summary>
    Dpm,
    /// <summary>Twin sectors</summary>
    TwinSectors,
    /// <summary>Tape partitions and files</summary>
    Tape,
    /// <summary>Flux captures</summary>
    Flux,
    /// <summary>Aaru Metadata</summary>
    AaruMetadata,
    /// <summary>List of hardware used to dump the media</summary>
    DumpHardware
}

/// <summary>Information that would be lost converting an image</summary>
public readonly struct ConversionLossItem
{
    /// <summary>Kind of information lost</summary>
    public readonly ConversionLossKind Kind;
    /// <summary>Localized description of what is lost</summary>
    public readonly string Description;
    /// <summary>If <c>true</c> the conversion cannot be done even when forced</summary>
    public readonly bool Blocking;

    /// <summary>Creates a new item</summary>
    /// <param name="kind">Kind of information lost</param>
    /// <param name="description">Localized description of what is lost</param>
    /// <param name="blocking">If <c>true</c> the conversion cannot be done even when forced</param>
    public ConversionLossItem(ConversionLossKind kind, string description, bool blocking)
    {
        Kind        = kind;
        Description = description;
        Blocking    = blocking;
    }
}

/// <summary>Finds what information would be lost converting an image to a format</summary>
public static class ConversionLoss
{
    /// <summary>Gets everything that would be lost converting an image to the given format</summary>
    /// <param name="input">Opened input image</param>
    /// <param name="output">Output format, does not need to be opened</param>
    /// <param name="mediaType">Media type that will be written to the output image</param>
    /// <param name="negativeSectors">Negative sectors that will be converted</param>
    /// <param name="overflowSectors">Overflow sectors that will be converted</param>
    /// <param name="hasMetadata">Aaru Metadata will be written, from the input image or given by the user</param>
    /// <param name="hasDumpHardware">Dump hardware will be written, from the input image or given by the user</param>
    /// <returns>Everything that would be lost, empty if nothing</returns>
    public static List<ConversionLossItem> Analyze(IMediaImage input, IBaseWritableImage output, MediaType mediaType,
                                                   uint negativeSectors, uint overflowSectors, bool hasMetadata,
                                                   bool hasDumpHardware)
    {
        List<ConversionLossItem> losses = [];

        if(output.SupportedMediaTypes?.Contains(mediaType) != true)
            losses.Add(new ConversionLossItem(ConversionLossKind.MediaType,
                                              string.Format(UI.Conversion_loss_media_type_0, mediaType),
                                              true));

        List<MediaTagType>  supportedMediaTags  = output.SupportedMediaTags?.ToList()  ?? [];
        List<SectorTagType> supportedSectorTags = output.SupportedSectorTags?.ToList() ?? [];

        losses.AddRange((input.Info.ReadableMediaTags ?? []).Distinct()
                             .Where(t => !supportedMediaTags.Contains(t))
                             .Select(static t => new ConversionLossItem(ConversionLossKind.MediaTag,
                                                                        string.Format(UI.Conversion_loss_media_tag_0,
                                                                            t),
                                                                        false)));

        losses.AddRange((input.Info.ReadableSectorTags ?? []).Distinct()
                             .Where(t => !supportedSectorTags.Contains(t))
                             .Select(static t => new ConversionLossItem(ConversionLossKind.SectorTag,
                                                                        string.Format(UI.Conversion_loss_sector_tag_0,
                                                                            t),
                                                                        false)));

        if(input is ITapeImage { IsTape: true } && output is not IWritableTapeImage)
            losses.Add(new ConversionLossItem(ConversionLossKind.Tape, UI.Conversion_loss_tape, true));

        AnalyzeOptical(input, output, mediaType, losses);

        OpticalImageCapabilities opticalCapabilities =
            (output as IWritableOpticalImage)?.OpticalCapabilities ?? 0;

        if(negativeSectors > 0 && !opticalCapabilities.HasFlag(OpticalImageCapabilities.CanStoreNegativeSectors))
            losses.Add(new ConversionLossItem(ConversionLossKind.NegativeSectors,
                                              string.Format(UI.Conversion_loss_0_negative_sectors, negativeSectors),
                                              false));

        if(overflowSectors > 0 && !opticalCapabilities.HasFlag(OpticalImageCapabilities.CanStoreOverflowSectors))
            losses.Add(new ConversionLossItem(ConversionLossKind.OverflowSectors,
                                              string.Format(UI.Conversion_loss_0_overflow_sectors, overflowSectors),
                                              false));

        if(input is IOpticalMediaImage inputOptical                                            &&
           !opticalCapabilities.HasFlag(OpticalImageCapabilities.CanStoreDpm)                  &&
           inputOptical.ReadDpm(out DataPositionMeasurement _) == ErrorNumber.NoError)
            losses.Add(new ConversionLossItem(ConversionLossKind.Dpm, UI.Conversion_loss_dpm, false));

        if(input is ITwinSectorsImage inputTwins                                         &&
           output is not ITwinSectorsImage                                               &&
           inputTwins.GetTwinSectors(out List<TwinSectorInfo> twins) == ErrorNumber.NoError &&
           twins?.Count > 0)
            losses.Add(new ConversionLossItem(ConversionLossKind.TwinSectors,
                                              string.Format(UI.Conversion_loss_0_twin_sectors, twins.Count),
                                              false));

        if(input is IFluxImage inputFlux                                                     &&
           output is not IWritableFluxImage                                                  &&
           inputFlux.GetAllFluxCaptures(out List<FluxCapture> captures) == ErrorNumber.NoError &&
           captures?.Count > 0)
            losses.Add(new ConversionLossItem(ConversionLossKind.Flux,
                                              string.Format(UI.Conversion_loss_0_flux_captures, captures.Count),
                                              false));

        if(hasMetadata && !output.Capabilities.HasFlag(WritableImageCapabilities.CanStoreAaruMetadata))
            losses.Add(new ConversionLossItem(ConversionLossKind.AaruMetadata, UI.Conversion_loss_metadata, false));

        if(hasDumpHardware && !output.Capabilities.HasFlag(WritableImageCapabilities.CanStoreDumpHardware))
            losses.Add(new ConversionLossItem(ConversionLossKind.DumpHardware,
                                              UI.Conversion_loss_dump_hardware,
                                              false));

        return losses;
    }

    /// <summary>Gets what would be lost from the tracks and sessions of an optical image</summary>
    static void AnalyzeOptical(IMediaImage input, IBaseWritableImage output, MediaType mediaType,
                               List<ConversionLossItem> losses)
    {
        if(input is not IOpticalMediaImage inputOptical || inputOptical.Tracks is null) return;

        List<Track> tracks = inputOptical.Tracks;

        // Formats that are not optical images can only hold the sectors, as a single track
        if(output is not IWritableOpticalImage outputOptical)
        {
            if(tracks.Count > 1)
                losses.Add(new ConversionLossItem(ConversionLossKind.MultipleTracks,
                                                  string.Format(UI.Conversion_loss_0_tracks, tracks.Count),
                                                  false));

            return;
        }

        OpticalImageCapabilities capabilities = outputOptical.OpticalCapabilities;
        bool                     isCd         = Convert.IsCompactDiscMedia(mediaType);

        if(inputOptical.Sessions?.Count > 1 && !capabilities.HasFlag(OpticalImageCapabilities.CanStoreSessions))
            losses.Add(new ConversionLossItem(ConversionLossKind.Sessions,
                                              string.Format(UI.Conversion_loss_0_sessions,
                                                            inputOptical.Sessions.Count),
                                              true));

        if(tracks.Any(static t => t.Sequence == 0) &&
           !capabilities.HasFlag(OpticalImageCapabilities.CanStoreHiddenTracks))
            losses.Add(new ConversionLossItem(ConversionLossKind.HiddenTracks, UI.Conversion_loss_hidden_track, true));

        OpticalImageCapabilities multipleTracks = isCd
                                                      ? OpticalImageCapabilities.CanStoreMultipleTracks
                                                      : OpticalImageCapabilities.CanStoreNotCdTracks;

        // The output format refuses the list of tracks
        if(tracks.Count > 1 && !capabilities.HasFlag(multipleTracks))
            losses.Add(new ConversionLossItem(ConversionLossKind.MultipleTracks,
                                              string.Format(UI.Conversion_loss_0_tracks, tracks.Count),
                                              true));

        int audioTracks = tracks.Count(static t => t.Type == TrackType.Audio);

        if(audioTracks > 0 && !capabilities.HasFlag(OpticalImageCapabilities.CanStoreAudioTracks))
            losses.Add(new ConversionLossItem(ConversionLossKind.AudioTracks,
                                              string.Format(UI.Conversion_loss_0_audio_tracks, audioTracks),
                                              false));

        // Indexes and pregaps survive in the raw subchannel when the output format stores it
        bool keepsSubchannel = input.Info.ReadableSectorTags?.Contains(SectorTagType.CdSectorSubchannel) == true &&
                               capabilities.HasFlag(OpticalImageCapabilities.CanStoreSubchannelRw)                &&
                               output.SupportedSectorTags?.Contains(SectorTagType.CdSectorSubchannel) == true;

        if(keepsSubchannel) return;

        if(tracks.Any(static t => t.Indexes?.Keys.Any(static i => i > 1) == true) &&
           !capabilities.HasFlag(OpticalImageCapabilities.CanStoreIndexes))
            losses.Add(new ConversionLossItem(ConversionLossKind.Indexes, UI.Conversion_loss_indexes, false));

        // The first track pregap of a Compact Disc is always there, so it is not information
        if(tracks.Any(t => t.Pregap > 0 && !(isCd && t.Sequence == 1 && t.Pregap == 150)) &&
           !capabilities.HasFlag(OpticalImageCapabilities.CanStorePregaps))
            losses.Add(new ConversionLossItem(ConversionLossKind.Pregaps, UI.Conversion_loss_pregaps, false));
    }
}