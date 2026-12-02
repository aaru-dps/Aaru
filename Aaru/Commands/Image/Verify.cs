// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Verify.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Commands.
//
// --[ Description ] ----------------------------------------------------------
//
//     Implements the 'verify' command.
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

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Core;
using Aaru.Core.Graphics;
using Aaru.Decoders.CD;
using Aaru.Localization;
using Aaru.Logging;
using Humanizer;
using Spectre.Console;
using Spectre.Console.Cli;

namespace Aaru.Commands.Image;

sealed class VerifyCommand : Command<VerifyCommand.Settings>
{
    const string MODULE_NAME     = "Verify command";
    const int    RAW_SECTOR_SIZE = 2352;

    protected override int Execute(CommandContext context, Settings settings, CancellationToken cancellationToken)
    {
        MainClass.PrintCopyright();

        Statistics.AddCommand("verify");

        AaruLogging.Debug(MODULE_NAME, "--debug={0}",          settings.Debug);
        AaruLogging.Debug(MODULE_NAME, "--input={0}",          Markup.Escape(settings.ImagePath ?? ""));
        AaruLogging.Debug(MODULE_NAME, "--verbose={0}",        settings.Verbose);
        AaruLogging.Debug(MODULE_NAME, "--verify-disc={0}",    settings.VerifyDisc);
        AaruLogging.Debug(MODULE_NAME, "--verify-sectors={0}", settings.VerifySectors);
        AaruLogging.Debug(MODULE_NAME, "--create-graph={0}",   settings.CreateGraph);
        AaruLogging.Debug(MODULE_NAME, "--dimensions={0}",     settings.Dimensions);
        AaruLogging.Debug(MODULE_NAME, " --data-only={0}",     settings.DataOnly);

        IFilter inputFilter = null;

        Core.Spectre.ProgressSingleSpinner(ctx =>
        {
            ctx.AddTask(UI.Identifying_file_filter).IsIndeterminate();
            inputFilter = PluginRegister.Singleton.GetFilter(settings.ImagePath);
        });

        if(inputFilter == null)
        {
            AaruLogging.Error(UI.Cannot_open_specified_file);

            return (int)ErrorNumber.CannotOpenFile;
        }

        IBaseImage inputFormat = null;

        Core.Spectre.ProgressSingleSpinner(ctx =>
        {
            ctx.AddTask(UI.Identifying_image_format).IsIndeterminate();
            inputFormat = ImageFormat.Detect(inputFilter);
        });

        if(inputFormat == null)
        {
            AaruLogging.Error(UI.Unable_to_recognize_image_format_not_verifying);

            return (int)ErrorNumber.FormatNotFound;
        }

        ErrorNumber opened = ErrorNumber.NoData;

        Core.Spectre.ProgressSingleSpinner(ctx =>
        {
            ctx.AddTask(UI.Invoke_Opening_image_file).IsIndeterminate();
            opened = inputFormat.Open(inputFilter);
        });

        if(opened != ErrorNumber.NoError)
        {
            AaruLogging.WriteLine(UI.Unable_to_open_image_format);
            AaruLogging.WriteLine(Localization.Core.Error_0, opened);

            return (int)opened;
        }

        Statistics.AddMediaFormat(inputFormat.Format);
        Statistics.AddMedia(inputFormat.Info.MediaType, false);
        Statistics.AddFilter(inputFilter.Name);

        bool? correctImage   = null;
        bool? correctSectors = null;

        var verifiableImage        = inputFormat as IVerifiableImage;
        var verifiableSectorsImage = inputFormat as IVerifiableSectorsImage;

        if(verifiableImage is null && verifiableSectorsImage is null)
        {
            AaruLogging.Error(UI.The_specified_image_does_not_support_any_kind_of_verification);

            return (int)ErrorNumber.NotVerifiable;
        }

        var chkWatch = new Stopwatch();

        if(settings.VerifyDisc && verifiableImage != null)
        {
            bool? discCheckStatus = null;

            Core.Spectre.ProgressSingleSpinner(ctx =>
            {
                ctx.AddTask(UI.Verifying_image_checksums).IsIndeterminate();

                chkWatch.Start();
                discCheckStatus = verifiableImage.VerifyMediaImage();
                chkWatch.Stop();
            });

            switch(discCheckStatus)
            {
                case true:
                    AaruLogging.WriteLine(UI.Disc_image_checksums_are_correct);

                    break;
                case false:
                    AaruLogging.WriteLine(UI.Disc_image_checksums_are_incorrect);

                    break;
                case null:
                    AaruLogging.WriteLine(UI.Disc_image_does_not_contain_checksums);

                    break;
            }

            correctImage = discCheckStatus;

            AaruLogging.Verbose(UI.Checking_disc_image_checksums_took_0,
                                chkWatch.Elapsed.Humanize(minUnit: TimeUnit.Second));
        }

        if(!settings.VerifySectors)
        {
            return correctImage switch
                   {
                       null  => (int)ErrorNumber.NotVerifiable,
                       false => (int)ErrorNumber.BadImageSectorsNotVerified,
                       true  => (int)ErrorNumber.CorrectImageSectorsNotVerified
                   };
        }

        var         stopwatch   = new Stopwatch();
        List<ulong> failingLbas = [];
        List<ulong> unknownLbas = [];
        IMediaGraph mediaGraph  = null;

        List<SectorModeRange>         sectorModeRanges = [];
        Dictionary<SectorMode, ulong> sectorModeCounts = [];

        if(verifiableSectorsImage is IOpticalMediaImage { Tracks: not null } opticalMediaImage)
        {
            Spiral.DiscParameters spiralParameters = null;

            if(settings.CreateGraph)
                spiralParameters = Spiral.DiscParametersFromMediaType(opticalMediaImage.Info.MediaType);

            if(spiralParameters is not null)
            {
                mediaGraph = new Spiral(settings.Dimensions,
                                        settings.Dimensions,
                                        spiralParameters,
                                        opticalMediaImage.Info.Sectors);
            }
            else if(settings.CreateGraph)
                mediaGraph = new BlockMap(settings.Dimensions, settings.Dimensions, opticalMediaImage.Info.Sectors);

            List<Track> inputTracks      = opticalMediaImage.Tracks;
            ulong       currentSectorAll = 0;

            stopwatch.Start();

            AnsiConsole.Progress()
                       .AutoClear(true)
                       .HideCompleted(true)
                       .Columns(new TaskDescriptionColumn(), new ProgressBarColumn(), new PercentageColumn())
                       .Start(ctx =>
                        {
                            ProgressTask discTask = ctx.AddTask(UI.Checking_tracks);
                            discTask.MaxValue = inputTracks.Count;

                            foreach(Track currentTrack in inputTracks)
                            {
                                if(settings.DataOnly && currentTrack.Type == TrackType.Audio) continue;

                                discTask.Description =
                                    string.Format(UI.Checking_track_0_of_1, discTask.Value + 1, inputTracks.Count);

                                ulong remainingSectors = currentTrack.EndSector - currentTrack.StartSector + 1;

                                ulong currentSector = 0;

                                ProgressTask trackTask = ctx.AddTask(UI.Checking_sector);
                                trackTask.MaxValue = remainingSectors;

                                while(remainingSectors > 0)
                                {
                                    trackTask.Description = string.Format(UI.Checking_sector_0_of_1_on_track_2,
                                                                          currentSectorAll,
                                                                          inputFormat.Info.Sectors,
                                                                          currentTrack.Sequence);

                                    List<ulong> tempFailingLbas;
                                    List<ulong> tempUnknownLbas;

                                    if(remainingSectors < 512)
                                    {
                                        opticalMediaImage.VerifySectors(currentSector,
                                                                        (uint)remainingSectors,
                                                                        currentTrack.Sequence,
                                                                        out tempFailingLbas,
                                                                        out tempUnknownLbas);
                                    }
                                    else
                                    {
                                        opticalMediaImage.VerifySectors(currentSector,
                                                                        512,
                                                                        currentTrack.Sequence,
                                                                        out tempFailingLbas,
                                                                        out tempUnknownLbas);
                                    }

                                    if(settings.Verbose)
                                    {
                                        CollectSectorModes(opticalMediaImage,
                                                           currentTrack,
                                                           currentSector,
                                                           remainingSectors < 512 ? (uint)remainingSectors : 512,
                                                           sectorModeRanges,
                                                           sectorModeCounts);
                                    }

                                    if(mediaGraph != null)
                                    {
                                        List<ulong> tempCorrectLbas = [];

                                        for(ulong l = 0; l < (remainingSectors < 512 ? remainingSectors : 512); l++)
                                            tempCorrectLbas.Add(currentSector + l);

                                        foreach(ulong f in tempFailingLbas) tempCorrectLbas.Remove(f);

                                        foreach(ulong u in tempUnknownLbas)
                                        {
                                            tempCorrectLbas.Remove(u);
                                            mediaGraph.PaintSectorUnknown(currentTrack.StartSector + u);
                                        }

                                        foreach(ulong lba in tempCorrectLbas)
                                            mediaGraph.PaintSectorGood(currentTrack.StartSector + lba);

                                        foreach(ulong f in tempFailingLbas)
                                            mediaGraph.PaintSectorBad(currentTrack.StartSector + f);
                                    }

                                    failingLbas.AddRange(tempFailingLbas.Select(f => currentTrack.StartSector + f));

                                    unknownLbas.AddRange(tempUnknownLbas.Select(u => currentTrack.StartSector + u));

                                    if(remainingSectors < 512)
                                    {
                                        currentSector    += remainingSectors;
                                        currentSectorAll += remainingSectors;
                                        trackTask.Value  += remainingSectors;
                                        remainingSectors =  0;
                                    }
                                    else
                                    {
                                        currentSector    += 512;
                                        currentSectorAll += 512;
                                        trackTask.Value  += 512;
                                        remainingSectors -= 512;
                                    }
                                }

                                trackTask.StopTask();
                                discTask.Increment(1);
                            }

                            stopwatch.Stop();
                        });
        }
        else if(verifiableSectorsImage != null)
        {
            ulong remainingSectors = inputFormat.Info.Sectors;
            ulong currentSector    = 0;

            AnsiConsole.Progress()
                       .AutoClear(true)
                       .HideCompleted(true)
                       .Columns(new TaskDescriptionColumn(), new ProgressBarColumn(), new PercentageColumn())
                       .Start(ctx =>
                        {
                            ProgressTask diskTask = ctx.AddTask(UI.Checking_sectors);
                            diskTask.MaxValue = inputFormat.Info.Sectors;

                            stopwatch.Restart();

                            while(remainingSectors > 0)
                            {
                                diskTask.Description =
                                    string.Format(UI.Checking_sector_0_of_1, currentSector, inputFormat.Info.Sectors);

                                List<ulong> tempFailingLbas;
                                List<ulong> tempUnknownLbas;

                                if(remainingSectors < 512)
                                {
                                    verifiableSectorsImage.VerifySectors(currentSector,
                                                                         (uint)remainingSectors,
                                                                         out tempFailingLbas,
                                                                         out tempUnknownLbas);
                                }
                                else
                                {
                                    verifiableSectorsImage.VerifySectors(currentSector,
                                                                         512,
                                                                         out tempFailingLbas,
                                                                         out tempUnknownLbas);
                                }

                                failingLbas.AddRange(tempFailingLbas);

                                unknownLbas.AddRange(tempUnknownLbas);

                                if(mediaGraph != null)
                                {
                                    List<ulong> tempCorrectLbas = [];

                                    for(ulong l = 0; l < (remainingSectors < 512 ? remainingSectors : 512); l++)
                                        tempCorrectLbas.Add(currentSector + l);

                                    foreach(ulong f in tempFailingLbas) tempCorrectLbas.Remove(f);

                                    foreach(ulong u in tempUnknownLbas) tempCorrectLbas.Remove(u);

                                    mediaGraph.PaintSectorsUnknown(tempUnknownLbas);
                                    mediaGraph.PaintSectorsGood(tempCorrectLbas);
                                    mediaGraph.PaintSectorsBad(tempFailingLbas);
                                }

                                if(remainingSectors < 512)
                                {
                                    currentSector    += remainingSectors;
                                    diskTask.Value   += remainingSectors;
                                    remainingSectors =  0;
                                }
                                else
                                {
                                    currentSector    += 512;
                                    diskTask.Value   += 512;
                                    remainingSectors -= 512;
                                }
                            }

                            stopwatch.Stop();
                        });
        }

        if(unknownLbas.Count > 0)
            AaruLogging.WriteLine(UI.There_is_at_least_one_sector_that_does_not_contain_a_checksum);

        if(failingLbas.Count > 0)
            AaruLogging.WriteLine(UI.There_is_at_least_one_sector_with_incorrect_checksum_or_errors);

        if(unknownLbas.Count == 0 && failingLbas.Count == 0) AaruLogging.WriteLine(UI.All_sector_checksums_are_correct);

        AaruLogging.Verbose(UI.Checking_sector_checksums_took_0, stopwatch.Elapsed.Humanize(minUnit: TimeUnit.Second));

        if(settings.Verbose)
        {
            sectorModeRanges.Sort(static (a, b) => a.Start.CompareTo(b.Start));

            AaruLogging.Verbose($"[red]{UI.LBAs_with_error}[/]");

            if(failingLbas.Count == (int)inputFormat.Info.Sectors)
                AaruLogging.Verbose($"\t[red]{UI.all_sectors}[/]");
            else
                foreach(ulong t in failingLbas)
                    AaruLogging.Verbose(FormatLbaWithMode(t, sectorModeRanges));

            AaruLogging.WriteLine($"[yellow3_1]{UI.LBAs_without_checksum}[/]");

            if(unknownLbas.Count == (int)inputFormat.Info.Sectors)
                AaruLogging.Verbose($"\t[yellow3_1]{UI.all_sectors}[/]");
            else
                foreach(ulong t in unknownLbas)
                    AaruLogging.Verbose(FormatLbaWithMode(t, sectorModeRanges));

            if(sectorModeRanges.Count > 0)
            {
                uint? lastTrack = null;

                foreach(SectorModeRange range in sectorModeRanges)
                {
                    if(lastTrack != range.Track)
                    {
                        AaruLogging.Verbose(UI.Track_0_sector_modes, range.Track);
                        lastTrack = range.Track;
                    }

                    AaruLogging.Verbose("\t{0}-{1}\t{2}", range.Start, range.End, GetSectorModeName(range.Mode));
                }

                var modesTable = new Table();
                modesTable.Title(UI.Title_Sector_modes);
                modesTable.HideHeaders();
                modesTable.AddColumn(new TableColumn("").RightAligned());
                modesTable.AddColumn(new TableColumn("").RightAligned());
                modesTable.Border(TableBorder.Rounded);
                modesTable.BorderColor(Color.Yellow);

                foreach(KeyValuePair<SectorMode, ulong> count in sectorModeCounts.OrderBy(static c => c.Key))
                {
                    modesTable.AddRow(GetSectorModeName(count.Key), $"[lime]{count.Value}[/]");

                    AaruLogging.Information($"{GetSectorModeName(count.Key)}: {count.Value}");
                }

                AnsiConsole.Write(modesTable);
            }
        }

        var table = new Table();
        table.HideHeaders();
        table.AddColumn(new TableColumn("").RightAligned());
        table.AddColumn(new TableColumn("").RightAligned());
        table.Border(TableBorder.Rounded);
        table.BorderColor(Color.Yellow);


        table.AddRow(UI.Total_sectors,              $"[lime]{inputFormat.Info.Sectors}[/]");
        table.AddRow(UI.Total_errors,               $"[lime]{failingLbas.Count}[/]");
        table.AddRow(UI.Total_unknowns,             $"[lime]{unknownLbas.Count}[/]");
        table.AddRow(UI.Total_errors_plus_unknowns, $"[lime]{failingLbas.Count + unknownLbas.Count}[/]");

        AnsiConsole.Write(table);

        AaruLogging.Information($"{UI.Total_sectors}: {inputFormat.Info.Sectors}");
        AaruLogging.Information($"{UI.Total_errors}: {failingLbas.Count}");
        AaruLogging.Information($"{UI.Total_unknowns}: {unknownLbas.Count}");
        AaruLogging.Information($"{UI.Total_errors_plus_unknowns}: {failingLbas.Count + unknownLbas.Count}");

        mediaGraph?.WriteTo($"{Path.GetFileNameWithoutExtension(inputFilter.Filename)}.verify.png");

        if(failingLbas.Count > 0)
            correctSectors                                                          = false;
        else if((ulong)unknownLbas.Count < inputFormat.Info.Sectors) correctSectors = true;

        return correctImage switch
               {
                   null when correctSectors is null   => (int)ErrorNumber.NotVerifiable,
                   null when correctSectors == false  => (int)ErrorNumber.BadSectorsImageNotVerified,
                   null                               => (int)ErrorNumber.CorrectSectorsImageNotVerified,
                   false when correctSectors is null  => (int)ErrorNumber.BadImageSectorsNotVerified,
                   false when correctSectors == false => (int)ErrorNumber.BadImageBadSectors,
                   false                              => (int)ErrorNumber.CorrectSectorsBadImage,
                   true when correctSectors is null   => (int)ErrorNumber.CorrectImageSectorsNotVerified,
                   true when correctSectors == false  => (int)ErrorNumber.CorrectImageBadSectors,
                   true                               => (int)ErrorNumber.NoError
               };
    }

    /// <summary>Reads the raw sectors of a chunk and records their CD mode and form</summary>
    static void CollectSectorModes(IOpticalMediaImage    image,  Track track, ulong trackSector, uint length,
                                   List<SectorModeRange> ranges, Dictionary<SectorMode, ulong> counts)
    {
        if(track.Type == TrackType.Audio)
        {
            for(uint i = 0; i < length; i++)
                AddSectorMode(ranges, counts, track.Sequence, track.StartSector + trackSector + i, SectorMode.Audio);

            return;
        }

        ErrorNumber errno = image.ReadSectorsLong(trackSector, length, track.Sequence, out byte[] buffer, out _);

        bool rawCd = errno == ErrorNumber.NoError && buffer?.Length == length * RAW_SECTOR_SIZE;

        for(uint i = 0; i < length; i++)
        {
            SectorMode mode = rawCd ? GetSectorMode(buffer, (int)(i * RAW_SECTOR_SIZE)) : SectorMode.Unknown;

            AddSectorMode(ranges, counts, track.Sequence, track.StartSector + trackSector + i, mode);
        }
    }

    /// <summary>Adds a sector to the mode counts, extending the last range when contiguous</summary>
    static void AddSectorMode(List<SectorModeRange> ranges, Dictionary<SectorMode, ulong> counts, uint track, ulong lba,
                              SectorMode            mode)
    {
        counts[mode] = counts.GetValueOrDefault(mode) + 1;

        if(ranges.Count > 0)
        {
            SectorModeRange last = ranges[^1];

            if(last.Track == track && last.Mode == mode && last.End + 1 == lba)
            {
                last.End   = lba;
                ranges[^1] = last;

                return;
            }
        }

        ranges.Add(new SectorModeRange
        {
            Track = track,
            Start = lba,
            End   = lba,
            Mode  = mode
        });
    }

    /// <summary>Gets the mode and form of a raw 2352-byte CD sector from its header and subheader</summary>
    static SectorMode GetSectorMode(byte[] buffer, int offset)
    {
        if(!buffer.AsSpan(offset, Sector.SyncMark.Length).SequenceEqual(Sector.SyncMark)) return SectorMode.Unknown;

        switch(buffer[offset + 0x0F] & 0x03)
        {
            case 0:
                return SectorMode.Mode0;
            case 1:
                return SectorMode.Mode1;
            case 2:
                if(!buffer.AsSpan(offset + 0x10, 4).SequenceEqual(buffer.AsSpan(offset + 0x14, 4)))
                    return SectorMode.Mode2Formless;

                return (buffer[offset + 0x12] & 0x20) == 0x20 ? SectorMode.Mode2Form2 : SectorMode.Mode2Form1;
            default:
                return SectorMode.Unknown;
        }
    }

    static string GetSectorModeName(SectorMode mode) => mode switch
                                                        {
                                                            SectorMode.Audio         => UI.Sector_mode_Audio,
                                                            SectorMode.Mode0         => UI.Sector_mode_Mode_0,
                                                            SectorMode.Mode1         => UI.Sector_mode_Mode_1,
                                                            SectorMode.Mode2Formless => UI.Sector_mode_Mode_2_formless,
                                                            SectorMode.Mode2Form1    => UI.Sector_mode_Mode_2_Form_1,
                                                            SectorMode.Mode2Form2    => UI.Sector_mode_Mode_2_Form_2,
                                                            _                        => UI.Sector_mode_Unknown
                                                        };

    /// <summary>Formats an LBA for the verbose lists, adding its mode and form when known</summary>
    static string FormatLbaWithMode(ulong lba, List<SectorModeRange> ranges)
    {
        int lo = 0;
        int hi = ranges.Count - 1;

        while(lo <= hi)
        {
            int             mid   = lo + (hi - lo) / 2;
            SectorModeRange range = ranges[mid];

            if(lba < range.Start)
                hi = mid - 1;
            else if(lba > range.End)
                lo = mid + 1;
            else
                return $"\t{lba} ({GetSectorModeName(range.Mode)})";
        }

        return $"\t{lba}";
    }

#region Nested type: SectorMode

    enum SectorMode
    {
        Audio,
        Mode0,
        Mode1,
        Mode2Formless,
        Mode2Form1,
        Mode2Form2,
        Unknown
    }

#endregion

#region Nested type: SectorModeRange

    struct SectorModeRange
    {
        public uint       Track;
        public ulong      Start;
        public ulong      End;
        public SectorMode Mode;
    }

#endregion

#region Nested type: Settings

    public class Settings : ImageFamily
    {
        [LocalizedDescription(nameof(UI.Verify_media_image_if_supported))]
        [DefaultValue(true)]
        [CommandOption("-w|--verify-disc")]
        public bool VerifyDisc { get; init; }
        [LocalizedDescription(nameof(UI.Verify_all_sectors_if_supported))]
        [DefaultValue(true)]
        [CommandOption("-s|--verify-sectors")]
        public bool VerifySectors { get; init; }
        [LocalizedDescription(nameof(UI.Create_graph_of_verified_disc))]
        [DefaultValue(true)]
        [CommandOption("-g|--create-graph")]
        public bool CreateGraph { get; init; }
        [LocalizedDescription(nameof(UI.Verify_dimensions_paramater_help))]
        [DefaultValue(1080)]
        [CommandOption("-d|--dimensions")]
        public int Dimensions { get; init; }
        [LocalizedDescription(nameof(UI.Verify_only_data_help))]
        [DefaultValue(true)]
        [CommandOption("-t|--data-only")]
        public bool DataOnly { get; init; }
        [LocalizedDescription(nameof(UI.Media_image_path))]
        [CommandArgument(0, "<image-path>")]
        public string ImagePath { get; init; }
    }

#endregion
}