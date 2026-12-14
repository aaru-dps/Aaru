using System.Collections.Generic;
using System.Linq;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Localization;

namespace Aaru.Core.Image;

public partial class Convert
{
    /// <summary>
    ///     If the conversion copies the physical layout of a floppy: both images are floppy images and the input one
    ///     has tracks
    /// </summary>
    bool ConvertsFloppyLayout =>
        _inputImage is IFloppyImage { FloppyTracks.Count: > 0 } && _outputImage is IWritableFloppyImage;

    /// <summary>
    ///     Copies the physical layout of a floppy: its address mappings, skew and piece tables, then every track whole,
    ///     with its sectors in physical order, their IDs and flags, and their tags. Twins, sectors outside the geometry
    ///     and sectors with no data field are in the tracks, so they need no other pass.
    /// </summary>
    /// <param name="input">Input floppy image</param>
    /// <param name="output">Output floppy image</param>
    /// <param name="useLong">Copy long sectors (data and tags inline)</param>
    /// <returns>Error status</returns>
    ErrorNumber ConvertFloppy(IFloppyImage input, IWritableFloppyImage output, bool useLong)
    {
        UpdateStatus?.Invoke(UI.Setting_floppy_address_mappings);

        // Tables before the mappings that name them, mappings before any track
        foreach(KeyValuePair<byte, ushort[]> table in input.FloppySkewTables.OrderBy(static t => t.Key))
        {
            if(output.SetFloppySkewTable(table.Key, table.Value)) continue;

            StoppingErrorMessage?.Invoke(string.Format(UI.Error_0_setting_floppy_skew_table_1_not_continuing,
                                                       output.ErrorMessage,
                                                       table.Key));

            return ErrorNumber.WriteError;
        }

        foreach(KeyValuePair<byte, FloppyPiece[]> table in input.FloppyPieceTables.OrderBy(static t => t.Key))
        {
            if(output.SetFloppyPieceTable(table.Key, table.Value)) continue;

            StoppingErrorMessage?.Invoke(string.Format(UI.Error_0_setting_floppy_piece_table_1_not_continuing,
                                                       output.ErrorMessage,
                                                       table.Key));

            return ErrorNumber.WriteError;
        }

        if(input.FloppyMappings.Count > 0 && !output.SetFloppyMappings(input.FloppyMappings.ToArray()))
        {
            StoppingErrorMessage?.Invoke(string.Format(UI.Error_0_setting_floppy_address_mappings_not_continuing,
                                                       output.ErrorMessage));

            return ErrorNumber.WriteError;
        }

        // Tags inline in the long sectors are copied with them
        SectorTagType[] tags = useLong
                                   ? _inputImage.Info.ReadableSectorTags
                                                .Where(static t => t is not (SectorTagType.AppleSonyTag
                                                                             or SectorTagType.AppleProfileTag
                                                                             or SectorTagType.AppleWidgetTag
                                                                             or SectorTagType.PriamDataTowerTag))
                                                .Where(t => _outputImage.SupportedSectorTags.Contains(t))
                                                .ToArray()
                                   : [];

        IReadOnlyList<FloppyTrackInfo> tracks = input.FloppyTracks;

        InitProgress?.Invoke();

        for(var i = 0; i < tracks.Count; i++)
        {
            if(_aborted) break;

            FloppyTrackInfo track = tracks[i];

            UpdateProgress?.Invoke(string.Format(UI.Converting_track_0_of_head_1, track.Track, track.Head),
                                   i + 1,
                                   tracks.Count);

            ErrorNumber errno = useLong
                                    ? input.ReadFloppyTrackLong(track.Head,
                                                                track.Track,
                                                                track.SubTrack,
                                                                out byte[] data,
                                                                out FloppySectorInfo[] sectors)
                                    : input.ReadFloppyTrack(track.Head,
                                                            track.Track,
                                                            track.SubTrack,
                                                            out data,
                                                            out sectors);

            if(errno != ErrorNumber.NoError)
            {
                if(!_force)
                {
                    StoppingErrorMessage?.Invoke(string.Format(UI.Error_0_reading_track_1_of_head_2_not_continuing,
                                                               errno,
                                                               track.Track,
                                                               track.Head));

                    return errno;
                }

                ErrorMessage?.Invoke(string.Format(UI.Error_0_reading_track_1_of_head_2_continuing,
                                                   errno,
                                                   track.Track,
                                                   track.Head));

                continue;
            }

            bool written = useLong
                               ? output.WriteFloppyTrackLong(track, sectors, data)
                               : output.WriteFloppyTrack(track, sectors, data);

            if(!written)
            {
                StoppingErrorMessage?.Invoke(string.Format(UI.Error_0_writing_track_1_of_head_2_not_continuing,
                                                           output.ErrorMessage,
                                                           track.Track,
                                                           track.Head));

                return ErrorNumber.WriteError;
            }

            for(uint slot = 0; slot < sectors.Length; slot++)
            {
                foreach(SectorTagType tag in tags)
                {
                    if(input.ReadFloppySectorTag(track.Head, track.Track, track.SubTrack, slot, tag, out byte[] value) !=
                       ErrorNumber.NoError ||
                       value is not { Length: > 0 })
                        continue;

                    if(output.WriteFloppySectorTag(track.Head, track.Track, track.SubTrack, slot, tag, value)) continue;

                    ErrorMessage?.Invoke(string.Format(UI.Error_0_writing_tag_1_of_sector_2_of_track_3_of_head_4_continuing,
                                                       output.ErrorMessage,
                                                       tag,
                                                       slot,
                                                       track.Track,
                                                       track.Head));
                }
            }
        }

        EndProgress?.Invoke();

        return ErrorNumber.NoError;
    }
}
