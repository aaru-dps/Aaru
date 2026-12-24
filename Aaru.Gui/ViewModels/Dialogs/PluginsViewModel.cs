// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : PluginsViewModel.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : GUI view models.
//
// --[ Description ] ----------------------------------------------------------
//
//     View model and code for the plugins list dialog.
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

using System.Collections.ObjectModel;
using System.Reflection;
using System.Windows.Input;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Interfaces;
using Aaru.Gui.Models;
using Aaru.Gui.Views.Dialogs;
using CommunityToolkit.Mvvm.Input;

namespace Aaru.Gui.ViewModels.Dialogs;

public sealed class PluginsViewModel : ViewModelBase
{
    readonly PluginsDialog _view;

    public PluginsViewModel(PluginsDialog view)
    {
        _view                = view;
        Filters              = [];
        PartitionSchemes     = [];
        Filesystems          = [];
        ReadOnlyFilesystems  = [];
        Images               = [];
        WritableImages       = [];
        FloppyImages         = [];
        WritableFloppyImages = [];
        FluxImages           = [];
        WritableFluxImages   = [];
        CloseCommand         = new RelayCommand(Close);

        // TODO: Takes too much time
        foreach(IFilter filter in PluginRegister.Singleton.Filters.Values)
        {
            if(filter is null) continue;

            Filters.Add(new PluginModel
            {
                Name    = filter.Name,
                Uuid    = filter.Id,
                Version = Assembly.GetAssembly(filter.GetType())?.GetName().Version?.ToString(),
                Author  = filter.Author
            });
        }

        foreach(IFloppyImage floppyImage in PluginRegister.Singleton.FloppyImages.Values)
        {
            if(floppyImage is null or IWritableFloppyImage) continue;

            FloppyImages.Add(new PluginModel
            {
                Name    = floppyImage.Name,
                Uuid    = floppyImage.Id,
                Version = Assembly.GetAssembly(floppyImage.GetType())?.GetName().Version?.ToString(),
                Author  = floppyImage.Author
            });
        }

        foreach(IMediaImage mediaImage in PluginRegister.Singleton.MediaImages.Values)
        {
            // Images that know the physical layout of floppies are listed apart
            if(mediaImage is null or IBaseWritableImage or IFloppyImage) continue;

            Images.Add(new PluginModel
            {
                Name    = mediaImage.Name,
                Uuid    = mediaImage.Id,
                Version = Assembly.GetAssembly(mediaImage.GetType())?.GetName().Version?.ToString(),
                Author  = mediaImage.Author
            });
        }

        foreach(IPartition partition in PluginRegister.Singleton.Partitions.Values)
        {
            if(partition is null) continue;

            PartitionSchemes.Add(new PluginModel
            {
                Name    = partition.Name,
                Uuid    = partition.Id,
                Version = Assembly.GetAssembly(partition.GetType())?.GetName().Version?.ToString(),
                Author  = partition.Author
            });
        }

        foreach(IFilesystem filesystem in PluginRegister.Singleton.Filesystems.Values)
        {
            if(filesystem is null or IReadOnlyFilesystem) continue;

            Filesystems.Add(new PluginModel
            {
                Name    = filesystem.Name,
                Uuid    = filesystem.Id,
                Version = Assembly.GetAssembly(filesystem.GetType())?.GetName().Version?.ToString(),
                Author  = filesystem.Author
            });
        }

        foreach(IReadOnlyFilesystem fs in PluginRegister.Singleton.ReadOnlyFilesystems.Values)
        {
            if(fs is null) continue;

            ReadOnlyFilesystems.Add(new PluginModel
            {
                Name    = fs.Name,
                Uuid    = fs.Id,
                Version = Assembly.GetAssembly(fs.GetType())?.GetName().Version?.ToString(),
                Author  = fs.Author
            });
        }

        foreach(IWritableFloppyImage writableFloppyImage in PluginRegister.Singleton.WritableFloppyImages.Values)
        {
            if(writableFloppyImage is null) continue;

            WritableFloppyImages.Add(new PluginModel
            {
                Name    = writableFloppyImage.Name,
                Uuid    = writableFloppyImage.Id,
                Version = Assembly.GetAssembly(writableFloppyImage.GetType())?.GetName().Version?.ToString(),
                Author  = writableFloppyImage.Author
            });
        }

        foreach(IBaseWritableImage writableImage in PluginRegister.Singleton.WritableImages.Values)
        {
            // Writable plugins that only write flux have their own section
            if(writableImage is null                                    ||
               writableImage is IWritableFluxImage and not IWritableImage ||
               writableImage is IWritableFloppyImage)
                continue;

            WritableImages.Add(new PluginModel
            {
                Name    = writableImage.Name,
                Uuid    = writableImage.Id,
                Version = Assembly.GetAssembly(writableImage.GetType())?.GetName().Version?.ToString(),
                Author  = writableImage.Author
            });
        }

        foreach(IFluxImage fluxImage in PluginRegister.Singleton.FluxImages.Values)
        {
            if(fluxImage is null or IWritableFluxImage) continue;

            FluxImages.Add(new PluginModel
            {
                Name    = fluxImage.Name,
                Uuid    = fluxImage.Id,
                Version = Assembly.GetAssembly(fluxImage.GetType())?.GetName().Version?.ToString(),
                Author  = fluxImage.Author
            });
        }

        foreach(IWritableFluxImage writableFluxImage in PluginRegister.Singleton.WritableFluxImages.Values)
        {
            if(writableFluxImage is null) continue;

            WritableFluxImages.Add(new PluginModel
            {
                Name    = writableFluxImage.Name,
                Uuid    = writableFluxImage.Id,
                Version = Assembly.GetAssembly(writableFluxImage.GetType())?.GetName().Version?.ToString(),
                Author  = writableFluxImage.Author
            });
        }
    }

    public ICommand                          CloseCommand         { get; }
    public ObservableCollection<PluginModel> Filters              { get; }
    public ObservableCollection<PluginModel> PartitionSchemes     { get; }
    public ObservableCollection<PluginModel> Filesystems          { get; }
    public ObservableCollection<PluginModel> ReadOnlyFilesystems  { get; }
    public ObservableCollection<PluginModel> Images               { get; }
    public ObservableCollection<PluginModel> WritableImages       { get; }
    public ObservableCollection<PluginModel> FloppyImages         { get; }
    public ObservableCollection<PluginModel> WritableFloppyImages { get; }
    public ObservableCollection<PluginModel> FluxImages           { get; }
    public ObservableCollection<PluginModel> WritableFluxImages   { get; }

    void Close() => _view.Close();
}