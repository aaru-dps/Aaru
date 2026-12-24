// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Decode.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Commands.
//
// --[ Description ] ----------------------------------------------------------
//
//     Implements the 'decode' command.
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
using System.IO;
using System.Threading;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.Core;
using Aaru.Core.Devices.FloppyBoards;
using Aaru.Flux.Recovery;
using Aaru.Localization;
using Aaru.Logging;
using Spectre.Console;
using Spectre.Console.Cli;
using File = System.IO.File;

namespace Aaru.Commands.Image;

/// <summary>Decodes the flux captures or bitstreams of an image into bitstreams, sectors or both</summary>
sealed class DecodeCommand : Command<DecodeCommand.Settings>
{
    const  string       MODULE_NAME = "Decode command";
    static readonly object _gate = new();
    static ProgressTask    _progressTask;

    protected override int Execute(CommandContext context, Settings settings, CancellationToken cancellationToken)
    {
        MainClass.PrintCopyright();

        Statistics.AddCommand("decode");

        AaruLogging.Debug(MODULE_NAME, "--bitstreams={0}",         settings.Bitstreams);
        AaruLogging.Debug(MODULE_NAME, "--sectors={0}",            settings.Sectors);
        AaruLogging.Debug(MODULE_NAME, "--keep-flux={0}",          settings.KeepFlux);
        AaruLogging.Debug(MODULE_NAME, "--keep-bitstream={0}",     settings.KeepBitstream);
        AaruLogging.Debug(MODULE_NAME, "--format={0}",             Markup.Escape(settings.Format            ?? ""));
        AaruLogging.Debug(MODULE_NAME, "--options={0}",            Markup.Escape(settings.Options           ?? ""));
        AaruLogging.Debug(MODULE_NAME, "--drive-manufacturer={0}", Markup.Escape(settings.DriveManufacturer ?? ""));
        AaruLogging.Debug(MODULE_NAME, "--drive-model={0}",        Markup.Escape(settings.DriveModel        ?? ""));
        AaruLogging.Debug(MODULE_NAME, "--drive-serial={0}",       Markup.Escape(settings.DriveSerialNumber ?? ""));
        AaruLogging.Debug(MODULE_NAME, "--drive-type={0}",         Markup.Escape(settings.DriveType         ?? ""));
        AaruLogging.Debug(MODULE_NAME, "--reconstruct={0}",        settings.Reconstruct);
        AaruLogging.Debug(MODULE_NAME, "--voting={0}",             settings.Voting);
        AaruLogging.Debug(MODULE_NAME, "--splice={0}",             settings.Splice);
        AaruLogging.Debug(MODULE_NAME, "--repair={0}",             settings.Repair);
        AaruLogging.Debug(MODULE_NAME, "--repair-weak-checks={0}", settings.RepairWeakChecks);
        AaruLogging.Debug(MODULE_NAME, "--risk-threshold={0}",     settings.RiskThreshold);
        AaruLogging.Debug(MODULE_NAME, "--input={0}",              Markup.Escape(settings.InputPath  ?? ""));
        AaruLogging.Debug(MODULE_NAME, "--output={0}",             Markup.Escape(settings.OutputPath ?? ""));

        // One layer at least, before anything is opened
        if(!settings.Bitstreams && !settings.Sectors)
        {
            AaruLogging.Error(UI.Decode_choose_bitstreams_sectors_or_both);

            return (int)ErrorNumber.InvalidArgument;
        }

        if(settings.RiskThreshold is <= 0 or >= 1)
        {
            AaruLogging.Error(UI.Risk_threshold_must_be_between_0_and_1);

            return (int)ErrorNumber.InvalidArgument;
        }

        if(!FloppyDriveTypes.TryParse(settings.DriveType, out FloppyDriveType driveType))
        {
            AaruLogging.Error(UI.Drive_type_must_be_an_inch_size_WithMarkup);

            return (int)ErrorNumber.InvalidArgument;
        }

        Dictionary<string, string> parsedOptions = Options.Parse(settings.Options);

        IFilter inputFilter = null;

        Core.Spectre.ProgressSingleSpinner(ctx =>
        {
            ctx.AddTask(UI.Identifying_file_filter).IsIndeterminate();
            inputFilter = PluginRegister.Singleton.GetFilter(settings.InputPath);
        });

        if(inputFilter == null)
        {
            AaruLogging.Error(UI.Cannot_open_specified_file);

            return (int)ErrorNumber.CannotOpenFile;
        }

        if(File.Exists(settings.OutputPath))
        {
            AaruLogging.Error(UI.Output_file_already_exists);

            return (int)ErrorNumber.FileExists;
        }

        IBaseImage inputFormat = null;

        Core.Spectre.ProgressSingleSpinner(ctx =>
        {
            ctx.AddTask(UI.Identifying_image_format).IsIndeterminate();
            inputFormat = ImageFormat.Detect(inputFilter);
        });

        if(inputFormat == null)
        {
            AaruLogging.WriteLine(UI.Input_image_format_not_identified);

            return (int)ErrorNumber.UnrecognizedFormat;
        }

        AaruLogging.WriteLine(UI.Input_image_format_identified_by_0, inputFormat.Name);

        ErrorNumber opened = ErrorNumber.NoData;

        try
        {
            Core.Spectre.ProgressSingleSpinner(ctx =>
            {
                ctx.AddTask(UI.Invoke_Opening_image_file).IsIndeterminate();
                opened = inputFormat.Open(inputFilter);
            });
        }
        catch(Exception ex)
        {
            AaruLogging.Error(UI.Unable_to_open_image_format);
            AaruLogging.Exception(ex, Localization.Core.Error_0, ex.Message);

            return (int)ErrorNumber.CannotOpenFormat;
        }

        if(opened != ErrorNumber.NoError)
        {
            AaruLogging.WriteLine(UI.Unable_to_open_image_format);
            AaruLogging.WriteLine(Localization.Core.Error_0, opened);

            return (int)opened;
        }

        Statistics.AddMediaFormat(inputFormat.Format);
        Statistics.AddFilter(inputFilter.Name);

        IBaseWritableImage outputFormat =
            ConvertImageCommand.FindOutputFormat(PluginRegister.Singleton, settings.Format, settings.OutputPath);

        if(outputFormat == null) return (int)ErrorNumber.FormatNotFound;

        AaruLogging.WriteLine(UI.Output_image_format_0, outputFormat.Name);

        // Techniques that can keep a wrong sector are off unless asked for
        RecoveryOptions recovery = new()
        {
            Voting            = settings.Reconstruct || settings.Voting,
            Splice            = settings.Reconstruct || settings.Splice,
            Repair            = settings.Reconstruct || settings.Repair || settings.RepairWeakChecks,
            RepairWeakChecks  = settings.RepairWeakChecks,
            SequenceDetection = !settings.NoSequenceDetection,
            RiskThreshold     = settings.RiskThreshold
        };

        Core.Image.Decode decoder = new(inputFormat, outputFormat, settings.OutputPath, parsedOptions,
                                        settings.Bitstreams, settings.Sectors, settings.KeepFlux,
                                        settings.KeepBitstream, recovery, settings.DriveManufacturer,
                                        settings.DriveModel, settings.DriveSerialNumber, driveType);

        // What cannot be done fails before any decoding
        string problem = decoder.Check();

        if(problem != null)
        {
            AaruLogging.Error(problem);

            return (int)ErrorNumber.InvalidArgument;
        }

        using CancellationTokenRegistration cancel = cancellationToken.Register(decoder.Abort);

        ErrorNumber errno = ErrorNumber.NoError;

        AnsiConsole.Progress()
                   .AutoClear(true)
                   .HideCompleted(true)
                   .Columns(new ProgressBarColumn(), new PercentageColumn(), new TaskDescriptionColumn())
                   .Start(ctx =>
                    {
                        decoder.UpdateStatus         += static text => AaruLogging.WriteLine(text);
                        decoder.ErrorMessage         += static text => AaruLogging.Error(text);
                        decoder.StoppingErrorMessage += static text => AaruLogging.Error(text);

                        decoder.InitProgress += () => _progressTask = ctx.AddTask("Progress");

                        decoder.UpdateProgress += (text, current, maximum) =>
                        {
                            // Tracks are decoded many at a time
                            lock(_gate)
                            {
                                _progressTask             ??= ctx.AddTask("Progress");
                                _progressTask.Description = Markup.Escape(text);
                                _progressTask.MaxValue    = maximum;
                                _progressTask.Value       = Math.Max(_progressTask.Value, current);
                            }
                        };

                        decoder.EndProgress += static () =>
                        {
                            _progressTask?.StopTask();
                            _progressTask = null;
                        };

                        errno = decoder.Start();
                    });

        if(errno == ErrorNumber.NoError) AaruLogging.WriteLine(UI.Decode_done);

        return (int)errno;
    }

#region Nested type: Settings

    public class Settings : ImageFamily
    {
        [LocalizedDescription(nameof(UI.Decode_bitstreams_help))]
        [DefaultValue(false)]
        [CommandOption("-b|--bitstreams")]
        public bool Bitstreams { get; init; }
        [LocalizedDescription(nameof(UI.Decode_sectors_help))]
        [DefaultValue(false)]
        [CommandOption("-s|--sectors")]
        public bool Sectors { get; init; }
        [LocalizedDescription(nameof(UI.Decode_keep_flux_help))]
        [DefaultValue(false)]
        [CommandOption("--keep-flux")]
        public bool KeepFlux { get; init; }
        [LocalizedDescription(nameof(UI.Decode_keep_bitstream_help))]
        [DefaultValue(false)]
        [CommandOption("--keep-bitstream")]
        public bool KeepBitstream { get; init; }
        [LocalizedDescription(nameof(UI.Manufacturer_of_drive_read_the_media_by_image))]
        [DefaultValue(null)]
        [CommandOption("--drive-manufacturer")]
        public string DriveManufacturer { get; init; }
        [LocalizedDescription(nameof(UI.Model_of_drive_used_by_media))]
        [DefaultValue(null)]
        [CommandOption("--drive-model")]
        public string DriveModel { get; init; }
        [LocalizedDescription(nameof(UI.Serial_number_of_drive_read_the_media_by_image))]
        [DefaultValue(null)]
        [CommandOption("--drive-serial")]
        public string DriveSerialNumber { get; init; }
        [LocalizedDescription(nameof(UI.Drive_type_help))]
        [DefaultValue(null)]
        [CommandOption("--drive-type")]
        public string DriveType { get; init; }
        [LocalizedDescription(nameof(UI.Decode_reconstruct_help))]
        [DefaultValue(false)]
        [CommandOption("--reconstruct")]
        public bool Reconstruct { get; init; }
        [LocalizedDescription(nameof(UI.Decode_voting_help))]
        [DefaultValue(false)]
        [CommandOption("--voting")]
        public bool Voting { get; init; }
        [LocalizedDescription(nameof(UI.Decode_splice_help))]
        [DefaultValue(false)]
        [CommandOption("--splice")]
        public bool Splice { get; init; }
        [LocalizedDescription(nameof(UI.Decode_repair_help))]
        [DefaultValue(false)]
        [CommandOption("--repair")]
        public bool Repair { get; init; }
        [LocalizedDescription(nameof(UI.Decode_repair_weak_checks_help))]
        [DefaultValue(false)]
        [CommandOption("--repair-weak-checks")]
        public bool RepairWeakChecks { get; init; }
        [LocalizedDescription(nameof(UI.Decode_no_sequence_detection_help))]
        [DefaultValue(false)]
        [CommandOption("--no-sequence-detection")]
        public bool NoSequenceDetection { get; init; }
        [LocalizedDescription(nameof(UI.Decode_risk_threshold_help))]
        [DefaultValue(1e-4)]
        [CommandOption("--risk-threshold")]
        public double RiskThreshold { get; init; }
        [LocalizedDescription(nameof(UI.Format_of_the_output_image_as_plugin_name_or_plugin_id))]
        [DefaultValue(null)]
        [CommandOption("-p|--format")]
        public string Format { get; init; }
        [LocalizedDescription(nameof(UI.Comma_separated_name_value_pairs_of_image_options))]
        [DefaultValue(null)]
        [CommandOption("-O|--options")]
        public string Options { get; init; }
        [LocalizedDescription(nameof(UI.Input_image_path))]
        [CommandArgument(0, "<input-image>")]
        public string InputPath { get; init; }
        [LocalizedDescription(nameof(UI.Output_image_path))]
        [CommandArgument(1, "<output-image>")]
        public string OutputPath { get; init; }
    }

#endregion
}