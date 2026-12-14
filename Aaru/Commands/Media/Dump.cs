// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Dump.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Commands.
//
// --[ Description ] ----------------------------------------------------------
//
//     Implements the 'dump' command.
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
// Copyright © 2020-2026 Rebecca Wallander
// ****************************************************************************/

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Xml.Serialization;
using Aaru.CommonTypes;
using Aaru.CommonTypes.AaruMetadata;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Interop;
using Aaru.CommonTypes.Metadata;
using Aaru.CommonTypes.Structs.Devices.SCSI;
using Aaru.Core;
using Aaru.Core.Devices.Dumping;
using Aaru.Core.Logging;
using Aaru.Flux.Recovery;
using Aaru.Images;
using Aaru.Localization;
using Aaru.Logging;
using Aaru.Devices.KryoFlux;
using Aaru.Devices.Greaseweazle;
using Aaru.Core.Devices.KryoFlux;
using Schemas;
using Sentry;
using Spectre.Console;
using Spectre.Console.Cli;
using Dump = Aaru.Core.Devices.Dumping.Dump;
using File = System.IO.File;

namespace Aaru.Commands.Media;

// TODO: Add raw dumping
sealed class DumpMediaCommand : Command<DumpMediaCommand.Settings>
{
    const  string       MODULE_NAME = "Dump-Media command";
    /// <summary>Most revolutions a floppy dump captures of a track</summary>
    const int MAX_REVOLUTIONS = 50;
    /// <summary>Most reads tried of a floppy track whose flux comes too fast</summary>
    const int MAX_FLOPPY_TRIES = 20;
    /// <summary>Last track of a standard 80-track disk: past it, the dump goes on while the tracks hold sectors</summary>
    const int STANDARD_LAST_TRACK = 79;
    static ProgressTask _progressTask1;
    static ProgressTask _progressTask2;

    protected override int Execute(CommandContext context, Settings settings, CancellationToken cancellationToken)
    {
        MainClass.PrintCopyright();

        bool fixSubchannel         = settings.FixSubchannel;
        bool fixSubchannelCrc      = settings.FixSubchannelCrc;
        bool fixSubchannelPosition = settings.FixSubchannelPosition;
        var  maxBlocks             = (uint)settings.MaxBlocks;
        bool eject                 = settings.Eject;

        fixSubchannel         |= fixSubchannelCrc;
        fixSubchannelPosition |= settings.RetrySubchannel || fixSubchannel;

        if(maxBlocks == 0) maxBlocks = 64;

        Statistics.AddCommand("dump-media");

        AaruLogging.Debug(MODULE_NAME, "--cicm-xml={0}",                Markup.Escape(settings.CicmXml ?? ""));
        AaruLogging.Debug(MODULE_NAME, "--debug={0}",                   settings.Debug);
        AaruLogging.Debug(MODULE_NAME, "--device={0}",                  Markup.Escape(settings.DevicePath ?? ""));
        AaruLogging.Debug(MODULE_NAME, "--encoding={0}",                Markup.Escape(settings.Encoding   ?? ""));
        AaruLogging.Debug(MODULE_NAME, "--first-pregap={0}",            settings.FirstPregap);
        AaruLogging.Debug(MODULE_NAME, "--fix-offset={0}",              settings.FixOffset);
        AaruLogging.Debug(MODULE_NAME, "--force={0}",                   settings.Force);
        AaruLogging.Debug(MODULE_NAME, "--format={0}",                  Markup.Escape(settings.Format ?? ""));
        AaruLogging.Debug(MODULE_NAME, "--metadata={0}",                settings.Metadata);
        AaruLogging.Debug(MODULE_NAME, "--options={0}",                 Markup.Escape(settings.Options    ?? ""));
        AaruLogging.Debug(MODULE_NAME, "--output={0}",                  Markup.Escape(settings.OutputPath ?? ""));
        AaruLogging.Debug(MODULE_NAME, "--persistent={0}",              settings.Persistent);
        AaruLogging.Debug(MODULE_NAME, "--resume={0}",                  settings.Resume);
        AaruLogging.Debug(MODULE_NAME, "--retry-passes={0}",            settings.RetryPasses?.ToString() ?? "auto");
        AaruLogging.Debug(MODULE_NAME, "--max-retry-passes={0}",        settings.MaxRetryPasses);
        AaruLogging.Debug(MODULE_NAME, "--retry-minutes-per-sector={0}", settings.RetryMinutesPerSector);
        AaruLogging.Debug(MODULE_NAME, "--skip={0}",                    settings.Skip);
        AaruLogging.Debug(MODULE_NAME, "--stop-on-error={0}",           settings.StopOnError);
        AaruLogging.Debug(MODULE_NAME, "--trim={0}",                    settings.Trim);
        AaruLogging.Debug(MODULE_NAME, "--verbose={0}",                 settings.Verbose);
        AaruLogging.Debug(MODULE_NAME, "--subchannel={0}",              Markup.Escape(settings.Subchannel ?? ""));
        AaruLogging.Debug(MODULE_NAME, "----private={0}",               settings.Private);
        AaruLogging.Debug(MODULE_NAME, "--fix-subchannel-position={0}", settings.FixSubchannelPosition);
        AaruLogging.Debug(MODULE_NAME, "--retry-subchannel={0}",        settings.RetrySubchannel);
        AaruLogging.Debug(MODULE_NAME, "--fix-subchannel={0}",          fixSubchannel);
        AaruLogging.Debug(MODULE_NAME, "--fix-subchannel-crc={0}",      fixSubchannelCrc);
        AaruLogging.Debug(MODULE_NAME, "--generate-subchannels={0}",    settings.GenerateSubchannels);
        AaruLogging.Debug(MODULE_NAME, "--skip-cdiready-hole={0}",      settings.SkipCdiReadyHole);
        AaruLogging.Debug(MODULE_NAME, "--eject={0}",                   eject);
        AaruLogging.Debug(MODULE_NAME, "--max-blocks={0}",              maxBlocks);
        AaruLogging.Debug(MODULE_NAME, "--use-buffered-reads={0}",      settings.UseBufferedReads);
        AaruLogging.Debug(MODULE_NAME, "--store-encrypted={0}",         settings.StoreEncrypted);
        AaruLogging.Debug(MODULE_NAME, "--bypass-wii-decryption={0}",   settings.BypassWiiDecryption);
        AaruLogging.Debug(MODULE_NAME, "--title-keys={0}",              settings.TitleKeys);
        AaruLogging.Debug(MODULE_NAME, "--ignore-cdr-runouts={0}",      settings.IgnoreCdrRunOuts);
        AaruLogging.Debug(MODULE_NAME, "--create-graph={0}",            settings.CreateGraph);
        AaruLogging.Debug(MODULE_NAME, "--dimensions={0}",              settings.Dimensions);
        AaruLogging.Debug(MODULE_NAME, "--aaru-metadata={0}",           Markup.Escape(settings.AaruMetadata ?? ""));
        AaruLogging.Debug(MODULE_NAME, "--c2-repair={0}",               settings.C2Repair);
        AaruLogging.Debug(MODULE_NAME, "--dpm={0}",                     settings.Dpm);
        AaruLogging.Debug(MODULE_NAME, "--cd-text={0}",                 settings.CdText);
        AaruLogging.Debug(MODULE_NAME, "--reread-verify={0}",           settings.RereadVerify);
        AaruLogging.Debug(MODULE_NAME, "--paranoia={0}",                settings.Paranoia);
        AaruLogging.Debug(MODULE_NAME, "--cure-paranoia={0}",           settings.CureParanoia);
        AaruLogging.Debug(MODULE_NAME, "--raw={0}",                     settings.Raw);
        AaruLogging.Debug(MODULE_NAME, "--start-reverse={0}",           settings.StartReverse);
        AaruLogging.Debug(MODULE_NAME, "--error-recovery={0}",          settings.ErrorRecovery);
        AaruLogging.Debug(MODULE_NAME, "--hyper-speed={0}",             settings.HyperSpeed);
        AaruLogging.Debug(MODULE_NAME, "--ludicrous-speed={0}",         settings.LudicrousSpeed);
        AaruLogging.Debug(MODULE_NAME, "--lead-out={0}",                settings.LeadOut);
        AaruLogging.Debug(MODULE_NAME, "--skip-safedisc={0}",           settings.SkipSafeDisc);
        AaruLogging.Debug(MODULE_NAME, "--sound={0}",                   settings.Sound);

        AaruLogging.Debug(MODULE_NAME, "--no-retry-sectors={0}", Markup.Escape(settings.NoRetrySectors ?? ""));

        if(!Dump.TryParseSectorRanges(settings.NoRetrySectors, out List<(ulong Start, ulong End)> noRetrySectors))
        {
            AaruLogging.Error(UI.Invalid_sector_range_list_0, Markup.Escape(settings.NoRetrySectors));

            return (int)ErrorNumber.InvalidArgument;
        }

        if(settings.RetryPasses is < 0 or > ushort.MaxValue)
        {
            AaruLogging.Error(UI.Retry_passes_must_be_between_0_and_1, 0, ushort.MaxValue);

            return (int)ErrorNumber.InvalidArgument;
        }

        if(settings.MaxRetryPasses is < 2 or > ushort.MaxValue)
        {
            AaruLogging.Error(UI.Maximum_retry_passes_must_be_between_0_and_1, 2, ushort.MaxValue);

            return (int)ErrorNumber.InvalidArgument;
        }

        if(settings.RetryMinutesPerSector is < 0 or > ushort.MaxValue)
        {
            AaruLogging.Error(UI.Retry_minutes_per_sector_must_be_between_0_and_1, 0, ushort.MaxValue);

            return (int)ErrorNumber.InvalidArgument;
        }

        if(settings.RetryPasses is not null && settings.MaxRetryPasses != Dump.DEFAULT_MAX_RETRY_PASSES)
            AaruLogging.Information(UI.Maximum_retry_passes_ignored_when_retry_passes_given);

        Dictionary<string, string> parsedOptions = Options.Parse(settings.Options);
        AaruLogging.Debug(MODULE_NAME, UI.Parsed_options);

        foreach(KeyValuePair<string, string> parsedOption in parsedOptions)
            AaruLogging.Debug(MODULE_NAME, "{0} = {1}", parsedOption.Key, parsedOption.Value);

        // A floppy disk through a KryoFlux board or a Greaseweazle has its own dumper
        if(Boards.Find(settings.DevicePath) is { } board) return DumpFloppy(board, null, settings, parsedOptions);

        if(GreaseweazleBoards.Find(settings.DevicePath) is { } greaseweazle)
            return DumpFloppy(null, greaseweazle, settings, parsedOptions);

        Encoding encodingClass = null;

        if(settings.Encoding != null)
        {
            try
            {
                encodingClass = Claunia.Encoding.Encoding.GetEncoding(settings.Encoding);

                if(settings.Verbose) AaruLogging.Verbose(UI.encoding_for_0, encodingClass.EncodingName);
            }
            catch(ArgumentException)
            {
                AaruLogging.Error(UI.Specified_encoding_is_not_supported);

                return (int)ErrorNumber.EncodingUnknown;
            }
        }

        DumpSubchannel wantedSubchannel = DumpSubchannel.Any;

        if(settings.Subchannel?.ToLower(CultureInfo.CurrentUICulture) == UI.Subchannel_name_any ||
           settings.Subchannel is null)
            wantedSubchannel = DumpSubchannel.Any;
        else if(settings.Subchannel?.ToLowerInvariant() == UI.Subchannel_name_rw)
            wantedSubchannel = DumpSubchannel.Rw;
        else if(settings.Subchannel?.ToLowerInvariant() == UI.Subchannel_name_rw_or_pq)
            wantedSubchannel = DumpSubchannel.RwOrPq;
        else if(settings.Subchannel?.ToLowerInvariant() == UI.Subchannel_name_pq)
            wantedSubchannel = DumpSubchannel.Pq;
        else if(settings.Subchannel?.ToLowerInvariant() == UI.Subchannel_name_none)
            wantedSubchannel = DumpSubchannel.None;
        else
            AaruLogging.WriteLine(UI.Incorrect_subchannel_type_0_requested, settings.Subchannel);

        string filename = Path.GetFileNameWithoutExtension(settings.OutputPath);

        bool isResponse = filename.StartsWith("#", StringComparison.OrdinalIgnoreCase) &&
                          File.Exists(Path.Combine(Path.GetDirectoryName(settings.OutputPath),
                                                   Path.GetFileNameWithoutExtension(settings.OutputPath)));

        TextReader resReader;

        if(isResponse)
        {
            resReader = new StreamReader(Path.Combine(Path.GetDirectoryName(settings.OutputPath),
                                                      Path.GetFileNameWithoutExtension(settings.OutputPath)));
        }
        else
            resReader = new StringReader(Path.GetFileNameWithoutExtension(settings.OutputPath));

        if(isResponse) eject = true;

        PluginRegister           plugins    = PluginRegister.Singleton;
        List<IBaseWritableImage> candidates = [];
        string                   extension  = Path.GetExtension(settings.OutputPath);

        // Default to AaruFormat when neither a format nor an extension has been specified
        if(string.IsNullOrEmpty(settings.Format) && string.IsNullOrEmpty(extension))
        {
            extension = ".aif";
            AaruLogging.WriteLine(UI.No_format_or_extension_specified_defaulting_to_AaruFormat);
        }

        // Try extension
        if(string.IsNullOrEmpty(settings.Format))
        {
            candidates.AddRange(from plugin in plugins.WritableImages.Values
                                where plugin is not null
                                where plugin.KnownExtensions.Contains(extension)
                                select plugin);
        }

        // Try Id
        else if(Guid.TryParse(settings.Format, out Guid outId))
        {
            candidates.AddRange(from plugin in plugins.WritableImages.Values
                                where plugin is not null
                                where plugin.Id.Equals(outId)
                                select plugin);
        }

        // Try name
        else
        {
            candidates.AddRange(from plugin in plugins.WritableImages.Values
                                where plugin is not null
                                where plugin.Name.Equals(settings.Format, StringComparison.InvariantCultureIgnoreCase)
                                select plugin);
        }

        switch(candidates.Count)
        {
            case 0:
                AaruLogging.Error(UI.No_plugin_supports_requested_extension);

                return (int)ErrorNumber.FormatNotFound;
            case > 1:
                AaruLogging.Error(UI.More_than_one_plugin_supports_requested_extension);

                return (int)ErrorNumber.TooManyFormats;
        }

        while(true)
        {
            string responseLine = resReader.ReadLine();

            if(responseLine is null) break;

            if(responseLine.Any(static c => c < 0x20))
            {
                AaruLogging.Error(UI.Invalid_characters_found_in_list_of_files);

                return (int)ErrorNumber.InvalidArgument;
            }

            if(isResponse)
            {
                AaruLogging.WriteLine(UI.Please_insert_media_with_title_0_and_press_any_key_to_continue_, responseLine);

                Console.ReadKey();
                Thread.Sleep(1000);
            }

            responseLine = responseLine.Replace('/', '／');

            // Replace Windows forbidden filename characters with Japanese equivalents that are visually the same, but bigger.
            if(DetectOS.IsWindows)
            {
                responseLine = responseLine.Replace('<', '\uFF1C')
                                           .Replace('>',  '\uFF1E')
                                           .Replace(':',  '\uFF1A')
                                           .Replace('"',  '\u2033')
                                           .Replace('\\', '＼')
                                           .Replace('|',  '｜')
                                           .Replace('?',  '？')
                                           .Replace('*',  '＊');
            }

            string devicePath = settings.DevicePath;

            if(devicePath.Length == 2 && devicePath[1] == ':' && devicePath[0] != '/' && char.IsLetter(devicePath[0]))
                devicePath = "\\\\.\\" + char.ToUpper(devicePath[0]) + ':';

            ErrorNumber mountErrno = EnsureUnmounted(devicePath);

            if(mountErrno != ErrorNumber.NoError) return (int)mountErrno;

            Devices.Device dev      = null;
            ErrorNumber    devErrno = ErrorNumber.NoError;

            Core.Spectre.ProgressSingleSpinner(ctx =>
            {
                ctx.AddTask(UI.Opening_device).IsIndeterminate();
                dev = Devices.Device.Create(devicePath, out devErrno);
            });

            switch(dev)
            {
                case null:
                {
                    AaruLogging.Error(string.Format(UI.Could_not_open_device_error_0, Error.Print(devErrno)));

                    if(isResponse) continue;

                    return (int)ErrorNumber.CannotOpenDevice;
                }
                case Devices.Remote.Device remoteDev:
                    Statistics.AddRemote(remoteDev.RemoteApplication,
                                         remoteDev.RemoteVersion,
                                         remoteDev.RemoteOperatingSystem,
                                         remoteDev.RemoteOperatingSystemVersion,
                                         remoteDev.RemoteArchitecture);

                    break;
            }

            if(dev.Error)
            {
                AaruLogging.Error(Error.Print(dev.LastError));

                if(isResponse) continue;

                return (int)ErrorNumber.CannotOpenDevice;
            }

            Statistics.AddDevice(dev);

            string outputPrefix = Path.Combine(Path.GetDirectoryName(settings.OutputPath), responseLine);

            Resume resumeClass = null;

            if(settings.Resume)
            {
                try
                {
                    if(File.Exists(outputPrefix + ".resume.json"))
                    {
                        var fs = new FileStream(outputPrefix + ".resume.json", FileMode.Open);

                        resumeClass =
                            (JsonSerializer.Deserialize(fs,
                                                        typeof(ResumeJson),
                                                        ResumeJsonContext.Default) as ResumeJson)?.Resume;

                        fs.Close();
                    }

                    // DEPRECATED: To be removed in Aaru 7
                    else if(File.Exists(outputPrefix + ".resume.xml") && settings.Resume)
                    {
                        // Should be covered by virtue of being the same exact class as the JSON above
#pragma warning disable IL2026
                        var xs = new XmlSerializer(typeof(Resume));
#pragma warning restore IL2026

                        var sr = new StreamReader(outputPrefix + ".resume.xml");

                        // Should be covered by virtue of being the same exact class as the JSON above
#pragma warning disable IL2026
                        resumeClass = (Resume)xs.Deserialize(sr);
#pragma warning restore IL2026

                        sr.Close();
                    }
                }
                catch(Exception ex)
                {
                    SentrySdk.CaptureException(ex);
                    AaruLogging.Error(UI.Incorrect_resume_file_not_continuing);

                    if(isResponse) continue;

                    return (int)ErrorNumber.InvalidResume;
                }
            }

            Metadata sidecar = null;

            if(settings.AaruMetadata != null)
            {
                if(File.Exists(settings.AaruMetadata))
                {
                    try
                    {
                        var fs = new FileStream(settings.AaruMetadata, FileMode.Open);

                        sidecar =
                            (JsonSerializer.Deserialize(fs, typeof(MetadataJson), MetadataJsonContext.Default) as
                                 MetadataJson)?.AaruMetadata;

                        fs.Close();
                    }
                    catch(Exception ex)
                    {
                        SentrySdk.CaptureException(ex);
                        AaruLogging.Error(UI.Incorrect_metadata_sidecar_file_not_continuing);

                        if(isResponse) continue;

                        return (int)ErrorNumber.InvalidSidecar;
                    }
                }
                else
                {
                    AaruLogging.Error(UI.Could_not_find_metadata_sidecar);

                    if(isResponse) continue;

                    return (int)ErrorNumber.NoSuchFile;
                }
            }
            else if(settings.CicmXml != null)
            {
                if(File.Exists(settings.CicmXml))
                {
                    try
                    {
                        var sr = new StreamReader(settings.CicmXml);

                        // Bypassed by JSON source generator used above
#pragma warning disable IL2026, CS0618
                        var sidecarXs = new XmlSerializer(typeof(CICMMetadataType));
#pragma warning restore IL2026, CS0618

                        // Bypassed by JSON source generator used above
#pragma warning disable IL2026, CS0618
                        sidecar = (CICMMetadataType)sidecarXs.Deserialize(sr);
#pragma warning restore IL2026, CS0618

                        sr.Close();
                    }
                    catch(Exception ex)
                    {
                        SentrySdk.CaptureException(ex);
                        AaruLogging.Error(UI.Incorrect_metadata_sidecar_file_not_continuing);

                        if(isResponse) continue;

                        return (int)ErrorNumber.InvalidSidecar;
                    }
                }
                else
                {
                    AaruLogging.Error(UI.Could_not_find_metadata_sidecar);

                    if(isResponse) continue;

                    return (int)ErrorNumber.NoSuchFile;
                }
            }

            plugins    = PluginRegister.Singleton;
            candidates = [];

            // Try extension
            if(string.IsNullOrEmpty(settings.Format))
            {
                candidates.AddRange(from plugin in plugins.WritableImages.Values
                                    where plugin is not null
                                    where plugin.KnownExtensions.Contains(extension)
                                    select plugin);
            }

            // Try Id
            else if(Guid.TryParse(settings.Format, out Guid outId))
            {
                candidates.AddRange(from plugin in plugins.WritableImages.Values
                                    where plugin is not null
                                    where plugin.Id.Equals(outId)
                                    select plugin);
            }

            // Try name
            else
            {
                candidates.AddRange(from plugin in plugins.WritableImages.Values
                                    where plugin is not null
                                    where plugin.Name.Equals(settings.Format,
                                                             StringComparison.InvariantCultureIgnoreCase)
                                    select plugin);
            }

            IBaseWritableImage outputFormat = candidates[0];

            if(resumeClass                 != null                                               &&
               resumeClass.NextBlock       > resumeClass.LastBlock                               &&
               resumeClass.BadBlocks.Count == 0                                                  &&
               !resumeClass.Tape                                                                 &&
               (resumeClass.BadSubchannels is null   || resumeClass.BadSubchannels.Count   == 0) &&
               (resumeClass.MissingTitleKeys is null || resumeClass.MissingTitleKeys.Count == 0) &&
               !(settings.Dpm && Dump.DumpLacksDpm(outputFormat, outputPrefix + extension)))
            {
                AaruLogging.WriteLine(UI.Media_already_dumped_correctly_not_continuing);

                if(isResponse) continue;

                return (int)ErrorNumber.AlreadyDumped;
            }

            if(settings.ErrorRecovery > 0)
            {
                if(outputFormat is not AaruFormat)
                {
                    AaruLogging.Error(UI.Error_recovery_is_only_supported_in_AaruFormat);

                    return (int)ErrorNumber.NotSupported;
                }

                if(settings.ErrorRecovery > 100)
                {
                    AaruLogging.Error(UI.Maximum_error_recovery_is_100);

                    return (int)ErrorNumber.InvalidArgument;
                }
            }

            DeviceLog.StartLog(dev, settings.Private);

            if(settings.Verbose)
                AaruLogging.Verbose(UI.Output_image_format_0_1, outputFormat.Name, outputFormat.Id);
            else
                AaruLogging.WriteLine(UI.Output_image_format_0, outputFormat.Name);

            var errorLog = new ErrorLog(outputPrefix + ".error.log");

            var dumper = new Dump(dev,
                                  outputFormat,
                                  new DumpOptions
                                  {
                                      DoResume              = settings.Resume,
                                      DevicePath            = devicePath,
                                      RetryPasses           = (ushort?)settings.RetryPasses,
                                      MaxRetryPasses        = (ushort)settings.MaxRetryPasses,
                                      RetryMinutesPerSector = (ushort)settings.RetryMinutesPerSector,
                                      Force                 = settings.Force,
                                      DumpRaw               = settings.Raw,
                                      Persistent            = settings.Persistent,
                                      StopOnError           = settings.StopOnError,
                                      Resume                = resumeClass,
                                      Encoding              = encodingClass,
                                      OutputPrefix          = outputPrefix,
                                      OutputPath            = outputPrefix + extension,
                                      FormatOptions         = parsedOptions,
                                      PreSidecar            = sidecar,
                                      Skip                  = (uint)settings.Skip,
                                      Metadata              = settings.Metadata,
                                      Trim                  = settings.Trim,
                                      DumpFirstTrackPregap  = settings.FirstPregap,
                                      FixOffset             = settings.FixOffset,
                                      Debug                 = settings.Debug,
                                      Subchannel            = wantedSubchannel,
                                      Speed                 = settings.Speed,
                                      Private               = settings.Private,
                                      FixSubchannelPosition = fixSubchannelPosition,
                                      RetrySubchannel       = settings.RetrySubchannel,
                                      FixSubchannel         = fixSubchannel,
                                      FixSubchannelCrc      = fixSubchannelCrc,
                                      SkipCdireadyHole      = settings.SkipCdiReadyHole,
                                      ErrorLog              = errorLog,
                                      GenerateSubchannels   = settings.GenerateSubchannels,
                                      MaximumReadable       = maxBlocks,
                                      UseBufferedReads      = settings.UseBufferedReads,
                                      StoreEncrypted        = settings.StoreEncrypted,
                                      TitleKeys             = settings.TitleKeys,
                                      IgnoreCdrRunOuts      = (uint)settings.IgnoreCdrRunOuts,
                                      CreateGraph           = settings.CreateGraph,
                                      Dimensions            = (uint)settings.Dimensions,
                                      Paranoia              = settings.Paranoia,
                                      CureParanoia          = settings.CureParanoia,
                                      BypassWiiDecryption   = settings.BypassWiiDecryption,
                                      StartReverse          = settings.StartReverse,
                                      ErrorRecovery         = settings.ErrorRecovery,
                                      HyperSpeed            = settings.HyperSpeed,
                                      LudicrousSpeed        = settings.LudicrousSpeed,
                                      Leadout               = settings.LeadOut,
                                      SkipSafedisc          = settings.SkipSafeDisc,
                                      NoRetrySectors        = noRetrySectors,
                                      C2Repair              = settings.C2Repair,
                                      Dpm                   = settings.Dpm,
                                      CdText                = settings.CdText,
                                      RereadVerify          = settings.RereadVerify
                                  });

            AnsiConsole.Progress()
                       .AutoClear(true)
                       .HideCompleted(true)
                       .Columns(new ProgressBarColumn(),
                                new RemainingTimeColumn(),
                                new PercentageColumn(),
                                new TaskDescriptionColumn())
                       .Start(ctx =>
                        {
                            dumper.UpdateStatus += static text => { AaruLogging.WriteLine(text); };

                            dumper.ErrorMessage += static text => AaruLogging.Error(text);

                            dumper.StoppingErrorMessage += static text => { AaruLogging.Error(text); };

                            dumper.UpdateProgress += (text, current, maximum) =>
                            {
                                _progressTask1                 ??= ctx.AddTask("Progress");
                                _progressTask1.Description     =   text;
                                _progressTask1.IsIndeterminate =   false;
                                _progressTask1.Value           =   current;
                                _progressTask1.MaxValue        =   maximum;
                            };

                            dumper.PulseProgress += text =>
                            {
                                if(_progressTask1 is null)
                                    ctx.AddTask(text).IsIndeterminate();
                                else
                                {
                                    _progressTask1.Description     = text;
                                    _progressTask1.IsIndeterminate = true;
                                }
                            };

                            dumper.InitProgress += () => { _progressTask1 = ctx.AddTask("Progress"); };

                            dumper.EndProgress += static () =>
                            {
                                _progressTask1?.StopTask();
                                _progressTask1 = null;
                            };

                            dumper.InitProgress2 += () => { _progressTask2 = ctx.AddTask("Progress"); };

                            dumper.EndProgress2 += static () =>
                            {
                                _progressTask2?.StopTask();
                                _progressTask2 = null;
                            };

                            dumper.UpdateProgress2 += (text, current, maximum) =>
                            {
                                _progressTask2             ??= ctx.AddTask("Progress");
                                _progressTask2.Description =   text;
                                _progressTask2.Value       =   current;
                                _progressTask2.MaxValue    =   maximum;
                            };

                            Console.CancelKeyPress += (_, e) =>
                            {
                                e.Cancel = true;
                                dumper.Abort();
                            };

                            dumper.Start();
                        });

            if(eject && dev.IsRemovable && !dev.IsConnectionLost)
            {
                Core.Spectre.ProgressSingleSpinner(ctx =>
                {
                    ctx.AddTask(UI.Ejecting_media).IsIndeterminate();

                    switch(dev.Type)
                    {
                        case DeviceType.ATA:
                            dev.DoorUnlock(out _, dev.Timeout, out _);
                            dev.MediaEject(out _, dev.Timeout, out _);

                            break;
                        case DeviceType.ATAPI:
                        case DeviceType.SCSI:
                            switch(dev.ScsiType)
                            {
                                case PeripheralDeviceTypes.DirectAccess:
                                case PeripheralDeviceTypes.SimplifiedDevice:
                                case PeripheralDeviceTypes.SCSIZonedBlockDevice:
                                case PeripheralDeviceTypes.WriteOnceDevice:
                                case PeripheralDeviceTypes.OpticalDevice:
                                case PeripheralDeviceTypes.OCRWDevice:
                                    dev.SpcAllowMediumRemoval(out _, dev.Timeout, out _);
                                    dev.EjectTray(out _, dev.Timeout, out _);

                                    break;
                                case PeripheralDeviceTypes.MultiMediaDevice:
                                    dev.AllowMediumRemoval(out _, dev.Timeout, out _);
                                    dev.EjectTray(out _, dev.Timeout, out _);

                                    break;
                                case PeripheralDeviceTypes.SequentialAccess:
                                    dev.SpcAllowMediumRemoval(out _, dev.Timeout, out _);
                                    dev.LoadUnload(out _, true, false, false, false, false, dev.Timeout, out _);

                                    break;
                            }

                            break;
                    }
                });
            }

            dev.Close();

            if(settings.Sound) Sound.PlayTaDa();

            if(dev.IsConnectionLost) return (int)ErrorNumber.InOutError;
        }

        return (int)ErrorNumber.NoError;
    }

    /// <summary>
    ///     Reads the resume file of a floppy dump, if the user resumes one: the image it is for must be there and
    ///     readable, and options differing from those it was dumped with are asked about, unless forced. An image
    ///     with no resume file is not overwritten.
    /// </summary>
    /// <returns>Error number; the resume file, <c>null</c> if the dump starts anew</returns>
    static int LoadFloppyResume(Settings settings, IBaseWritableImage outputFormat, string outputPrefix,
                                ushort lastTrack, out Resume resume)
    {
        resume = null;
        string resumePath = outputPrefix + ".resume.json";

        if(settings.Resume && File.Exists(resumePath))
        {
            try
            {
                using FileStream fs = new(resumePath, FileMode.Open, FileAccess.Read);

                resume = (JsonSerializer.Deserialize(fs, typeof(ResumeJson), ResumeJsonContext.Default) as ResumeJson)
                       ?.Resume;
            }
            catch(Exception ex)
            {
                SentrySdk.CaptureException(ex);
                AaruLogging.Error(UI.Incorrect_resume_file_not_continuing);

                return (int)ErrorNumber.InvalidResume;
            }

            if(resume?.Floppy is null)
            {
                AaruLogging.Error(UI.Floppy_resume_file_not_of_a_floppy_dump_WithMarkup);

                return (int)ErrorNumber.InvalidResume;
            }
        }

        FloppyResume floppy = resume?.Floppy;
        bool resuming = floppy is not null && (floppy.Dumped is { Count: > 0 } || floppy.Failed is { Count: > 0 });

        if(!resuming)
        {
            if(!File.Exists(settings.OutputPath)) return (int)ErrorNumber.NoError;

            AaruLogging.Error(UI.Output_file_already_exists);

            return (int)ErrorNumber.FileExists;
        }

        if(!File.Exists(settings.OutputPath))
        {
            AaruLogging.Error(string.Format(UI.Floppy_resume_image_0_missing_WithMarkup,
                                            Markup.Escape(settings.OutputPath)));

            return (int)ErrorNumber.InvalidResume;
        }

        // AaruFormat appends to the image; other formats copy it forward, so it must be readable
        if(outputFormat is not AaruFormat && !FluxImageReadable(settings.OutputPath))
        {
            if(!AnsiConsole.Confirm($"[italic]{UI.Floppy_resume_image_unreadable_start_over_Q}[/]", false))
                return (int)ErrorNumber.InvalidResume;

            File.Delete(settings.OutputPath);
            File.Delete(resumePath);
            resume = null;

            return (int)ErrorNumber.NoError;
        }

        FloppyResumeParameters saved = floppy.Parameters;

        List<(string option, string was, string now)> differences = [];

        if(settings.Drive >= 0 && saved.Unit != settings.Drive)
            differences.Add(("--drive", $"{saved.Unit}", $"{settings.Drive}"));

        if(saved.FirstTrack != settings.FirstTrack)
            differences.Add(("--first-track", $"{saved.FirstTrack}", $"{settings.FirstTrack}"));

        if(saved.LastTrack != lastTrack || saved.FindLastTrack != settings.LastTrack < 0)
            differences.Add(("--last-track", saved.FindLastTrack ? "" : $"{saved.LastTrack}",
                             settings.LastTrack < 0 ? "" : $"{settings.LastTrack}"));

        if(settings.Heads > 0 && saved.Heads != settings.Heads)
            differences.Add(("--heads", $"{saved.Heads}", $"{settings.Heads}"));

        if(saved.Revolutions != settings.Revolutions)
            differences.Add(("--revolutions", $"{saved.Revolutions}", $"{settings.Revolutions}"));

        // Resume files of dumps before these options were there have them all as their defaults, and no tries
        if(saved.Step != settings.Step)
            differences.Add(("--step", $"{saved.Step}".ToLowerInvariant(), $"{settings.Step}".ToLowerInvariant()));

        if(saved.DensityLine != settings.Density)
        {
            differences.Add(("--density", $"{saved.DensityLine}".ToLowerInvariant(),
                             $"{settings.Density}".ToLowerInvariant()));
        }

        if(saved.PackingMode != settings.Packed)
        {
            differences.Add(("--packed", $"{saved.PackingMode}".ToLowerInvariant(),
                             $"{settings.Packed}".ToLowerInvariant()));
        }

        if(saved.Tries > 0 && saved.Tries != settings.Tries)
            differences.Add(("--tries", $"{saved.Tries}", $"{settings.Tries}"));

        if(differences.Count == 0 || settings.Force) return (int)ErrorNumber.NoError;

        AaruLogging.WriteLine(UI.Floppy_resume_options_differ_WithMarkup);

        foreach((string option, string was, string now) in differences)
            AaruLogging.WriteLine(UI.Floppy_resume_option_0_was_1_now_2_WithMarkup, option, was, now);

        return AnsiConsole.Confirm($"[italic]{UI.Floppy_resume_continue_with_new_options_Q}[/]", false)
                   ? (int)ErrorNumber.NoError
                   : (int)ErrorNumber.InvalidResume;
    }

    /// <summary>
    ///     Opens the board a floppy is dumped through: a KryoFlux board gets Ma'at, a Greaseweazle must run firmware
    ///     Aaru can work with
    /// </summary>
    /// <param name="kryoFlux">The KryoFlux board, <c>null</c> for a Greaseweazle</param>
    /// <param name="greaseweazle">The Greaseweazle, when <paramref name="kryoFlux" /> is <c>null</c></param>
    /// <param name="path">Path of the board as opened: a KryoFlux board's changes when Ma'at is loaded</param>
    /// <param name="connection">Connection to it, <c>null</c> on error</param>
    /// <returns>Error number; the user has been told what went wrong</returns>
    static ErrorNumber OpenFloppyBoard(Board?         kryoFlux, GreaseweazleBoard? greaseweazle, out string path,
                                       out Connection connection)
    {
        path = null;

        if(kryoFlux is { } board)
        {
            ErrorNumber loaded = KryoFluxBoard.Open(board, out Board running, out connection);

            path = running.Path;

            return loaded;
        }

        ErrorNumber errno = GreaseweazleConnection.Open(greaseweazle.Value, out connection, out FirmwareInfo firmware);

        if(errno != ErrorNumber.NoError) return errno;

        if(!GreaseweazleConnection.IsUsable(firmware))
        {
            connection.Dispose();
            connection = null;

            return ErrorNumber.NotSupported;
        }

        path = greaseweazle.Value.Path;

        return ErrorNumber.NoError;
    }

    /// <summary>
    ///     The drive to dump when none is given (plan R46): the one holding a disk; when both do, the user is asked,
    ///     or told to give it when nobody can be asked; when none does, the user is told why
    /// </summary>
    /// <returns>The drive, -1 if there is none to dump</returns>
    static int ChooseFloppyDrive(Connection connection)
    {
        if(connection.GetFirmwareInfo(out FirmwareInfo firmware) != ErrorNumber.NoError) return -1;

        DriveProbe[] drives = Drives.Probe(connection, firmware.SampleFrequency);

        byte[] withDisk = drives.Where(static d => d is { Answers: true, Rpm: not null })
                                .Select(static d => d.Unit)
                                .ToArray();

        switch(withDisk.Length)
        {
            case 1:
                return withDisk[0];
            case 0:
                AaruLogging.Error(drives.Any(static d => d.Answers)
                                      ? UI.Floppy_no_disk_in_drives_WithMarkup
                                      : UI.Floppy_no_drive_answers_WithMarkup);

                return -1;
        }

        if(Console.IsInputRedirected)
        {
            AaruLogging.Error(UI.Floppy_both_drives_hold_a_disk_WithMarkup);

            return -1;
        }

        return AnsiConsole.Prompt(new SelectionPrompt<byte>().Title(UI.Floppy_both_drives_hold_a_disk_Q)
                                                             .AddChoices(withDisk)
                                                             .UseConverter(static u => string.Format(UI.Floppy_drive_0,
                                                                               u)));
    }

    /// <summary>
    ///     Asks a question while a dump shows its progress, where no prompt can be shown: the answer is a key, y or n.
    ///     Nobody can be asked when the input is not a terminal.
    /// </summary>
    /// <returns><c>true</c> for yes; <c>null</c> if nobody can be asked</returns>
    static bool? AskYesOrNo(string question)
    {
        if(Console.IsInputRedirected) return null;

        AaruLogging.WriteLine($"[italic]{Markup.Escape(question)}[/] [aqua][[y/n]][/]");

        while(true)
        {
            char key = char.ToLowerInvariant(Console.ReadKey(true).KeyChar);

            if(key is not ('y' or 'n')) continue;

            AaruLogging.WriteLine($"[aqua]{key}[/]");

            return key == 'y';
        }
    }

    /// <summary>Whether an image of flux captures opens and lists them, as copying it forward needs</summary>
    static bool FluxImageReadable(string path)
    {
        try
        {
            IFilter filter = PluginRegister.Singleton.GetFilter(path);

            return filter is not null                                                     &&
                   ImageFormat.Detect(filter) is IFluxImage image                          &&
                   image.Open(filter) == ErrorNumber.NoError                               &&
                   image.GetAllFluxCaptures(out List<CommonTypes.Structs.FluxCapture> captures) ==
                   ErrorNumber.NoError &&
                   captures is not null;
        }
        catch(Exception ex)
        {
            AaruLogging.Debug(MODULE_NAME, "{0}", Markup.Escape(ex.Message));

            return false;
        }
    }

    /// <summary>
    ///     Dumps a floppy disk as flux through a KryoFlux board, which is given back to its boot ROM at the end, or
    ///     through a Greaseweazle, which is left running its firmware; to an image that holds flux
    /// </summary>
    /// <param name="kryoFlux">The KryoFlux board, <c>null</c> to dump through a Greaseweazle</param>
    /// <param name="greaseweazle">The Greaseweazle, when <paramref name="kryoFlux" /> is <c>null</c></param>
    /// <param name="settings">What the user asked for</param>
    /// <param name="options">Options of the output image</param>
    static int DumpFloppy(Board? kryoFlux, GreaseweazleBoard? greaseweazle, Settings settings,
                          Dictionary<string, string> options)
    {
        AaruLogging.WriteLine(kryoFlux is not null
                                  ? UI.Using_KryoFlux_device_WithMarkup
                                  : UI.Using_Greaseweazle_device_WithMarkup);

        if(settings.Drive is < -1 or > 1                ||
           settings.Heads is < 0 or > 2                 ||
           settings.Revolutions is < 1 or > MAX_REVOLUTIONS ||
           settings.Tries is < 1 or > MAX_FLOPPY_TRIES      ||
           settings.FirstTrack < 0                      ||
           settings.LastTrack < -1                      ||
           settings.LastTrack >= 0 && settings.FirstTrack > settings.LastTrack ||
           settings.LastTrack > byte.MaxValue)
        {
            AaruLogging.Error(UI.Floppy_dump_options_out_of_range_WithMarkup);

            return (int)ErrorNumber.InvalidArgument;
        }

        if(!DriveTypes.TryParse(settings.DriveType, out FloppyDriveType driveType))
        {
            AaruLogging.Error(UI.Drive_type_must_be_an_inch_size_WithMarkup);

            return (int)ErrorNumber.InvalidArgument;
        }

        IBaseWritableImage outputFormat =
            Image.ConvertImageCommand.FindOutputFormat(PluginRegister.Singleton, settings.Format, settings.OutputPath);

        if(outputFormat is null) return (int)ErrorNumber.FormatNotFound;

        // The flux is always kept: a floppy dump is to an image that holds it
        if(outputFormat is not IWritableFluxImage)
        {
            AaruLogging.Error(UI.Decode_output_cannot_hold_flux);

            return (int)ErrorNumber.InvalidArgument;
        }

        // Decoding goes into the same image, and only AaruFormat holds flux, bitstreams and sectors at once: to it,
        // both are decoded unless the user turns them off; other formats keep the flux only
        bool aaruFormat = outputFormat is AaruFormat;
        bool bitstreams = aaruFormat && settings.DecodeBitstreams;
        bool sectors    = aaruFormat && settings.DecodeSectors;
        bool decode     = bitstreams || sectors;

        if(decode && settings.RiskThreshold is <= 0 or >= 1)
        {
            AaruLogging.Error(UI.Risk_threshold_must_be_between_0_and_1);

            return (int)ErrorNumber.InvalidArgument;
        }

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

        string outputPrefix = Path.Combine(Path.GetDirectoryName(settings.OutputPath) ?? "",
                                           Path.GetFileNameWithoutExtension(settings.OutputPath));

        ushort lastTrack = (ushort)(settings.LastTrack < 0
                                        ? Math.Max(STANDARD_LAST_TRACK, settings.FirstTrack)
                                        : settings.LastTrack);

        int resumed = LoadFloppyResume(settings, outputFormat, outputPrefix, lastTrack, out Resume resume);

        if(resumed != (int)ErrorNumber.NoError) return resumed;

        ErrorNumber opened = OpenFloppyBoard(kryoFlux, greaseweazle, out string boardPath, out Connection connection);

        if(opened != ErrorNumber.NoError) return (int)opened;

        // A KryoFlux board runs Ma'at, loaded by Aaru; a Greaseweazle, its own firmware
        if(connection.GetFirmwareInfo(out FirmwareInfo firmware) == ErrorNumber.NoError)
        {
            AaruLogging.WriteLine(kryoFlux is not null
                                      ? UI.Using_Maat_firmware_version_0_WithMarkup
                                      : UI.Using_Greaseweazle_firmware_version_0_WithMarkup,
                                  $"{firmware.Major}.{firmware.Minor}");
        }

        AaruLogging.WriteLine(UI.Output_image_format_0, outputFormat.Name);

        // Only a KryoFlux board runs Ma'at, loaded by Aaru, and is given back to its boot ROM; a Greaseweazle sent
        // there would be left in its bootloader
        bool maat = kryoFlux is not null;

        using(connection)
        {
            // The drive asked for; when resuming, the one the dump was started on; else the one holding a disk
            int drive = settings.Drive;

            if(drive < 0 && resume?.Floppy is { Dumped.Count: > 0 } started) drive = started.Parameters.Unit;

            if(drive < 0) drive = ChooseFloppyDrive(connection);

            if(drive < 0)
            {
                if(maat) Maat.Release(connection);

                return (int)ErrorNumber.NoSuchDeviceOrAddress;
            }

            // Whether asked for, resumed or chosen, the user is told which drive is dumped
            AaruLogging.WriteLine(UI.Floppy_dumping_disk_in_drive_0_WithMarkup, drive);

            var unit = (byte)drive;

            var dumper = new Dump(connection,
                                  outputFormat,
                                  new DumpOptions
                                  {
                                      DevicePath    = boardPath,
                                      Force         = settings.Force,
                                      CreateGraph   = settings.CreateGraph,
                                      Dimensions    = (uint)settings.Dimensions,
                                      OutputPrefix  = outputPrefix,
                                      OutputPath    = settings.OutputPath,
                                      FormatOptions     = options,
                                      DriveManufacturer = settings.DriveManufacturer,
                                      DriveModel        = settings.DriveModel,
                                      DriveSerial       = settings.DriveSerial,
                                      DriveType         = driveType,
                                      ErrorLog      = new ErrorLog(outputPrefix + ".error.log"),
                                      DoResume      = settings.Resume,
                                      Resume        = resume,
                                      Floppy = new FloppyDumpOptions(unit,
                                                                     (ushort)settings.FirstTrack,
                                                                     lastTrack,
                                                                     (byte)settings.Heads,
                                                                     (ushort)settings.Revolutions,
                                                                     (ushort)settings.Tries,
                                                                     settings.LastTrack < 0,
                                                                     bitstreams,
                                                                     sectors,
                                                                     recovery,
                                                                     settings.Step,
                                                                     settings.Density,
                                                                     settings.Packed,
                                                                     (ushort?)settings.RetryPasses,
                                                                     (ushort)settings.MaxRetryPasses)
                                  });

            AnsiConsole.Progress()
                       .AutoClear(true)
                       .HideCompleted(true)
                       .Columns(new ProgressBarColumn(),
                                new RemainingTimeColumn(),
                                new PercentageColumn(),
                                new TaskDescriptionColumn())
                       .Start(ctx =>
                        {
                            dumper.UpdateStatus         += static text => AaruLogging.WriteLine(text);
                            dumper.ErrorMessage         += static text => AaruLogging.Error(text);
                            dumper.StoppingErrorMessage += static text => AaruLogging.Error(text);
                            dumper.Question             += AskYesOrNo;

                            dumper.UpdateProgress += (text, current, maximum) =>
                            {
                                _progressTask1                 ??= ctx.AddTask("Progress");
                                _progressTask1.Description     =   text;
                                _progressTask1.IsIndeterminate =   false;
                                _progressTask1.Value           =   current;
                                _progressTask1.MaxValue        =   maximum;
                            };

                            dumper.InitProgress += () => { _progressTask1 = ctx.AddTask("Progress"); };

                            dumper.EndProgress += static () =>
                            {
                                _progressTask1?.StopTask();
                                _progressTask1 = null;
                            };

                            // The reads of the track being dumped
                            dumper.InitProgress2 += () => { _progressTask2 = ctx.AddTask("Progress"); };

                            dumper.EndProgress2 += static () =>
                            {
                                _progressTask2?.StopTask();
                                _progressTask2 = null;
                            };

                            dumper.UpdateProgress2 += (text, current, maximum) =>
                            {
                                _progressTask2             ??= ctx.AddTask("Progress");
                                _progressTask2.Description =   text;
                                _progressTask2.Value       =   current;
                                _progressTask2.MaxValue    =   maximum;
                            };

                            Console.CancelKeyPress += (_, e) =>
                            {
                                e.Cancel = true;
                                dumper.Abort();
                            };

                            dumper.Start();
                        });

            // A KryoFlux board is left as it is found when plugged in, for other software and the next session
            if(maat) Maat.Release(connection);

            if(settings.Sound) Sound.PlayTaDa();
        }

        return (int)ErrorNumber.NoError;
    }

    /// <summary>
    ///     On Linux, checks if the device has mounted filesystems and, after asking the user, unmounts them
    /// </summary>
    /// <param name="devicePath">Device path</param>
    /// <returns><see cref="ErrorNumber.NoError" /> if the device is not mounted, otherwise the error to abort with</returns>
    static ErrorNumber EnsureUnmounted(string devicePath)
    {
        if(!OperatingSystem.IsLinux()) return ErrorNumber.NoError;

        List<Devices.Linux.MountEntry> mounts = Devices.Linux.Mounts.GetMounts(devicePath);

        if(mounts.Count == 0) return ErrorNumber.NoError;

        AaruLogging.WriteLine(UI.Device_has_mounted_filesystems);

        foreach(Devices.Linux.MountEntry mount in mounts)
            AaruLogging.WriteLine(UI.Mounted_filesystem_0_on_1_type_2,
                                  Markup.Escape(mount.Source),
                                  Markup.Escape(mount.MountPoint),
                                  Markup.Escape(mount.FileSystem));

        if(Console.IsInputRedirected)
        {
            AaruLogging.Error(UI.Device_is_mounted_and_input_is_not_interactive_aborting);

            return ErrorNumber.Busy;
        }

        if(!AnsiConsole.Confirm($"[italic]{UI.Do_you_want_to_unmount_them_and_continue_dumping_Q}[/]"))
        {
            AaruLogging.Error(UI.Dump_aborted_device_is_mounted);

            return ErrorNumber.Busy;
        }

        string failedMount = null;
        string failedError = null;

        Core.Spectre.ProgressSingleSpinner(ctx =>
        {
            ProgressTask task = ctx.AddTask("").IsIndeterminate();

            foreach(Devices.Linux.MountEntry mount in mounts)
            {
                task.Description = string.Format(UI.Unmounting_0, Markup.Escape(mount.MountPoint));

                if(Devices.Linux.Mounts.Unmount(mount, out string error)) continue;

                failedMount = mount.MountPoint;
                failedError = error;

                return;
            }
        });

        if(failedMount is not null)
        {
            AaruLogging.Error(UI.Could_not_unmount_0_1, Markup.Escape(failedMount), Markup.Escape(failedError ?? ""));

            return ErrorNumber.Busy;
        }

        if(Devices.Linux.Mounts.GetMounts(devicePath).Count == 0) return ErrorNumber.NoError;

        AaruLogging.Error(UI.Device_is_still_mounted_aborting);

        return ErrorNumber.Busy;
    }

#region Nested type: Settings

    public class Settings : MediaFamily
    {
        [LocalizedDescription(nameof(UI.Take_metadata_from_existing_CICM_XML_sidecar))]
        [CommandOption("-x|--cicm-xml")]
        [DefaultValue(null)]
        public string CicmXml { get; init; }
        [LocalizedDescription(nameof(UI.Name_of_character_encoding_to_use))]
        [CommandOption("-e|--encoding")]
        [DefaultValue(null)]
        public string Encoding { get; init; }
        [LocalizedDescription(nameof(UI.Try_to_read_first_track_pregap))]
        [CommandOption("--first-pregap")]
        [DefaultValue(false)]
        public bool FirstPregap { get; init; }
        [LocalizedDescription(nameof(UI.Fix_audio_tracks_offset))]
        [CommandOption("--fix-offset")]
        [DefaultValue(true)]
        public bool FixOffset { get; init; }
        [LocalizedDescription(nameof(UI.Continue_dumping_whatever_happens))]
        [CommandOption("-f|--force")]
        [DefaultValue(false)]
        public bool Force { get; init; }
        [LocalizedDescription(nameof(UI.Format_of_the_output_image_as_plugin_name_or_plugin_id))]
        [CommandOption("-t|--format")]
        [DefaultValue(null)]
        public string Format { get; init; }
        [LocalizedDescription(nameof(UI.Enables_creating_Aaru_Metadata_sidecar))]
        [CommandOption("--metadata")]
        [DefaultValue(true)]
        public bool Metadata { get; init; }
        [LocalizedDescription(nameof(UI.Enables_trimming_errored_from_skipped_sectors))]
        [CommandOption("--trim")]
        [DefaultValue(true)]
        public bool Trim { get; init; }
        [LocalizedDescription(nameof(UI.Comma_separated_name_value_pairs_of_image_options))]
        [CommandOption("-O|--options")]
        [DefaultValue(null)]
        public string Options { get; init; }
        [LocalizedDescription(nameof(UI.Try_to_recover_partial_or_incorrect_data))]
        [CommandOption("--persistent")]
        [DefaultValue(false)]
        public bool Persistent { get; init; }
        [LocalizedDescription(nameof(UI.Create_or_use_resume_mapfile))]
        [CommandOption("-r|--resume")]
        [DefaultValue(true)]
        public bool Resume { get; init; }
        [LocalizedDescription(nameof(UI.How_many_retry_passes_to_do))]
        [CommandOption("-p|--retry-passes")]
        [DefaultValue(null)]
        public int? RetryPasses { get; init; }
        [LocalizedDescription(nameof(UI.Maximum_retry_passes_when_deciding_automatically))]
        [CommandOption("--max-retry-passes")]
        [DefaultValue((int)Dump.DEFAULT_MAX_RETRY_PASSES)]
        public int MaxRetryPasses { get; init; }
        [LocalizedDescription(nameof(UI.Most_minutes_of_drive_time_per_recovered_sector))]
        [CommandOption("--retry-minutes-per-sector")]
        [DefaultValue((int)Dump.DEFAULT_RETRY_MINUTES_PER_SECTOR)]
        public int RetryMinutesPerSector { get; init; }
        [LocalizedDescription(nameof(UI.When_an_unreadable_sector_is_found_skip_this_many_sectors))]
        [CommandOption("-k|--skip")]
        [DefaultValue(512)]
        public int Skip { get; init; }
        [LocalizedDescription(nameof(UI.Stop_media_dump_on_first_error))]
        [CommandOption("-s|--stop-on-error")]
        [DefaultValue(false)]
        public bool StopOnError { get; init; }
        [LocalizedDescription(nameof(UI.Subchannel_to_dump_help))]
        [CommandOption("--subchannel")]
        [DefaultValue("any")]
        public string Subchannel { get; init; }
        [LocalizedDescription(nameof(UI.Speed_to_dump))]
        [CommandOption("--speed")]
        [DefaultValue(0)]
        public int Speed { get; init; }
        [LocalizedDescription(nameof(UI.Do_not_store_paths_and_serial_numbers_in_log_or_metadata))]
        [CommandOption("--private")]
        [DefaultValue(false)]
        public bool Private { get; init; }
        [LocalizedDescription(nameof(UI.Fix_subchannel_position_help))]
        [CommandOption("--fix-subchannel-position")]
        [DefaultValue(true)]
        public bool FixSubchannelPosition { get; init; }
        [LocalizedDescription(nameof(UI.Retry_subchannel_help))]
        [CommandOption("--retry-subchannel")]
        [DefaultValue(true)]
        public bool RetrySubchannel { get; init; }
        [LocalizedDescription(nameof(UI.Fix_subchannel_help))]
        [CommandOption("--fix-subchannel")]
        [DefaultValue(false)]
        public bool FixSubchannel { get; init; }
        [LocalizedDescription(nameof(UI.Fix_subchannel_crc_help))]
        [CommandOption("--fix-subchannel-crc")]
        [DefaultValue(false)]
        public bool FixSubchannelCrc { get; init; }
        [LocalizedDescription(nameof(UI.Generate_subchannels_dump_help))]
        [CommandOption("--generate-subchannels")]
        [DefaultValue(false)]
        public bool GenerateSubchannels { get; init; }
        [LocalizedDescription(nameof(UI.Skip_CDi_Ready_hole_help))]
        [CommandOption("--skip-cdiready-hole")]
        [DefaultValue(true)]
        public bool SkipCdiReadyHole { get; init; }
        [LocalizedDescription(nameof(UI.Eject_media_after_dump_finishes))]
        [CommandOption("--eject")]
        [DefaultValue(false)]
        public bool Eject { get; init; }
        [LocalizedDescription(nameof(UI.Maximum_number_of_blocks_to_read_at_once))]
        [CommandOption("--max-blocks")]
        [DefaultValue(64)]
        public int MaxBlocks { get; init; }
        [LocalizedDescription(nameof(UI.OS_buffered_reads_help))]
        [CommandOption("--use-buffered-reads")]
        [DefaultValue(true)]
        public bool UseBufferedReads { get; init; }
        [LocalizedDescription(nameof(UI.Store_encrypted_data_as_is))]
        [CommandOption("--store-encrypted")]
        [DefaultValue(true)]
        public bool StoreEncrypted { get; init; }
        [LocalizedDescription(nameof(UI.Bypass_Wii_decryption_help))]
        [CommandOption("--bypass-wii-decryption")]
        [DefaultValue(false)]
        public bool BypassWiiDecryption { get; init; }
        [LocalizedDescription(nameof(UI.Try_to_read_the_title_keys_from_CSS_DVDs))]
        [CommandOption("--title-keys")]
        [DefaultValue(true)]
        public bool TitleKeys { get; init; }
        [LocalizedDescription(nameof(UI.How_many_CDRW_run_out_sectors_to_ignore_and_regenerate))]
        [CommandOption("--ignore-cdr-runouts")]
        [DefaultValue(10)]
        public int IgnoreCdrRunOuts { get; init; }
        [LocalizedDescription(nameof(UI.Create_graph_of_dumped_media))]
        [CommandOption("-g|--create-graph")]
        [DefaultValue(true)]
        public bool CreateGraph { get; init; }
        [LocalizedDescription(nameof(UI.Dump_graph_dimensions_argument_help))]
        [CommandOption("--dimensions")]
        [DefaultValue(1080)]
        public int Dimensions { get; init; }
        [LocalizedDescription(nameof(UI.Take_metadata_from_existing_Aaru_sidecar))]
        [CommandOption("--aaru-metadata")]
        [DefaultValue(null)]
        public string AaruMetadata { get; init; }
        [LocalizedDescription(nameof(UI.Paranoia_help))]
        [CommandOption("--paranoia")]
        [DefaultValue(false)]
        public bool Paranoia { get; init; }
        [LocalizedDescription(nameof(UI.C2_repair_help))]
        [CommandOption("--c2-repair")]
        [DefaultValue(true)]
        public bool C2Repair { get; init; }
        [LocalizedDescription(nameof(UI.Measure_DPM_after_dumping))]
        [CommandOption("--dpm")]
        [DefaultValue(true)]
        public bool Dpm { get; init; }
        [LocalizedDescription(nameof(UI.Dump_CD_Text_help))]
        [CommandOption("--cd-text")]
        [DefaultValue(true)]
        public bool CdText { get; init; }
        [LocalizedDescription(nameof(UI.Play_sound_when_finished))]
        [CommandOption("--sound")]
        [DefaultValue(true)]
        public bool Sound { get; init; }
        [LocalizedDescription(nameof(UI.Reread_verify_help))]
        [CommandOption("--reread-verify")]
        [DefaultValue(false)]
        public bool RereadVerify { get; init; }
        [LocalizedDescription(nameof(UI.Cure_paranoia_help))]
        [CommandOption("--cure-paranoia")]
        [DefaultValue(false)]
        public bool CureParanoia { get; init; }
        [LocalizedDescription(nameof(UI.Raw_dumping_experimental_help))]
        [CommandOption("--raw")]
        [DefaultValue(false)]
        public bool Raw { get; init; }
        [LocalizedDescription(nameof(UI.Dump_drive_help))]
        [DefaultValue(-1)]
        [CommandOption("--drive")]
        public int Drive { get; init; }
        [LocalizedDescription(nameof(UI.Dump_first_track_help))]
        [DefaultValue(0)]
        [CommandOption("--first-track")]
        public int FirstTrack { get; init; }
        [LocalizedDescription(nameof(UI.Dump_last_track_help))]
        [DefaultValue(-1)]
        [CommandOption("--last-track")]
        public int LastTrack { get; init; }
        [LocalizedDescription(nameof(UI.Dump_heads_help))]
        [DefaultValue(0)]
        [CommandOption("--heads")]
        public int Heads { get; init; }
        [LocalizedDescription(nameof(UI.Dump_drive_manufacturer_help))]
        [DefaultValue(null)]
        [CommandOption("--drive-manufacturer")]
        public string DriveManufacturer { get; init; }
        [LocalizedDescription(nameof(UI.Dump_drive_model_help))]
        [DefaultValue(null)]
        [CommandOption("--drive-model")]
        public string DriveModel { get; init; }
        [LocalizedDescription(nameof(UI.Dump_drive_serial_help))]
        [DefaultValue(null)]
        [CommandOption("--drive-serial")]
        public string DriveSerial { get; init; }
        [LocalizedDescription(nameof(UI.Drive_type_help))]
        [DefaultValue(null)]
        [CommandOption("--drive-type")]
        public string DriveType { get; init; }
        [LocalizedDescription(nameof(UI.Dump_decode_bitstreams_help))]
        [DefaultValue(true)]
        [CommandOption("--decode-bitstreams")]
        public bool DecodeBitstreams { get; init; }
        [LocalizedDescription(nameof(UI.Dump_decode_sectors_help))]
        [DefaultValue(true)]
        [CommandOption("--decode-sectors")]
        public bool DecodeSectors { get; init; }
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
        [LocalizedDescription(nameof(UI.Dump_revolutions_help))]
        [DefaultValue(5)]
        [CommandOption("--revolutions")]
        public int Revolutions { get; init; }
        [LocalizedDescription(nameof(UI.Dump_step_help))]
        [DefaultValue(FloppyStepping.Auto)]
        [CommandOption("--step")]
        public FloppyStepping Step { get; init; }
        [LocalizedDescription(nameof(UI.Dump_density_help))]
        [DefaultValue(FloppyDensityLine.Auto)]
        [CommandOption("--density")]
        public FloppyDensityLine Density { get; init; }
        [LocalizedDescription(nameof(UI.Dump_packed_help))]
        [DefaultValue(FloppyFluxPacking.Auto)]
        [CommandOption("--packed")]
        public FloppyFluxPacking Packed { get; init; }
        [LocalizedDescription(nameof(UI.Dump_tries_help))]
        [DefaultValue(3)]
        [CommandOption("--tries")]
        public int Tries { get; init; }
        [LocalizedDescription(nameof(UI.Device_path))]
        [CommandArgument(0, "<device-path>")]
        public string DevicePath { get; init; }
        [LocalizedDescription(nameof(UI.Output_image_path_Dump_help))]
        [CommandArgument(1, "<output-path>")]
        public string OutputPath { get; init; }
        [LocalizedDescription(nameof(UI.Start_reverse_error_retry))]
        [CommandOption("--start-reverse")]
        public bool StartReverse { get; init; }
        [LocalizedDescription(nameof(UI.Add_error_recovery))]
        [DefaultValue(0)]
        [CommandOption("--error-recovery")]
        public int ErrorRecovery { get; set; }
        [LocalizedDescription(nameof(UI.Help_hyperspeed))]
        [DefaultValue(false)]
        [CommandOption("--hyper-speed")]
        public bool HyperSpeed { get; set; }
        [LocalizedDescription(nameof(UI.Help_ludicrousspeed))]
        [DefaultValue(false)]
        [CommandOption("--ludicrous-speed")]
        public bool LudicrousSpeed { get; set; }
        [LocalizedDescription(nameof(UI.Help_Leadout))]
        [DefaultValue(false)]
        [CommandOption("--lead-out")]
        public bool LeadOut { get; set; }
        [Description("Skip retrying sectors from 800 to 10000, that are typically used by SafeDisc protection")]
        [DefaultValue(false)]
        [CommandOption("--skip-safedisc")]
        public bool SkipSafeDisc { get; set; }
        [LocalizedDescription(nameof(UI.Help_No_retry_sectors))]
        [CommandOption("--no-retry-sectors")]
        public string NoRetrySectors { get; init; }
    }

#endregion
}