// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : ExtractFiles.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Commands.
//
// --[ Description ] ----------------------------------------------------------
//
//     Implements the 'extract' command.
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
using System.Buffers.Binary;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Core;
using Aaru.Core.Graphics;
using Aaru.Core.Media;
using Aaru.Decoders.CD;
using Aaru.Localization;
using Aaru.Logging;
using JetBrains.Annotations;
using Sentry;
using Spectre.Console;
using Spectre.Console.Cli;
using FileAttributes = Aaru.CommonTypes.Structs.FileAttributes;

namespace Aaru.Commands.Filesystem;

sealed class ExtractFilesCommand : Command<ExtractFilesCommand.Settings>
{
    const long   BUFFER_SIZE               = 16777216;
    const string MODULE_NAME               = "Extract-Files command";
    const string AUDIO_DIRECTORY           = "Audio";
    const uint   AUDIO_SECTOR_SIZE         = 2352;
    const uint   AUDIO_SECTORS_CHUNK       = 256;
    const int    WAV_HEADER_SIZE           = 44;
    const int    CD_FRAMES_PER_SECOND      = 75;
    const int    CD_SAMPLE_RATE            = 44100;
    const int    VIDEO_KEYFRAME_INTERVAL   = 150;
    const int    SUBCHANNEL_DATA_MIN_PACKS = 16;

    const string VIDEONOW_FILE             = "VideoNow.avi";
    const int    VIDEONOW_ASPECT_WIDTH     = 4;
    const int    VIDEONOW_ASPECT_HEIGHT    = 3;
    const uint   VIDEONOW_IDENTIFY_SECTORS = 20;

    // De-interleaving a pack needs the packs that follow it, that come from the next sectors
    const uint GRAPHICS_LOOKAHEAD_SECTORS =
        (CdGraphics.INTERLEAVE_DEPTH + CdGraphics.PACKS_PER_SECTOR - 1) / CdGraphics.PACKS_PER_SECTOR;

    protected override int Execute(CommandContext context, Settings settings, CancellationToken cancellationToken)
    {
        MainClass.PrintCopyright();

        Statistics.AddCommand("extract-files");

        AaruLogging.Debug(MODULE_NAME, "--debug={0}",    settings.Debug);
        AaruLogging.Debug(MODULE_NAME, "--encoding={0}", Markup.Escape(settings.Encoding  ?? ""));
        AaruLogging.Debug(MODULE_NAME, "--input={0}",    Markup.Escape(settings.ImagePath ?? ""));
        AaruLogging.Debug(MODULE_NAME, "--options={0}",  Markup.Escape(settings.Options   ?? ""));
        AaruLogging.Debug(MODULE_NAME, "--output={0}",   Markup.Escape(settings.OutputDir ?? ""));
        AaruLogging.Debug(MODULE_NAME, "--overwrite={0}", settings.Overwrite);
        AaruLogging.Debug(MODULE_NAME, "--verbose={0}",  settings.Verbose);
        AaruLogging.Debug(MODULE_NAME, "--volume={0}",   settings.Volume?.ToString() ?? "all");
        AaruLogging.Debug(MODULE_NAME, "--xattrs={0}",   settings.Xattrs);

        IFilter inputFilter = null;

        Core.Spectre.ProgressSingleSpinner(ctx =>
        {
            ctx.AddTask(UI.Identifying_file_filter).IsIndeterminate();
            inputFilter = PluginRegister.Singleton.GetFilter(settings.ImagePath);
        });

        Dictionary<string, string> parsedOptions = Options.Parse(settings.Options);
        AaruLogging.Debug(MODULE_NAME, UI.Parsed_options);

        foreach(KeyValuePair<string, string> parsedOption in parsedOptions)
            AaruLogging.Debug(MODULE_NAME, "{0} = {1}", parsedOption.Key, parsedOption.Value);

        parsedOptions.Add("debug", settings.Debug.ToString());

        if(inputFilter == null)
        {
            AaruLogging.Error(UI.Cannot_open_specified_file);

            return (int)ErrorNumber.CannotOpenFile;
        }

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

        PluginRegister plugins = PluginRegister.Singleton;

        try
        {
            IMediaImage imageFormat = null;
            IBaseImage  baseImage   = null;

            Core.Spectre.ProgressSingleSpinner(ctx =>
            {
                ctx.AddTask(UI.Identifying_image_format).IsIndeterminate();
                baseImage   = ImageFormat.Detect(inputFilter);
                imageFormat = baseImage as IMediaImage;
            });

            if(baseImage == null)
            {
                AaruLogging.WriteLine(UI.Image_format_not_identified_not_proceeding_with_file_extraction);

                return (int)ErrorNumber.UnrecognizedFormat;
            }

            if(baseImage is IFluxImage and not IMediaImage)
            {
                AaruLogging.Error(UI.Command_does_not_support_flux_images);

                return (int)ErrorNumber.NotSupported;
            }

            if(imageFormat == null)
            {
                AaruLogging.WriteLine(UI.Command_not_supported_for_this_image_type);

                return (int)ErrorNumber.InvalidArgument;
            }

            if(settings.Verbose)
                AaruLogging.Verbose(UI.Image_format_identified_by_0_1, Markup.Escape(imageFormat.Name), imageFormat.Id);
            else
                AaruLogging.WriteLine(UI.Image_format_identified_by_0, Markup.Escape(imageFormat.Name));

            if(settings.OutputDir == null)
            {
                AaruLogging.WriteLine(UI.Output_directory_missing);

                return (int)ErrorNumber.MissingArgument;
            }

            // Even when overwriting, an existing file or symbolic link is never replaced by the output directory
            if(SymbolicLink.IsSymbolicLink(settings.OutputDir) ||
               File.Exists(settings.OutputDir)                 ||
               Directory.Exists(settings.OutputDir) && !settings.Overwrite)
            {
                AaruLogging.Error(UI.Destination_exists_aborting);

                return (int)ErrorNumber.FileExists;
            }

            Directory.CreateDirectory(settings.OutputDir);

            try
            {
                ErrorNumber opened = ErrorNumber.NoData;

                Core.Spectre.ProgressSingleSpinner(ctx =>
                {
                    ctx.AddTask(UI.Invoke_Opening_image_file).IsIndeterminate();
                    opened = imageFormat.Open(inputFilter);
                });

                if(opened != ErrorNumber.NoError)
                {
                    AaruLogging.WriteLine(UI.Unable_to_open_image_format);
                    AaruLogging.WriteLine(Localization.Core.Error_0, opened);

                    return (int)opened;
                }

                AaruLogging.Debug(MODULE_NAME, UI.Correctly_opened_image_file);

                AaruLogging.Debug(MODULE_NAME, UI.Image_without_headers_is_0_bytes, imageFormat.Info.ImageSize);

                AaruLogging.Debug(MODULE_NAME, UI.Image_has_0_sectors, imageFormat.Info.Sectors);

                AaruLogging.Debug(MODULE_NAME, UI.Image_identifies_media_type_as_0, imageFormat.Info.MediaType);

                Statistics.AddMediaFormat(imageFormat.Format);
                Statistics.AddMedia(imageFormat.Info.MediaType, false);
                Statistics.AddFilter(inputFilter.Name);
            }
            catch(Exception ex)
            {
                AaruLogging.Error(UI.Unable_to_open_image_format);
                AaruLogging.Error(Localization.Core.Error_0, ex.Message);
                AaruLogging.Exception(ex, ex.Message);

                return (int)ErrorNumber.CannotOpenFormat;
            }

            List<Partition> partitions = null;

            Core.Spectre.ProgressSingleSpinner(ctx =>
            {
                ctx.AddTask(UI.Enumerating_partitions).IsIndeterminate();
                partitions = Core.Partitions.GetAll(imageFormat);
            });

            Core.Partitions.AddSchemesToStats(partitions);

            if(partitions.Count == 0)
            {
                AaruLogging.Debug(MODULE_NAME, UI.No_partitions_found);

                partitions.Add(new Partition
                {
                    Description = Localization.Core.Whole_device,
                    Length      = imageFormat.Info.Sectors,
                    Offset      = 0,
                    Size        = imageFormat.Info.SectorSize * imageFormat.Info.Sectors,
                    Sequence    = 1,
                    Start       = 0
                });
            }

            AaruLogging.WriteLine(UI._0_partitions_found, partitions.Count);

            var volumeCounter = 0;

            // Output directories already used in this run, so volumes sharing a name, such as the sessions of a
            // multisession disc, are not extracted on top of each other.
            var usedVolumeDirectories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for(var i = 0; i < partitions.Count; i++)
            {
                // Skip partitions if we've already found and processed the requested volume
                if(settings.Volume.HasValue && volumeCounter > settings.Volume.Value) break;

                List<string> idPlugins = null;

                Core.Spectre.ProgressSingleSpinner(ctx =>
                {
                    ctx.AddTask(UI.Identifying_filesystems_on_partition).IsIndeterminate();
                    Core.Filesystems.Identify(imageFormat, out idPlugins, partitions[i]);
                });

                if(idPlugins.Count == 0)
                {
                    if(!settings.Volume.HasValue)
                    {
                        AaruLogging.WriteLine();
                        AaruLogging.WriteLine($"[bold]{string.Format(UI.Partition_0, partitions[i].Sequence)}[/]");
                        AaruLogging.WriteLine(UI.Filesystem_not_identified);
                    }
                }
                else
                {
                    ErrorNumber error = ErrorNumber.InvalidArgument;

                    // Enumerate all readable filesystem plugins identified on this partition. Each one
                    // counts as a distinct volume for the purposes of --volume selection. This is needed
                    // for images where a single partition hosts multiple overlapping filesystems
                    // (e.g. an ISO9660 + UDF bridge disc, HFS wrapper over HFS+, etc.).
                    var readablePlugins = new List<(string Name, IReadOnlyFilesystem Fs)>();

                    foreach(string pluginName in idPlugins)
                    {
                        if(!plugins.ReadOnlyFilesystems.TryGetValue(pluginName, out IReadOnlyFilesystem fs)) continue;
                        if(fs is null) continue;

                        readablePlugins.Add((pluginName, fs));
                    }

                    if(readablePlugins.Count == 0)
                    {
                        if(!settings.Volume.HasValue)
                        {
                            AaruLogging.WriteLine();
                            AaruLogging.WriteLine($"[bold]{string.Format(UI.Partition_0, partitions[i].Sequence)}[/]");
                            AaruLogging.WriteLine(UI.Filesystem_contents_cannot_be_extracted);
                        }

                        continue;
                    }

                    var printedPartitionHeader = false;

                    foreach((_, IReadOnlyFilesystem fs) in readablePlugins)
                    {
                        int currentVolume = volumeCounter;

                        // Advance the counter so each readable filesystem occupies its own volume slot.
                        volumeCounter++;

                        if(settings.Volume.HasValue && settings.Volume.Value != currentVolume) continue;

                        if(!printedPartitionHeader)
                        {
                            AaruLogging.WriteLine();
                            AaruLogging.WriteLine($"[bold]{string.Format(UI.Partition_0, partitions[i].Sequence)}[/]");

                            if(readablePlugins.Count > 1)
                            {
                                AaruLogging.WriteLine($"[italic]{
                                    string.Format(UI.Identified_by_0_plugins, readablePlugins.Count)}[/]");
                            }

                            printedPartitionHeader = true;
                        }

                        AaruLogging.WriteLine(readablePlugins.Count > 1
                                                  ? $"[bold]{string.Format(UI.As_identified_by_0, fs.Name)}[/]"
                                                  : $"[bold]{string.Format(UI.Identified_by_0,    fs.Name)}[/]");

                        Core.Spectre.ProgressSingleSpinner(ctx =>
                        {
                            ctx.AddTask(UI.Mounting_filesystem).IsIndeterminate();

                            error = fs.Mount(imageFormat,
                                             partitions[i],
                                             encodingClass,
                                             parsedOptions,
                                             settings.Namespace);
                        });

                        if(error == ErrorNumber.NoError)
                        {
                            string volumeName = string.IsNullOrEmpty(fs.Metadata.VolumeName)
                                                    ? "NO NAME"
                                                    : fs.Metadata.VolumeName;

                            volumeName = volumeName.Replace('/', '_').Replace('\\', '_');

                            string uniqueVolumeName = volumeName;

                            for(var suffix = 2;
                                !usedVolumeDirectories.Add(Path.Combine(fs.Metadata.Type, uniqueVolumeName));
                                suffix++)
                                uniqueVolumeName = $"{volumeName} ({suffix})";

                            volumeName = uniqueVolumeName;

                            ExtractFilesInDir("/",
                                              fs,
                                              volumeName,
                                              settings.OutputDir,
                                              settings.Xattrs,
                                              settings.Overwrite);

                            Statistics.AddFilesystem(fs.Metadata.Type);
                        }
                        else
                            AaruLogging.Error(UI.Unable_to_mount_volume_error_0, error.ToString());

                        // Targeting a single volume: stop once it has been processed.
                        if(settings.Volume.HasValue) break;
                    }
                }
            }

            if(settings.Volume.HasValue && settings.Volume.Value >= volumeCounter)
            {
                AaruLogging.Error(UI.Volume_number_0_not_found_only_1_volumes_found,
                                  settings.Volume.Value,
                                  volumeCounter);
            }

            // Audio tracks are not part of any volume, so they are only extracted when no volume was requested
            if(!settings.Volume.HasValue && imageFormat is IOpticalMediaImage opticalImage)
                ExtractAudioTracks(opticalImage, settings.OutputDir, settings.Overwrite);
        }
        catch(Exception ex)
        {
            AaruLogging.Error(string.Format(UI.Error_reading_file_0, Markup.Escape(ex.Message)));
            AaruLogging.Exception(ex, UI.Error_reading_file_0, ex.Message);

            return (int)ErrorNumber.UnexpectedException;
        }

        return (int)ErrorNumber.NoError;
    }

    static void ExtractFilesInDir(string path, [NotNull] IReadOnlyFilesystem fs, string volumeName, string outputDir,
                                  bool   doXattrs, bool overwrite)
    {
        if(path.StartsWith('/')) path = path[1..];

        ErrorNumber error = fs.OpenDir(path, out IDirNode node);

        if(error != ErrorNumber.NoError)
        {
            AaruLogging.Error(UI.Error_0_reading_directory_1, error.ToString(), path);

            return;
        }

        while(fs.ReadDir(node, out string entry) == ErrorNumber.NoError && entry is not null)
        {
            //    Core.Spectre.ProgressSingleSpinner(ctx =>
            //  {
            //    ctx.AddTask(UI.Retrieving_file_information).IsIndeterminate();
            error = fs.Stat(path + "/" + entry, out FileEntryInfo stat);

            // });

            if(error == ErrorNumber.NoError)
            {
                string outputPath;

                if(stat.Attributes.HasFlag(FileAttributes.Directory))
                {
                    outputPath = Path.Combine(outputDir, fs.Metadata.Type, volumeName, path, entry);

                    if(RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                    {
                        outputPath = outputPath.Replace('<', '\uFF1C')
                                               .Replace('>',  '\uFF1E')
                                               .Replace(':',  '\uFF1A')
                                               .Replace('\"', '\uFF02')
                                               .Replace('|',  '\uFF5C')
                                               .Replace('?',  '\uFF1F')
                                               .Replace('*',  '\uFF0A')
                                               .Replace('/',  '\\');
                    }

                    // Never follow a symbolic link created earlier, or files could be written outside the output
                    if(SymbolicLink.IsSymbolicLink(outputPath))
                    {
                        AaruLogging.Error(UI.Output_directory_0_is_a_symbolic_link_skipping, Markup.Escape(outputPath));

                        continue;
                    }

                    // A file left by an earlier extraction where a directory is now needed
                    if(overwrite && File.Exists(outputPath) && !PrepareOutputFile(outputPath, true)) continue;

                    Directory.CreateDirectory(outputPath);

                    AaruLogging.WriteLine(UI.Created_subdirectory_at_0, Markup.Escape(outputPath));

                    ExtractFilesInDir(path + "/" + entry, fs, volumeName, outputDir, doXattrs, overwrite);

                    var di = new DirectoryInfo(outputPath);

                    try
                    {
                        if(stat.CreationTimeUtc.HasValue) di.CreationTimeUtc = stat.CreationTimeUtc.Value;
                    }
                    catch(Exception ex)
                    {
                        SentrySdk.CaptureException(ex);
                    }

                    try
                    {
                        if(stat.LastWriteTimeUtc.HasValue) di.LastWriteTimeUtc = stat.LastWriteTimeUtc.Value;
                    }
                    catch(Exception ex)
                    {
                        SentrySdk.CaptureException(ex);
                    }

                    try
                    {
                        if(stat.AccessTimeUtc.HasValue) di.LastAccessTimeUtc = stat.AccessTimeUtc.Value;
                    }
                    catch(Exception ex)
                    {
                        SentrySdk.CaptureException(ex);
                    }

                    continue;
                }

                if(stat.Attributes.HasFlag(FileAttributes.Symlink))
                {
                    ExtractSymbolicLink(path, entry, fs, volumeName, outputDir, overwrite);

                    continue;
                }

                FileStream outputFile;

                if(doXattrs)
                {
                    //          Core.Spectre.ProgressSingleSpinner(ctx =>
                    //        {
                    //          ctx.AddTask(UI.Listing_extended_attributes).IsIndeterminate();
                    error = fs.ListXAttr(path + "/" + entry, out List<string> xattrs);

                    //    });

                    if(error == ErrorNumber.NoError)
                    {
                        foreach(string xattr in xattrs)
                        {
                            byte[] xattrBuf = [];

                            Core.Spectre.ProgressSingleSpinner(ctx =>
                            {
                                ctx.AddTask(UI.Reading_extended_attribute).IsIndeterminate();
                                error = fs.GetXattr(path + "/" + entry, xattr, ref xattrBuf);
                            });

                            if(error != ErrorNumber.NoError) continue;

                            outputPath = Path.Combine(outputDir, fs.Metadata.Type, volumeName, ".xattrs", path, xattr);

                            if(RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                            {
                                outputPath = outputPath.Replace('<', '\uFF1C')
                                                       .Replace('>',  '\uFF1E')
                                                       .Replace(':',  '\uFF1A')
                                                       .Replace('\"', '\uFF02')
                                                       .Replace('|',  '\uFF5C')
                                                       .Replace('?',  '\uFF1F')
                                                       .Replace('*',  '\uFF0A')
                                                       .Replace('/',  '\\');
                            }

                            Directory.CreateDirectory(outputPath);

                            outputPath = RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
                                             ? Path.Combine(outputPath,
                                                            entry.Replace('/', '\uFF0F').Replace('\\', '\uFF3C'))
                                             : Path.Combine(outputPath, entry);

                            if(RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                            {
                                outputPath = outputPath.Replace('<', '\uFF1C')
                                                       .Replace('>',  '\uFF1E')
                                                       .Replace(':',  '\uFF1A')
                                                       .Replace('\"', '\uFF02')
                                                       .Replace('|',  '\uFF5C')
                                                       .Replace('?',  '\uFF1F')
                                                       .Replace('*',  '\uFF0A')
                                                       .Replace('/',  '\\');
                            }

                            if(PrepareOutputFile(outputPath, overwrite))
                            {
                                Core.Spectre.ProgressSingleSpinner(ctx =>
                                {
                                    ctx.AddTask(UI.Writing_extended_attribute).IsIndeterminate();

                                    outputFile = new FileStream(outputPath,
                                                                FileMode.CreateNew,
                                                                FileAccess.ReadWrite,
                                                                FileShare.None);

                                    outputFile.Write(xattrBuf, 0, xattrBuf.Length);
                                    outputFile.Close();
                                });

                                var fi = new FileInfo(outputPath);

                                try
                                {
                                    if(stat.CreationTimeUtc.HasValue) fi.CreationTimeUtc = stat.CreationTimeUtc.Value;
                                }
                                catch(Exception ex)
                                {
                                    SentrySdk.CaptureException(ex);
                                }

                                try
                                {
                                    if(stat.LastWriteTimeUtc.HasValue)
                                        fi.LastWriteTimeUtc = stat.LastWriteTimeUtc.Value;
                                }
                                catch(Exception ex)
                                {
                                    SentrySdk.CaptureException(ex);
                                }

                                try
                                {
                                    if(stat.AccessTimeUtc.HasValue) fi.LastAccessTimeUtc = stat.AccessTimeUtc.Value;
                                }
                                catch(Exception ex)
                                {
                                    SentrySdk.CaptureException(ex);
                                }

                                AaruLogging.WriteLine(UI.Written_0_bytes_of_xattr_1_from_file_2_to_3,
                                                      xattrBuf.Length,
                                                      xattr,
                                                      entry,
                                                      outputPath);
                            }
                            else if(!overwrite)
                                AaruLogging.Error(UI.Cannot_write_xattr_0_for_1_output_exists, xattr, entry);
                        }
                    }
                }

                outputPath = Path.Combine(outputDir, fs.Metadata.Type, volumeName, path);

                if(RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                {
                    outputPath = outputPath.Replace('<', '\uFF1C')
                                           .Replace('>',  '\uFF1E')
                                           .Replace(':',  '\uFF1A')
                                           .Replace('\"', '\uFF02')
                                           .Replace('|',  '\uFF5C')
                                           .Replace('?',  '\uFF1F')
                                           .Replace('*',  '\uFF0A')
                                           .Replace('/',  '\\');
                }

                Directory.CreateDirectory(outputPath);

                outputPath = RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
                                 ? Path.Combine(outputPath, entry.Replace('/', '\uFF0F').Replace('\\', '\uFF3C'))
                                 : Path.Combine(outputPath, entry);

                if(RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                {
                    outputPath = outputPath.Replace('<', '\uFF1C')
                                           .Replace('>',  '\uFF1E')
                                           .Replace(':',  '\uFF1A')
                                           .Replace('\"', '\uFF02')
                                           .Replace('|',  '\uFF5C')
                                           .Replace('?',  '\uFF1F')
                                           .Replace('*',  '\uFF0A')
                                           .Replace('/',  '\\');
                }

                if(PrepareOutputFile(outputPath, overwrite))
                {
                    long position = 0;

                    outputFile = new FileStream(outputPath, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);

                    AnsiConsole.Progress()
                               .AutoClear(true)
                               .HideCompleted(true)
                               .Columns(new TaskDescriptionColumn(), new ProgressBarColumn(), new PercentageColumn())
                               .Start(ctx =>
                                {
                                    ProgressTask task =
                                        ctx.AddTask(string.Format(UI.Reading_file_0, Markup.Escape(entry)));

                                    task.MaxValue = stat.Length;
                                    var outBuf = new byte[BUFFER_SIZE];
                                    error = fs.OpenFile(path + "/" + entry, out IFileNode fileNode);

                                    if(error == ErrorNumber.NoError)
                                    {
                                        while(position < stat.Length)
                                        {
                                            long bytesToRead;

                                            if(stat.Length - position > BUFFER_SIZE)
                                                bytesToRead = BUFFER_SIZE;
                                            else
                                                bytesToRead = stat.Length - position;

                                            error = fs.ReadFile(fileNode, bytesToRead, outBuf, out long bytesRead);

                                            if(error == ErrorNumber.NoError)
                                                outputFile.Write(outBuf, 0, (int)bytesRead);
                                            else
                                            {
                                                AaruLogging.Error(UI.Error_0_reading_file_1, error, entry);

                                                break;
                                            }

                                            position += bytesToRead;
                                            task.Increment(bytesToRead);
                                        }

                                        fs.CloseFile(fileNode);
                                    }
                                    else
                                        AaruLogging.Error(UI.Error_0_reading_file_1, error, entry);
                                });

                    outputFile.Close();

                    var fi = new FileInfo(outputPath);

                    try
                    {
                        if(stat.CreationTimeUtc.HasValue) fi.CreationTimeUtc = stat.CreationTimeUtc.Value;
                    }
                    catch(Exception ex)
                    {
                        SentrySdk.CaptureException(ex);
                    }

                    try
                    {
                        if(stat.LastWriteTimeUtc.HasValue) fi.LastWriteTimeUtc = stat.LastWriteTimeUtc.Value;
                    }
                    catch(Exception ex)
                    {
                        SentrySdk.CaptureException(ex);
                    }

                    try
                    {
                        if(stat.AccessTimeUtc.HasValue) fi.LastAccessTimeUtc = stat.AccessTimeUtc.Value;
                    }
                    catch(Exception ex)
                    {
                        SentrySdk.CaptureException(ex);
                    }

                    AaruLogging.WriteLine(UI.Written_0_bytes_of_file_1_to_2,
                                          position,
                                          Markup.Escape(entry),
                                          Markup.Escape(outputPath));
                }
                else if(!overwrite)
                    AaruLogging.Error(UI.Cannot_write_file_0_output_exists, Markup.Escape(entry));
            }
            else
                AaruLogging.Error(UI.Error_reading_file_0, Markup.Escape(entry));
        }

        fs.CloseDir(node);
    }

    static void ExtractSymbolicLink(string path, string entry, [NotNull] IReadOnlyFilesystem fs, string volumeName,
                                    string outputDir, bool overwrite)
    {
        string outputPath = Path.Combine(outputDir, fs.Metadata.Type, volumeName, path);

        if(RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            outputPath = outputPath.Replace('<', '\uFF1C')
                                   .Replace('>',  '\uFF1E')
                                   .Replace(':',  '\uFF1A')
                                   .Replace('\"', '\uFF02')
                                   .Replace('|',  '\uFF5C')
                                   .Replace('?',  '\uFF1F')
                                   .Replace('*',  '\uFF0A')
                                   .Replace('/',  '\\');
        }

        Directory.CreateDirectory(outputPath);

        outputPath = RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
                         ? Path.Combine(outputPath, entry.Replace('/', '\uFF0F').Replace('\\', '\uFF3C'))
                         : Path.Combine(outputPath, entry);

        if(RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            outputPath = outputPath.Replace('<', '\uFF1C')
                                   .Replace('>',  '\uFF1E')
                                   .Replace(':',  '\uFF1A')
                                   .Replace('\"', '\uFF02')
                                   .Replace('|',  '\uFF5C')
                                   .Replace('?',  '\uFF1F')
                                   .Replace('*',  '\uFF0A')
                                   .Replace('/',  '\\');
        }

        if(!PrepareOutputFile(outputPath, overwrite))
        {
            if(!overwrite) AaruLogging.Error(UI.Cannot_create_symbolic_link_0_output_exists, Markup.Escape(entry));

            return;
        }

        // Timestamps are not set, as setting them would follow the link and change its target instead
        ErrorNumber error = SymbolicLink.Extract(fs, path + "/" + entry, outputPath, out string target);

        if(error != ErrorNumber.NoError && target is null)
        {
            AaruLogging.Error(UI.Error_0_reading_symbolic_link_1, error, Markup.Escape(entry));

            return;
        }

        if(error != ErrorNumber.NoError)
        {
            AaruLogging.Error(UI.Error_0_creating_symbolic_link_1_to_2,
                              error,
                              Markup.Escape(outputPath),
                              Markup.Escape(target));

            return;
        }

        AaruLogging.WriteLine(UI.Created_symbolic_link_0_pointing_to_1,
                              Markup.Escape(outputPath),
                              Markup.Escape(target));
    }

    /// <summary>Extracts the audio tracks of an optical disc image</summary>
    /// <remarks>
    ///     Audio tracks are written as WAV files, except the ones in the second session of an Atari Jaguar CD, that
    ///     hold data and are written as raw 2352 bytes per sector files. VideoNow discs, of any kind, are written as
    ///     a single video. Tracks
    ///     with CD+G or CD+EG graphics also get their de-interleaved and corrected subchannel packs as a .cdg file, and
    ///     a video of the rendered graphics with the audio as an AVI file.
    /// </remarks>
    /// <param name="image">Optical disc image</param>
    /// <param name="outputDir">Output directory</param>
    /// <param name="overwrite">Overwrite existing files</param>
    static void ExtractAudioTracks([NotNull] IOpticalMediaImage image, string outputDir, bool overwrite)
    {
        List<Track> audioTracks = image.Tracks?.Where(static t => t.Type == TrackType.Audio).ToList() ?? [];

        if(audioTracks.Count == 0) return;

        AaruLogging.WriteLine();
        AaruLogging.WriteLine($"[bold]{UI.Title_Audio_tracks}[/]");

        // The tracks of a VideoNow disc are the chapters of a single video
        if(image.Info.MediaType == MediaType.VideoNow ||
           image.Info.MediaType is not (MediaType.VideoNowColor or MediaType.VideoNowXp) &&
           IsVideoNow(image, audioTracks))
        {
            ExtractVideoNow(image, audioTracks, outputDir, overwrite);

            return;
        }

        // Images do not tell VideoNow XP from Color discs, so it is decided from the content
        VideoNowColorVariant colorVariant = IdentifyVideoNowColor(image, audioTracks);

        if(colorVariant == VideoNowColorVariant.None &&
           image.Info.MediaType is MediaType.VideoNowColor or MediaType.VideoNowXp)
        {
            colorVariant = image.Info.MediaType == MediaType.VideoNowXp
                               ? VideoNowColorVariant.Xp
                               : VideoNowColorVariant.Color;
        }

        if(colorVariant != VideoNowColorVariant.None)
        {
            ExtractVideoNowColor(image, audioTracks, outputDir, overwrite, colorVariant);

            return;
        }

        string audioDir = Path.Combine(outputDir, AUDIO_DIRECTORY);

        // Never follow a symbolic link created earlier, or files could be written outside the output
        if(SymbolicLink.IsSymbolicLink(audioDir))
        {
            AaruLogging.Error(UI.Output_directory_0_is_a_symbolic_link_skipping, Markup.Escape(audioDir));

            return;
        }

        if(overwrite && File.Exists(audioDir) && !PrepareOutputFile(audioDir, true)) return;

        Directory.CreateDirectory(audioDir);

        bool  subchannel = image.Info.ReadableSectorTags?.Contains(SectorTagType.CdSectorSubchannel) == true;
        ulong lastSector = image.Info.Sectors - 1;

        foreach(Track track in audioTracks)
        {
            // The second session of an Atari Jaguar CD stores data in audio tracks, so it is kept as raw sectors
            bool   raw        = image.Info.MediaType == MediaType.JaguarCD && track.Session == 2;
            string trackName  = $"Track {track.Sequence:D2}.{(raw ? "bin" : "wav")}";
            string outputPath = Path.Combine(audioDir, trackName);

            if(!PrepareOutputFile(outputPath, overwrite))
            {
                if(!overwrite) AaruLogging.Error(UI.Cannot_write_track_0_output_exists, Markup.Escape(trackName));

                continue;
            }

            ulong trackSectors = track.EndSector - track.StartSector + 1;
            ulong dataLength   = trackSectors * AUDIO_SECTOR_SIZE;

            var outputFile = new FileStream(outputPath, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);

            if(!raw) outputFile.Write(WavHeader((uint)dataLength));

            var graphics = false;
            var midi     = false;

            if(subchannel && !raw)
            {
                Core.Spectre.ProgressSingleSpinner(ctx =>
                {
                    ctx.AddTask(string.Format(UI.Checking_track_0_for_graphics, track.Sequence)).IsIndeterminate();
                    DetectSubchannelData(image, track, lastSector, out graphics, out midi);
                });
            }

            string             cdgPath  = Path.Combine(audioDir, $"Track {track.Sequence:D2}.cdg");
            string             aviPath  = Path.Combine(audioDir, $"Track {track.Sequence:D2}.avi");
            string             midiPath = Path.Combine(audioDir, $"Track {track.Sequence:D2}.mid");
            FileStream         cdgFile  = graphics ? CreateTrackFile(cdgPath, overwrite) : null;
            FileStream         aviFile  = graphics ? CreateTrackFile(aviPath, overwrite) : null;
            CdGraphicsRenderer renderer = aviFile is null ? null : new CdGraphicsRenderer();
            var                palette  = new byte[CdGraphicsRenderer.PALETTE_COLORS * 3];
            var                frame    = new byte[CdGraphicsRenderer.WIDTH * CdGraphicsRenderer.HEIGHT];
            AviWriter          avi      = null;
            FileStream         midiFile = midi ? CreateTrackFile(midiPath, overwrite) : null;
            MidiFileWriter     midiWriter = midiFile is null ? null : new MidiFileWriter(midiFile);
            var                midiBytes  = new byte[CdMidi.MAX_BYTES];
            var                badMidi    = 0;

            if(renderer is not null)
            {
                renderer.GetPalette(palette);

                avi = new AviWriter(aviFile,
                                    AviVideoFormat.Rle8,
                                    CdGraphicsRenderer.WIDTH,
                                    CdGraphicsRenderer.HEIGHT,
                                    CD_FRAMES_PER_SECOND,
                                    1,
                                    CD_SAMPLE_RATE,
                                    2,
                                    16,
                                    palette,
                                    VIDEO_KEYFRAME_INTERVAL);
            }

            AnsiConsole.Progress()
                       .AutoClear(true)
                       .HideCompleted(true)
                       .Columns(new TaskDescriptionColumn(), new ProgressBarColumn(), new PercentageColumn())
                       .Start(ctx =>
                        {
                            ProgressTask task = ctx.AddTask(string.Format(UI.Reading_track_0, track.Sequence));

                            task.MaxValue = trackSectors;
                            ulong doneSectors = 0;

                            while(doneSectors < trackSectors)
                            {
                                uint sectorsToDo = trackSectors - doneSectors >= AUDIO_SECTORS_CHUNK
                                                       ? AUDIO_SECTORS_CHUNK
                                                       : (uint)(trackSectors - doneSectors);

                                ulong sectorAddress = track.StartSector + doneSectors;

                                byte[] buffer = ReadAudioSectors(image, sectorAddress, sectorsToDo, track.Sequence);

                                outputFile.Write(buffer, 0, buffer.Length);

                                if(cdgFile is not null || avi is not null || midiWriter is not null)
                                {
                                    byte[] packs = ReadGraphicsPacks(image, sectorAddress, sectorsToDo, lastSector);

                                    cdgFile?.Write(packs);

                                    if(midiWriter is not null)
                                    {
                                        badMidi += WriteMidiPacks(midiWriter,
                                                                  packs,
                                                                  (long)doneSectors * CdGraphics.PACKS_PER_SECTOR,
                                                                  midiBytes);
                                    }

                                    if(avi is not null)
                                    {
                                        for(var i = 0; i < sectorsToDo; i++)
                                        {
                                            for(var p = 0; p < CdGraphics.PACKS_PER_SECTOR; p++)
                                            {
                                                renderer.ProcessPack(packs.AsSpan((i * CdGraphics.PACKS_PER_SECTOR +
                                                                                      p) *
                                                                                  CdGraphics.PACK_SIZE,
                                                                                  CdGraphics.PACK_SIZE));
                                            }

                                            if(renderer.Dirty) renderer.GetFrame(frame);

                                            if(renderer.PaletteDirty) renderer.GetPalette(palette);

                                            avi.WriteFrame(frame,
                                                           renderer.PaletteDirty ? palette : [],
                                                           buffer.AsSpan(i * (int)AUDIO_SECTOR_SIZE,
                                                                         (int)AUDIO_SECTOR_SIZE));

                                            renderer.Dirty        = false;
                                            renderer.PaletteDirty = false;
                                        }
                                    }
                                }

                                doneSectors += sectorsToDo;
                                task.Increment(sectorsToDo);
                            }
                        });

            outputFile.Close();

            AaruLogging.WriteLine(UI.Written_0_bytes_of_track_1_to_2,
                                  dataLength,
                                  track.Sequence,
                                  Markup.Escape(outputPath));

            if(cdgFile is not null)
            {
                long cdgLength = cdgFile.Length;
                cdgFile.Close();

                AaruLogging.WriteLine(UI.Written_0_bytes_of_track_1_to_2,
                                      cdgLength,
                                      track.Sequence,
                                      Markup.Escape(cdgPath));
            }

            if(midiWriter is not null)
            {
                midiWriter.Close((long)trackSectors * CdGraphics.PACKS_PER_SECTOR);
                long midiLength = midiFile.Length;
                midiFile.Close();

                AaruLogging.WriteLine(UI.Written_0_bytes_of_track_1_to_2,
                                      midiLength,
                                      track.Sequence,
                                      Markup.Escape(midiPath));

                if(badMidi > 0)
                {
                    AaruLogging.WriteLine(UI._0_MIDI_packs_of_track_1_had_errors_and_were_skipped,
                                          badMidi,
                                          track.Sequence);
                }
            }

            if(avi is null) continue;

            avi.Close();
            long aviLength = aviFile.Length;
            aviFile.Close();

            AaruLogging.WriteLine(UI.Written_0_bytes_of_track_1_to_2,
                                  aviLength,
                                  track.Sequence,
                                  Markup.Escape(aviPath));

            if(renderer.Extended)
                AaruLogging.WriteLine(UI.Track_0_contains_CD_EG_graphics_their_video_is_experimental, track.Sequence);

            if(renderer.BadPacks > 0)
            {
                AaruLogging.WriteLine(UI._0_graphics_packs_of_track_1_had_errors_and_were_skipped,
                                      renderer.BadPacks,
                                      track.Sequence);
            }
        }
    }

    /// <summary>Reads audio sectors, retrying one by one and filling with zeros the ones that cannot be read</summary>
    /// <param name="image">Optical disc image</param>
    /// <param name="sectorAddress">First sector</param>
    /// <param name="sectors">How many sectors</param>
    /// <param name="track">Track number, for the error messages</param>
    /// <returns>2352 bytes per sector</returns>
    static byte[] ReadAudioSectors(IOpticalMediaImage image, ulong sectorAddress, uint sectors, uint track)
    {
        ErrorNumber errno = image.ReadSectors(sectorAddress, false, sectors, out byte[] buffer, out _);

        if(errno == ErrorNumber.NoError && buffer?.Length == sectors * AUDIO_SECTOR_SIZE) return buffer;

        // Retry sector by sector so a single bad sector does not blank the whole chunk
        buffer = new byte[sectors * AUDIO_SECTOR_SIZE];

        for(uint i = 0; i < sectors; i++)
        {
            errno = image.ReadSector(sectorAddress + i, false, out byte[] sector, out _);

            if(errno == ErrorNumber.NoError && sector?.Length == AUDIO_SECTOR_SIZE)
            {
                Array.Copy(sector, 0, buffer, i * AUDIO_SECTOR_SIZE, AUDIO_SECTOR_SIZE);

                continue;
            }

            AaruLogging.Error(UI.Error_0_reading_sector_1_of_track_2_filling_with_zeros,
                              errno,
                              sectorAddress + i,
                              track);
        }

        return buffer;
    }

    /// <summary>Checks the content of a disc for a black and white VideoNow stream</summary>
    /// <param name="image">Optical disc image</param>
    /// <param name="tracks">Audio tracks of the disc</param>
    /// <returns><c>true</c> if it is a black and white VideoNow disc</returns>
    static bool IsVideoNow(IOpticalMediaImage image, List<Track> tracks) =>
        VideoNowSamples(image, tracks).Any(static sample => VideoNowDecoder.Identify(sample));

    /// <summary>Checks the content of a disc for a VideoNow Color, Jr or XP stream</summary>
    /// <param name="image">Optical disc image</param>
    /// <param name="tracks">Audio tracks of the disc</param>
    /// <returns>Kind of stream found, if any</returns>
    static VideoNowColorVariant IdentifyVideoNowColor(IOpticalMediaImage image, List<Track> tracks)
    {
        foreach(byte[] sample in VideoNowSamples(image, tracks))
        {
            VideoNowColorVariant variant = VideoNowColorDecoder.Identify(sample);

            if(variant != VideoNowColorVariant.None) return variant;
        }

        return VideoNowColorVariant.None;
    }

    /// <summary>Reads some sectors from the middle of each track, longest first, to look for VideoNow streams</summary>
    /// <remarks>Some discs have long blank tracks, so more than one track is looked at.</remarks>
    /// <param name="image">Optical disc image</param>
    /// <param name="tracks">Audio tracks of the disc</param>
    /// <returns>Sector data of each track that could be read</returns>
    static IEnumerable<byte[]> VideoNowSamples(IOpticalMediaImage image, List<Track> tracks)
    {
        foreach(Track track in tracks.OrderByDescending(static t => t.EndSector - t.StartSector))
        {
            ulong length = track.EndSector - track.StartSector + 1;

            if(length < VIDEONOW_IDENTIFY_SECTORS) continue;

            ulong start = track.StartSector + (length - VIDEONOW_IDENTIFY_SECTORS) / 2;

            ErrorNumber errno = image.ReadSectors(start, false, VIDEONOW_IDENTIFY_SECTORS, out byte[] buffer, out _);

            if(errno == ErrorNumber.NoError && buffer is not null) yield return buffer;
        }
    }

    /// <summary>Extracts the video of a VideoNow Color, Jr or XP disc as a single AVI file</summary>
    /// <remarks>
    ///     Tracks are chapters of a continuous stream, frames continue from one track into the next when the image was
    ///     not corrected for the read offset. Each frame is written with its own audio.
    /// </remarks>
    /// <param name="image">Optical disc image</param>
    /// <param name="tracks">Audio tracks of the disc</param>
    /// <param name="outputDir">Output directory</param>
    /// <param name="overwrite">Overwrite an existing file</param>
    /// <param name="variant">Kind of disc</param>
    static void ExtractVideoNowColor(IOpticalMediaImage image, List<Track> tracks, string outputDir, bool overwrite,
                                     VideoNowColorVariant variant)
    {
        string     path = Path.Combine(outputDir, VIDEONOW_FILE);
        FileStream file = CreateTrackFile(path, overwrite);

        if(file is null) return;

        int samplesPerFrame = variant == VideoNowColorVariant.Xp
                                  ? VideoNowColorDecoder.XP_SAMPLES_PER_FRAME
                                  : VideoNowColorDecoder.COLOR_SAMPLES_PER_FRAME;

        var decoder = new VideoNowColorDecoder();

        var avi = new AviWriter(file,
                                AviVideoFormat.Rgb555,
                                VideoNowColorDecoder.WIDTH,
                                VideoNowColorDecoder.HEIGHT,
                                VideoNowColorDecoder.SAMPLE_RATE,
                                samplesPerFrame,
                                VideoNowColorDecoder.SAMPLE_RATE,
                                1,
                                8,
                                [],
                                VIDEO_KEYFRAME_INTERVAL,
                                VIDEONOW_ASPECT_WIDTH,
                                VIDEONOW_ASPECT_HEIGHT);

        var chapter = 0;

        foreach(Track track in tracks)
        {
            chapter++;

            AaruLogging.WriteLine(UI.Chapter_0_track_1_starts_at_2,
                                  chapter,
                                  track.Sequence,
                                  TimeSpan.FromSeconds((double)avi.Frames *
                                                       samplesPerFrame /
                                                       VideoNowColorDecoder.SAMPLE_RATE)
                                          .ToString(@"hh\:mm\:ss\.ff"));

            ulong trackSectors = track.EndSector - track.StartSector + 1;

            AnsiConsole.Progress()
                       .AutoClear(true)
                       .HideCompleted(true)
                       .Columns(new TaskDescriptionColumn(), new ProgressBarColumn(), new PercentageColumn())
                       .Start(ctx =>
                        {
                            ProgressTask task = ctx.AddTask(string.Format(UI.Reading_track_0, track.Sequence));
                            task.MaxValue = trackSectors;

                            for(ulong done = 0; done < trackSectors; done += AUDIO_SECTORS_CHUNK)
                            {
                                var sectors = (uint)Math.Min(AUDIO_SECTORS_CHUNK, trackSectors - done);

                                decoder.Process(ReadAudioSectors(image,
                                                                 track.StartSector + done,
                                                                 sectors,
                                                                 track.Sequence));

                                foreach((byte[] pixels, byte[] audio) frame in decoder.TakeFrames())
                                    avi.WriteFrame(frame.pixels, [], frame.audio);

                                task.Increment(sectors);
                            }
                        });
        }

        avi.Close();
        long length = file.Length;
        file.Close();

        AaruLogging.WriteLine(UI.Written_0_bytes_with_1_pictures_to_2, length, decoder.Pictures, Markup.Escape(path));

        if(decoder.Variant != VideoNowColorVariant.None && decoder.Variant != variant)
            AaruLogging.Debug(MODULE_NAME, "VideoNow variant {0} expected, {1} found", variant, decoder.Variant);

        if(decoder.Resyncs > 0) AaruLogging.WriteLine(UI.VideoNow_stream_lost_alignment_0_times, decoder.Resyncs);
    }

    /// <summary>Extracts the video of a black and white VideoNow disc as a single AVI file</summary>
    /// <remarks>
    ///     The tracks are chapters of a continuous stream, and frames continue from one track into the next, so all
    ///     of them are decoded in order. The video is kept in sync with the audio: a frame is written every 2940
    ///     samples, showing the last picture completed by then.
    /// </remarks>
    /// <param name="image">Optical disc image</param>
    /// <param name="tracks">Audio tracks of the disc</param>
    /// <param name="outputDir">Output directory</param>
    /// <param name="overwrite">Overwrite an existing file</param>
    static void ExtractVideoNow(IOpticalMediaImage image, List<Track> tracks, string outputDir, bool overwrite)
    {
        string     path = Path.Combine(outputDir, VIDEONOW_FILE);
        FileStream file = CreateTrackFile(path, overwrite);

        if(file is null) return;

        var decoder = new VideoNowDecoder();
        var palette = new byte[CdGraphicsRenderer.PALETTE_COLORS * 3];
        var frame   = new byte[VideoNowDecoder.WIDTH * VideoNowDecoder.HEIGHT];
        VideoNowDecoder.GetPalette(palette);

        var avi = new AviWriter(file,
                                AviVideoFormat.Rle8,
                                VideoNowDecoder.WIDTH,
                                VideoNowDecoder.HEIGHT,
                                VideoNowDecoder.FRAMES_PER_SECOND,
                                1,
                                VideoNowDecoder.SAMPLE_RATE,
                                1,
                                8,
                                palette,
                                VIDEO_KEYFRAME_INTERVAL,
                                VIDEONOW_ASPECT_WIDTH,
                                VIDEONOW_ASPECT_HEIGHT);

        Queue<(long sample, byte[] pixels)> pictures = [];
        List<byte>                          audio    = [];
        long                                written  = 0;
        long                                samples  = 0;
        var                                 chapter  = 0;

        foreach(Track track in tracks)
        {
            chapter++;

            AaruLogging.WriteLine(UI.Chapter_0_track_1_starts_at_2,
                                  chapter,
                                  track.Sequence,
                                  TimeSpan.FromSeconds((double)samples / VideoNowDecoder.SAMPLE_RATE)
                                          .ToString(@"hh\:mm\:ss\.ff"));

            ulong trackSectors = track.EndSector - track.StartSector + 1;
            samples += (long)trackSectors * AUDIO_SECTOR_SIZE / 4;

            AnsiConsole.Progress()
                       .AutoClear(true)
                       .HideCompleted(true)
                       .Columns(new TaskDescriptionColumn(), new ProgressBarColumn(), new PercentageColumn())
                       .Start(ctx =>
                        {
                            ProgressTask task = ctx.AddTask(string.Format(UI.Reading_track_0, track.Sequence));
                            task.MaxValue = trackSectors;

                            for(ulong done = 0; done < trackSectors; done += AUDIO_SECTORS_CHUNK)
                            {
                                var sectors = (uint)Math.Min(AUDIO_SECTORS_CHUNK, trackSectors - done);

                                decoder.Process(ReadAudioSectors(image,
                                                                 track.StartSector + done,
                                                                 sectors,
                                                                 track.Sequence));

                                audio.AddRange(decoder.TakeAudio());

                                foreach((long sample, byte[] pixels) picture in decoder.TakePictures())
                                    pictures.Enqueue(picture);

                                written = WriteVideoNowFrames(avi, audio, pictures, frame, written, false);
                                task.Increment(sectors);
                            }
                        });
        }

        WriteVideoNowFrames(avi, audio, pictures, frame, written, true);
        avi.Close();
        long length = file.Length;
        file.Close();

        AaruLogging.WriteLine(UI.Written_0_bytes_with_1_pictures_to_2,
                              length,
                              decoder.Pictures,
                              Markup.Escape(path));
    }

    /// <summary>Writes the frames for which all the audio is available</summary>
    /// <param name="avi">Video file</param>
    /// <param name="audio">Audio not written yet, taken from as frames are written</param>
    /// <param name="pictures">Pictures, with the audio sample when they were completed</param>
    /// <param name="frame">Picture currently shown</param>
    /// <param name="written">Audio samples written so far</param>
    /// <param name="end">Write the remaining audio too, even if it does not fill a frame</param>
    /// <returns>Audio samples written</returns>
    static long WriteVideoNowFrames(AviWriter avi, List<byte> audio, Queue<(long sample, byte[] pixels)> pictures,
                                    byte[] frame, long written, bool end)
    {
        while(audio.Count >= VideoNowDecoder.SAMPLES_PER_FRAME || end && audio.Count > 0)
        {
            int count = Math.Min(audio.Count, VideoNowDecoder.SAMPLES_PER_FRAME);

            // Show the last picture completed before the end of this frame
            while(pictures.Count > 0 && pictures.Peek().sample <= written + count)
                pictures.Dequeue().pixels.CopyTo(frame, 0);

            avi.WriteFrame(frame, [], audio.GetRange(0, count).ToArray());
            audio.RemoveRange(0, count);
            written += count;
        }

        return written;
    }

    /// <summary>Creates an output file for a track, or reports why it cannot be created</summary>
    /// <param name="path">Host path</param>
    /// <param name="overwrite">Overwrite an existing file</param>
    /// <returns>The file, or <c>null</c> if it cannot be created</returns>
    static FileStream CreateTrackFile(string path, bool overwrite)
    {
        if(PrepareOutputFile(path, overwrite))
            return new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);

        if(!overwrite) AaruLogging.Error(UI.Cannot_write_track_0_output_exists, Markup.Escape(Path.GetFileName(path)));

        return null;
    }

    /// <summary>Checks if a track contains CD+G or CD+EG graphics, or CD+MIDI data, in its R-W subchannels</summary>
    /// <remarks>Only packs with correct parity are counted, so subchannel noise is not taken as data.</remarks>
    /// <param name="image">Optical disc image</param>
    /// <param name="track">Track</param>
    /// <param name="lastSector">Last sector of the image</param>
    /// <param name="graphics">The track contains CD+G or CD+EG graphics</param>
    /// <param name="midi">The track contains CD+MIDI data</param>
    static void DetectSubchannelData(IOpticalMediaImage image, Track track, ulong lastSector, out bool graphics,
                                     out bool midi)
    {
        var   graphicsPacks = 0;
        var   midiPacks     = 0;
        ulong trackSectors  = track.EndSector - track.StartSector + 1;

        for(ulong done = 0; done < trackSectors; done += AUDIO_SECTORS_CHUNK)
        {
            var    sectors = (uint)Math.Min(AUDIO_SECTORS_CHUNK, trackSectors - done);
            byte[] packs   = ReadGraphicsPacks(image, track.StartSector + done, sectors, lastSector);

            for(var offset = 0; offset < packs.Length; offset += CdGraphics.PACK_SIZE)
            {
                ReadOnlySpan<byte> pack = packs.AsSpan(offset, CdGraphics.PACK_SIZE);

                switch(pack[0])
                {
                    case CdGraphics.MODE_TV_GRAPHICS or CdGraphics.MODE_EXTENDED_GRAPHICS
                        when CdGraphics.CheckParity(pack):
                        graphicsPacks++;

                        break;
                    case CdGraphics.MODE_MIDI when CdGraphics.CheckParity(pack):
                        midiPacks++;

                        break;
                }
            }

            if(graphicsPacks >= SUBCHANNEL_DATA_MIN_PACKS && midiPacks >= SUBCHANNEL_DATA_MIN_PACKS) break;
        }

        graphics = graphicsPacks >= SUBCHANNEL_DATA_MIN_PACKS;
        midi     = midiPacks     >= SUBCHANNEL_DATA_MIN_PACKS;
    }

    /// <summary>Adds the MIDI packs among some corrected packs to a MIDI file</summary>
    /// <param name="writer">MIDI file</param>
    /// <param name="packs">Corrected packs</param>
    /// <param name="firstPack">Number of the first pack from the start of the track</param>
    /// <param name="buffer">Buffer for the MIDI bytes of a pack</param>
    /// <returns>How many MIDI packs were left out because their errors could not be corrected</returns>
    static int WriteMidiPacks(MidiFileWriter writer, byte[] packs, long firstPack, byte[] buffer)
    {
        var bad = 0;

        for(var p = 0; p < packs.Length / CdGraphics.PACK_SIZE; p++)
        {
            ReadOnlySpan<byte> pack = packs.AsSpan(p * CdGraphics.PACK_SIZE, CdGraphics.PACK_SIZE);

            if(!CdMidi.IsMidiPack(pack)) continue;

            // A wrong byte would be a wrong note, so packs that could not be corrected are left out
            if(!CdGraphics.CheckParity(pack))
            {
                bad++;

                continue;
            }

            int count = CdMidi.GetMidiBytes(pack, buffer);
            writer.WritePack(firstPack + p, buffer.AsSpan(0, count));
        }

        return bad;
    }

    /// <summary>Reads the subchannel of some sectors, de-interleaves its R-W packs and corrects them</summary>
    /// <remarks>Unreadable subchannel is taken as zeros. Uncorrectable packs are left as they are.</remarks>
    /// <param name="image">Optical disc image</param>
    /// <param name="sectorAddress">First sector</param>
    /// <param name="sectors">How many sectors</param>
    /// <param name="lastSector">Last sector of the image</param>
    /// <returns>4 packs of 24 symbols per sector</returns>
    static byte[] ReadGraphicsPacks(IOpticalMediaImage image, ulong sectorAddress, uint sectors, ulong lastSector)
    {
        var raw = new byte[(sectors + GRAPHICS_LOOKAHEAD_SECTORS) * CdGraphics.SECTOR_SIZE];

        ErrorNumber errno = image.ReadSectorsTag(sectorAddress,
                                                 false,
                                                 sectors,
                                                 SectorTagType.CdSectorSubchannel,
                                                 out byte[] buffer);

        if(errno == ErrorNumber.NoError && buffer?.Length == sectors * CdGraphics.SECTOR_SIZE)
            Array.Copy(buffer, raw, buffer.Length);
        else
        {
            for(uint i = 0; i < sectors; i++) ReadSubchannel(image, sectorAddress + i, raw, i);
        }

        for(uint i = sectors; i < sectors + GRAPHICS_LOOKAHEAD_SECTORS && sectorAddress + i <= lastSector; i++)
            ReadSubchannel(image, sectorAddress + i, raw, i);

        // Players correct the packs before using them, and .cdg files hold corrected packs
        var packs = new byte[sectors * CdGraphics.SECTOR_SIZE];
        CdGraphics.DeinterleaveAndCorrect(raw, (int)sectors * CdGraphics.PACKS_PER_SECTOR, packs);

        return packs;
    }

    /// <summary>Reads the subchannel of a sector into a buffer, leaving zeros if it cannot be read</summary>
    static void ReadSubchannel(IOpticalMediaImage image, ulong sectorAddress, byte[] raw, uint position)
    {
        ErrorNumber errno = image.ReadSectorTag(sectorAddress,
                                                false,
                                                SectorTagType.CdSectorSubchannel,
                                                out byte[] buffer);

        if(errno == ErrorNumber.NoError && buffer?.Length == CdGraphics.SECTOR_SIZE)
        {
            Array.Copy(buffer, 0, raw, position * CdGraphics.SECTOR_SIZE, CdGraphics.SECTOR_SIZE);

            return;
        }

        AaruLogging.Debug(MODULE_NAME, UI.Error_0_reading_subchannel_of_sector_1, errno, sectorAddress);
    }

    /// <summary>Creates the header of a WAV file with Compact Disc audio: 16-bit stereo PCM at 44100 Hz</summary>
    /// <param name="dataLength">Length in bytes of the audio data</param>
    /// <returns>WAV header</returns>
    static byte[] WavHeader(uint dataLength)
    {
        var header = new byte[WAV_HEADER_SIZE];

        "RIFF"u8.CopyTo(header.AsSpan(0));
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(4), dataLength + WAV_HEADER_SIZE - 8);
        "WAVE"u8.CopyTo(header.AsSpan(8));
        "fmt "u8.CopyTo(header.AsSpan(12));
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(16), 16);     // Format chunk size
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(20), 1);      // PCM
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(22), 2);      // Channels
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(24), 44100);  // Sample rate
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(28), 176400); // Bytes per second
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(32), 4);      // Block alignment
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(34), 16);     // Bits per sample
        "data"u8.CopyTo(header.AsSpan(36));
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(40), dataLength);

        return header;
    }

    /// <summary>Checks that a file or symbolic link can be created at the given host path</summary>
    /// <remarks>
    ///     When <paramref name="overwrite" /> is set, an existing file or symbolic link is removed. A symbolic link is
    ///     removed itself, never followed, so nothing can be written outside the output directory. Directories are never
    ///     removed.
    /// </remarks>
    /// <param name="outputPath">Host path</param>
    /// <param name="overwrite">Remove an existing file or symbolic link</param>
    /// <returns><c>true</c> if nothing exists at <paramref name="outputPath" /> anymore</returns>
    static bool PrepareOutputFile(string outputPath, bool overwrite)
    {
        bool isLink = SymbolicLink.IsSymbolicLink(outputPath);

        if(!isLink && !File.Exists(outputPath) && !Directory.Exists(outputPath)) return true;

        if(!overwrite) return false;

        try
        {
            if(isLink)
            {
                // Windows needs a link to a directory to be removed as a directory, the link target is untouched
                if(Directory.Exists(outputPath))
                    Directory.Delete(outputPath);
                else
                    File.Delete(outputPath);

                return true;
            }

            if(Directory.Exists(outputPath))
            {
                AaruLogging.Error(UI.Cannot_overwrite_directory_0, Markup.Escape(outputPath));

                return false;
            }

            File.Delete(outputPath);

            return true;
        }
        catch(Exception ex)
        {
            AaruLogging.Error(UI.Cannot_overwrite_0_1, Markup.Escape(outputPath), Markup.Escape(ex.Message));

            return false;
        }
    }

#region Nested type: Settings

    public class Settings : FilesystemFamily
    {
        [CommandOption("-e|--encoding")]
        [LocalizedDescription(nameof(UI.Name_of_character_encoding_to_use))]
        [DefaultValue(null)]
        public string Encoding { get; init; }
        [CommandOption("-O|--options")]
        [LocalizedDescription(nameof(UI.Comma_separated_name_value_pairs_of_filesystem_options))]
        [DefaultValue(null)]
        public string Options { get; init; }
        [CommandOption("-x|--xattrs")]
        [LocalizedDescription(nameof(UI.Extract_extended_attributes_if_present))]
        [DefaultValue(false)]
        public bool Xattrs { get; init; }
        [CommandOption("--overwrite")]
        [LocalizedDescription(nameof(UI.Overwrite_existing_output_directory_and_files))]
        [DefaultValue(false)]
        public bool Overwrite { get; init; }
        [CommandOption("--volume")]
        [LocalizedDescription(nameof(UI.Extract_only_from_specified_volume_number))]
        [DefaultValue(null)]
        public int? Volume { get; init; }
        [CommandOption("-n|--namespace")]
        [LocalizedDescription(nameof(UI.Namespace_to_use_for_filenames))]
        [DefaultValue(null)]
        public string Namespace { get; init; }
        [CommandArgument(0, "<image-path>")]
        [LocalizedDescription(nameof(UI.Media_image_path))]
        public string ImagePath { get; init; }
        [CommandArgument(1, "<output-dir>")]
        [LocalizedDescription(nameof(UI.Directory_where_extracted_files_will_be_created))]
        public string OutputDir { get; init; }
    }

#endregion
}