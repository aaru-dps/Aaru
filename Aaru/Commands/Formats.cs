// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Formats.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Commands.
//
// --[ Description ] ----------------------------------------------------------
//
//     Implements the 'formats' command.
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
using System.Linq;
using System.Threading;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.Core;
using Aaru.Core.Image;
using Aaru.Localization;
using Aaru.Logging;
using Spectre.Console;
using Spectre.Console.Cli;

namespace Aaru.Commands;

sealed class FormatsCommand : Command<FormatsCommand.Settings>
{
    const string MODULE_NAME = "Formats command";

    protected override int Execute(CommandContext context, Settings settings, CancellationToken cancellationToken)

    {
        MainClass.PrintCopyright();

        Statistics.AddCommand("formats");

        AaruLogging.Debug(MODULE_NAME, "--debug={0}",   settings.Debug);
        AaruLogging.Debug(MODULE_NAME, "--verbose={0}", settings.Verbose);
        AaruLogging.Debug(MODULE_NAME, "--input={0}",   Markup.Escape(settings.ImagePath ?? ""));

        if(settings.ImagePath is not null) return ListConversionFormats(settings);

        PluginRegister plugins = PluginRegister.Singleton;

        Table table = new()
        {
            Title = new TableTitle(string.Format(UI.Supported_filters_0, PluginRegister.Singleton.Filters.Count))
        };

        table.Border(TableBorder.Rounded);
        table.BorderColor(Color.Yellow);

        AaruLogging.Information(UI.Supported_filters_0, PluginRegister.Singleton.Filters.Count);

        if(settings.Verbose) table.AddColumn(new TableColumn(new Markup(UI.Title_GUID).Centered()));

        table.AddColumn(new TableColumn(new Markup(UI.Title_Filter).Centered()));

        foreach(IFilter filter in PluginRegister.Singleton.Filters.Values)
        {
            if(settings.Verbose)
            {
                table.AddRow($"[italic][slateblue1]{filter.Id.ToString()}[/][/]",
                             $"[italic][purple]{Markup.Escape(filter.Name)}[/][/]");

                AaruLogging.Information("({Id}) {Name}", filter.Id, filter.Name);
            }
            else
            {
                table.AddRow($"[italic][purple]{Markup.Escape(filter.Name)}[/][/]");
                AaruLogging.Information("{Name}", filter.Name);
            }
        }

        AnsiConsole.Write(table);

        AaruLogging.WriteLine();

        // Images that know the physical layout of floppies have their own tables
        List<IMediaImage> readOnlyMediaImages = plugins.MediaImages
                                                       .Where(t => !plugins.WritableImages.ContainsKey(t.Key) &&
                                                                   t.Value is not IFloppyImage)
                                                       .Select(static t => t.Value)
                                                       .ToList();

        table = new Table
        {
            Title = new TableTitle(string.Format(UI.Read_only_media_image_formats_0, readOnlyMediaImages.Count))
        };

        table.Border(TableBorder.Rounded);
        table.BorderColor(Color.Yellow);

        AaruLogging.Information(UI.Read_only_media_image_formats_0, readOnlyMediaImages.Count);

        if(settings.Verbose) table.AddColumn(new TableColumn(new Markup(UI.Title_GUID).Centered()));

        table.AddColumn(new TableColumn(new Markup(UI.Title_Media_image_format).Centered()));

        foreach(IMediaImage imagePlugin in readOnlyMediaImages)
        {
            if(settings.Verbose)
            {
                table.AddRow($"[italic][slateblue1]{imagePlugin.Id.ToString()}[/][/]",
                             $"[italic][slateblue1]{Markup.Escape(imagePlugin.Name)}[/][/]");

                AaruLogging.Information("({Id}) {Name}", imagePlugin.Id, imagePlugin.Name);
            }
            else
            {
                table.AddRow($"[italic][slateblue1]{Markup.Escape(imagePlugin.Name)}[/][/]");
                AaruLogging.Information("{Name}", imagePlugin.Name);
            }
        }

        AnsiConsole.Write(table);

        AaruLogging.WriteLine();

        // Writable plugins that only write flux, or that write the physical layout of floppies, go to their own tables
        List<IBaseWritableImage> writableMediaImages = plugins.WritableImages.Values
                                                              .Where(static t => t is not null                &&
                                                                                 t is not IWritableFloppyImage &&
                                                                                 (t is not IWritableFluxImage ||
                                                                                  t is IWritableImage))
                                                              .ToList();

        table = new Table
        {
            Title = new TableTitle(string.Format(UI.Read_write_media_image_formats_0, writableMediaImages.Count))
        };

        table.Border(TableBorder.Rounded);
        table.BorderColor(Color.Yellow);

        AaruLogging.Information(UI.Read_write_media_image_formats_0, writableMediaImages.Count);

        if(settings.Verbose) table.AddColumn(new TableColumn(new Markup(UI.Title_GUID).Centered()));

        table.AddColumn(new TableColumn(new Markup(UI.Title_Media_image_format).Centered()));

        foreach(IBaseWritableImage plugin in writableMediaImages)
        {

            if(settings.Verbose)
            {
                table.AddRow($"[italic][slateblue1]{plugin.Id.ToString()}[/][/]",
                             $"[italic][slateblue1]{Markup.Escape(plugin.Name)}[/][/]");

                AaruLogging.Information("({Id}) {Name}", plugin.Id, plugin.Name);
            }
            else
            {
                table.AddRow($"[italic][slateblue1]{Markup.Escape(plugin.Name)}[/][/]");
                AaruLogging.Information("{Name}", plugin.Name);
            }
        }

        AnsiConsole.Write(table);

        AaruLogging.WriteLine();

        // Images that know the physical layout of floppies
        List<IFloppyImage> readOnlyFloppyImages = plugins.FloppyImages.Values
                                                         .Where(static t => t is not null and not IWritableFloppyImage)
                                                         .ToList();

        WriteImageTable(UI.Read_only_floppy_image_formats_0, readOnlyFloppyImages, settings.Verbose);

        List<IWritableFloppyImage> writableFloppyImages = plugins.WritableFloppyImages.Values
                                                                 .Where(static t => t is not null)
                                                                 .ToList();

        WriteImageTable(UI.Read_write_floppy_image_formats_0, writableFloppyImages, settings.Verbose);

        List<IBitstreamImage> readOnlyBitstreamImages = plugins.BitstreamImages.Values
                                                               .Where(static t => t is not null and
                                                                                      not IWritableBitstreamImage)
                                                               .ToList();

        WriteImageTable(UI.Read_only_bitstream_image_formats_0, readOnlyBitstreamImages, settings.Verbose);

        List<IWritableBitstreamImage> writableBitstreamImages = plugins.WritableBitstreamImages.Values
                                                                       .Where(static t => t is not null)
                                                                       .ToList();

        WriteImageTable(UI.Read_write_bitstream_image_formats_0, writableBitstreamImages, settings.Verbose);

        SortedDictionary<string, IWritableFluxImage> writableFluxImages = plugins.WritableFluxImages;

        List<IFluxImage> readOnlyFluxImages = plugins.FluxImages.Where(t => !writableFluxImages.ContainsKey(t.Key))
                                                     .Select(static t => t.Value)
                                                     .Where(static t => t is not null)
                                                     .ToList();

        table = new Table
        {
            Title = new TableTitle(string.Format(UI.Read_only_flux_image_formats_0, readOnlyFluxImages.Count))
        };

        table.Border(TableBorder.Rounded);
        table.BorderColor(Color.Yellow);

        AaruLogging.Information(UI.Read_only_flux_image_formats_0, readOnlyFluxImages.Count);

        if(settings.Verbose) table.AddColumn(new TableColumn(new Markup(UI.Title_GUID).Centered()));

        table.AddColumn(new TableColumn(new Markup(UI.Title_Flux_image_format).Centered()));

        foreach(IFluxImage plugin in readOnlyFluxImages)
        {
            if(settings.Verbose)
            {
                table.AddRow($"[italic][slateblue1]{plugin.Id.ToString()}[/][/]",
                             $"[italic][slateblue1]{Markup.Escape(plugin.Name)}[/][/]");

                AaruLogging.Information("({Id}) {Name}", plugin.Id, plugin.Name);
            }
            else
            {
                table.AddRow($"[italic][slateblue1]{Markup.Escape(plugin.Name)}[/][/]");
                AaruLogging.Information("{Name}", plugin.Name);
            }
        }

        AnsiConsole.Write(table);

        AaruLogging.WriteLine();

        table = new Table
        {
            Title = new TableTitle(string.Format(UI.Read_write_flux_image_formats_0, writableFluxImages.Count))
        };

        table.Border(TableBorder.Rounded);
        table.BorderColor(Color.Yellow);

        AaruLogging.Information(UI.Read_write_flux_image_formats_0, writableFluxImages.Count);

        if(settings.Verbose) table.AddColumn(new TableColumn(new Markup(UI.Title_GUID).Centered()));

        table.AddColumn(new TableColumn(new Markup(UI.Title_Flux_image_format).Centered()));

        foreach(IWritableFluxImage plugin in writableFluxImages.Values)
        {
            if(plugin is null) continue;

            if(settings.Verbose)
            {
                table.AddRow($"[italic][slateblue1]{plugin.Id.ToString()}[/][/]",
                             $"[italic][slateblue1]{Markup.Escape(plugin.Name)}[/][/]");

                AaruLogging.Information("({Id}) {Name}", plugin.Id, plugin.Name);
            }
            else
            {
                table.AddRow($"[italic][slateblue1]{Markup.Escape(plugin.Name)}[/][/]");
                AaruLogging.Information("{Name}", plugin.Name);
            }
        }

        AnsiConsole.Write(table);

        AnsiConsole.WriteLine();

        var idOnlyFilesystems = plugins.Filesystems.Where(t => !plugins.ReadOnlyFilesystems.ContainsKey(t.Key))
                                       .Select(static t => t.Value)
                                       .Where(static t => t is not null)
                                       .ToList();

        table = new Table
        {
            Title = new TableTitle(string.Format(UI.Supported_filesystems_for_identification_and_information_only_0,
                                                 idOnlyFilesystems.Count))
        };

        table.Border(TableBorder.Rounded);
        table.BorderColor(Color.Yellow);

        AaruLogging.Information(UI.Supported_filesystems_for_identification_and_information_only_0,
                                idOnlyFilesystems.Count);

        if(settings.Verbose) table.AddColumn(new TableColumn(new Markup(UI.Title_GUID).Centered()));

        table.AddColumn(new TableColumn(new Markup(UI.Title_Filesystem).Centered()));

        foreach(IFilesystem fs in idOnlyFilesystems)
        {
            if(settings.Verbose)
            {
                table.AddRow($"[italic][slateblue1]{fs.Id.ToString()}[/][/]",
                             $"[italic][purple]{Markup.Escape(fs.Name)}[/][/]");

                AaruLogging.Information("({Id}) {Name}", fs.Id, fs.Name);
            }
            else
            {
                table.AddRow($"[italic][purple]{Markup.Escape(fs.Name)}[/][/]");
                AaruLogging.Information("{Name}", fs.Name);
            }
        }

        AnsiConsole.Write(table);

        AaruLogging.WriteLine();

        table = new Table
        {
            Title = new TableTitle(string.Format(UI.Supported_filesystems_that_can_read_their_contents_0,
                                                 plugins.ReadOnlyFilesystems.Count))
        };

        table.Border(TableBorder.Rounded);
        table.BorderColor(Color.Yellow);

        AaruLogging.Information(UI.Supported_filesystems_that_can_read_their_contents_0,
                                plugins.ReadOnlyFilesystems.Count);

        if(settings.Verbose) table.AddColumn(new TableColumn(new Markup(UI.Title_GUID).Centered()));

        table.AddColumn(new TableColumn(new Markup(UI.Title_Filesystem).Centered()));

        foreach(IReadOnlyFilesystem fs in plugins.ReadOnlyFilesystems.Values)
        {
            if(fs is null) continue;

            if(settings.Verbose)
            {
                table.AddRow($"[italic][slateblue1]{fs.Id.ToString()}[/][/]",
                             $"[italic][purple]{Markup.Escape(fs.Name)}[/][/]");

                AaruLogging.Information("({Id}) {Name}", fs.Id, fs.Name);
            }
            else
            {
                table.AddRow($"[italic][purple]{Markup.Escape(fs.Name)}[/][/]");
                AaruLogging.Information("{Name}", fs.Name);
            }
        }

        AnsiConsole.Write(table);

        AaruLogging.WriteLine();

        table = new Table
        {
            Title = new TableTitle(string.Format(UI.Supported_partitioning_schemes_0,
                                                 PluginRegister.Singleton.Partitions.Count))
        };

        table.Border(TableBorder.Rounded);
        table.BorderColor(Color.Yellow);

        AaruLogging.Information(UI.Supported_partitioning_schemes_0, plugins.Partitions.Count);

        if(settings.Verbose) table.AddColumn(new TableColumn(new Markup(UI.Title_GUID).Centered()));

        table.AddColumn(new TableColumn(new Markup(UI.Title_Scheme).Centered()));

        foreach(IPartition plugin in plugins.Partitions.Values)
        {
            if(plugin is null) continue;

            if(settings.Verbose)
            {
                table.AddRow($"[italic][slateblue1]{plugin.Id.ToString()}[/][/]",
                             $"[italic][purple]{Markup.Escape(plugin.Name)}[/][/]");

                AaruLogging.Information("({Id}) {Name}", plugin.Id, plugin.Name);
            }
            else
            {
                table.AddRow($"[italic][purple]{Markup.Escape(plugin.Name)}[/][/]");
                AaruLogging.Information("{Name}", plugin.Name);
            }
        }

        AnsiConsole.Write(table);

        AaruLogging.WriteLine();

        table = new Table
        {
            Title = new TableTitle(string.Format($"[blue]{UI.Supported_archive_formats_0}[/]",
                                                 $"[green]{PluginRegister.Singleton.Archives.Count}[/]"))
        };

        table.Border(TableBorder.Rounded);
        table.BorderColor(Color.Yellow);

        AaruLogging.Information(UI.Supported_archive_formats_0, PluginRegister.Singleton.Archives.Count);

        if(settings.Verbose) table.AddColumn(new TableColumn(new Markup(UI.Title_GUID).Centered()));

        table.AddColumn(new TableColumn(new Markup(UI.Title_Archive_Format).Centered()));

        foreach(IArchive archive in plugins.Archives.Values)
        {
            if(archive is null) continue;

            if(settings.Verbose)
            {
                table.AddRow($"[italic][slateblue1]{archive.Id.ToString()}[/][/]",
                             $"[italic][red3]{Markup.Escape(archive.Name)}[/][/]");

                AaruLogging.Information("({Id}) {Name}", archive.Id, archive.Name);
            }
            else
            {
                table.AddRow($"[italic][red3]{Markup.Escape(archive.Name)}[/][/]");
                AaruLogging.Information("{Name}", archive.Name);
            }
        }

        AnsiConsole.Write(table);

        return (int)ErrorNumber.NoError;
    }

    /// <summary>Writes a table of image formats, with their GUIDs when verbose</summary>
    /// <param name="title">Title, with the count as {0}</param>
    /// <param name="plugins">Image formats</param>
    /// <param name="verbose">If the GUIDs are shown</param>
    static void WriteImageTable(string title, IReadOnlyCollection<IBaseImage> plugins, bool verbose)
    {
        Table table = new()
        {
            Title = new TableTitle(string.Format(title, plugins.Count))
        };

        table.Border(TableBorder.Rounded);
        table.BorderColor(Color.Yellow);

        AaruLogging.Information(title, plugins.Count);

        if(verbose) table.AddColumn(new TableColumn(new Markup(UI.Title_GUID).Centered()));

        table.AddColumn(new TableColumn(new Markup(UI.Title_Floppy_image_format).Centered()));

        foreach(IBaseImage plugin in plugins)
        {
            if(verbose)
            {
                table.AddRow($"[italic][slateblue1]{plugin.Id.ToString()}[/][/]",
                             $"[italic][slateblue1]{Markup.Escape(plugin.Name)}[/][/]");

                AaruLogging.Information("({Id}) {Name}", plugin.Id, plugin.Name);
            }
            else
            {
                table.AddRow($"[italic][slateblue1]{Markup.Escape(plugin.Name)}[/][/]");
                AaruLogging.Information("{Name}", plugin.Name);
            }
        }

        AnsiConsole.Write(table);

        AaruLogging.WriteLine();
    }

    /// <summary>Lists the formats an image can be converted to, and what each of them would lose</summary>
    static int ListConversionFormats(Settings settings)
    {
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
            AaruLogging.WriteLine(UI.Input_image_format_not_identified);

            return (int)ErrorNumber.UnrecognizedFormat;
        }

        try
        {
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
        }
        catch(Exception ex)
        {
            AaruLogging.Error(UI.Unable_to_open_image_format);
            AaruLogging.Error(Localization.Core.Error_0, ex.Message);
            AaruLogging.Exception(ex, Localization.Core.Error_0, ex.Message);

            return (int)ErrorNumber.CannotOpenFormat;
        }

        AaruLogging.WriteLine(UI.Input_image_format_identified_by_0, Markup.Escape(inputFormat.Name));

        bool hasMetadata     = inputFormat.AaruMetadata != null;
        bool hasDumpHardware = inputFormat.DumpHardware?.Count > 0;

        List<(IBaseWritableImage plugin, List<ConversionLossItem> losses)> results =
            PluginRegister.Singleton.WritableImages.Values.Where(static p => p is not null)
                                    .Select(p => (plugin: p,
                                                  losses: ConversionLoss.Analyze(inputFormat,
                                                                                 p,
                                                                                 inputFormat.Info.MediaType,
                                                                                 inputFormat.Info.NegativeSectors,
                                                                                 inputFormat.Info.OverflowSectors,
                                                                                 hasMetadata,
                                                                                 hasDumpHardware)))
                                    .OrderBy(static r => r.losses.Any(static l => l.Blocking))
                                    .ThenBy(static r => r.losses.Count)
                                    .ThenBy(static r => r.plugin.Name, StringComparer.OrdinalIgnoreCase)
                                    .ToList();

        var table = new Table
        {
            Title = new TableTitle(string.Format(UI.Formats_image_0_can_be_converted_to,
                                                 Markup.Escape(settings.ImagePath)))
        };

        table.Border(TableBorder.Rounded);
        table.BorderColor(Color.Yellow);

        if(settings.Verbose) table.AddColumn(new TableColumn(new Markup(UI.Title_GUID).Centered()));

        table.AddColumn(new TableColumn(new Markup(UI.Title_Media_image_format).Centered()));
        table.AddColumn(new TableColumn(new Markup(UI.Title_Conversion).Centered()));
        table.AddColumn(new TableColumn(new Markup(UI.Title_Lost_information).Centered()));

        foreach((IBaseWritableImage plugin, List<ConversionLossItem> losses) in results)
        {
            string status = losses.Count == 0
                                ? UI.Conversion_status_lossless
                                : losses.Any(static l => l.Blocking)
                                    ? UI.Conversion_status_cannot_convert
                                    : UI.Conversion_status_lossy;

            // When the image cannot be converted, only why matters
            IEnumerable<ConversionLossItem> shown = losses.Any(static l => l.Blocking)
                                                        ? losses.Where(static l => l.Blocking)
                                                        : losses;

            string lost = string.Join(Environment.NewLine,
                                      shown.Select(static l => l.Blocking
                                                                    ? $"[red]{Markup.Escape(l.Description)}[/]"
                                                                    : $"[orange3]{Markup.Escape(l.Description)}[/]"));

            if(settings.Verbose)
            {
                table.AddRow($"[italic][slateblue1]{plugin.Id.ToString()}[/][/]",
                             $"[italic][slateblue1]{Markup.Escape(plugin.Name)}[/][/]",
                             status,
                             lost);
            }
            else
                table.AddRow($"[italic][slateblue1]{Markup.Escape(plugin.Name)}[/][/]", status, lost);

            AaruLogging.Information("{Name}: {Losses}",
                                    plugin.Name,
                                    string.Join(", ", losses.Select(static l => l.Description)));
        }

        AnsiConsole.Write(table);

        return (int)ErrorNumber.NoError;
    }

#region Nested type: Settings

    public class Settings : BaseSettings
    {
        [LocalizedDescription(nameof(UI.Media_image_path))]
        [CommandArgument(0, "[image-path]")]
        public string ImagePath { get; init; }
    }

#endregion
}