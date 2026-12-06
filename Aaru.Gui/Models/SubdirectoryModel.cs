// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : SubdirectoryModel.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : GUI data models.
//
// --[ Description ] ----------------------------------------------------------
//
//     Contains information about a subdirectory.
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
using System.Collections.ObjectModel;
using System.Threading;
using System.Threading.Tasks;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Localization;
using Aaru.Logging;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using FileAttributes = Aaru.CommonTypes.Structs.FileAttributes;

namespace Aaru.Gui.Models;

public sealed class SubdirectoryModel
{
    Task _loading;

    public SubdirectoryModel() => Subdirectories = [];

    public string                                  Name           { get; set; }
    public string                                  Path           { get; set; }
    public ObservableCollection<SubdirectoryModel> Subdirectories { get; set; }
    public IReadOnlyFilesystem                     Plugin         { get; set; }
    public Bitmap                                  Icon           { get; set; }

    /// <summary>Serializes every access to the image this filesystem lives on, shared by all its directories</summary>
    public SemaphoreSlim PluginLock { get; set; }

    /// <summary>Lists this directory's subdirectories in the background, only once, and adds them to the tree</summary>
    /// <remarks>Must be called from the UI thread</remarks>
    public Task LoadSubdirectoriesAsync()
    {
        _loading ??= LoadAsync();

        return _loading;
    }

    /// <summary>Lists this directory's subdirectories, then each of theirs, so the tree knows which can be expanded</summary>
    /// <remarks>Must be called from the UI thread</remarks>
    public async Task LoadChildrenSubdirectoriesAsync()
    {
        await LoadSubdirectoriesAsync();

        // Copy, as the collection belongs to the tree and must not be enumerated while awaiting
        List<SubdirectoryModel> children = [.. Subdirectories];

        foreach(SubdirectoryModel child in children) await child.LoadSubdirectoriesAsync();
    }

    async Task LoadAsync()
    {
        List<string> names = await Task.Run(ListSubdirectoriesAsync);

        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            foreach(string name in names)
            {
                Subdirectories.Add(new SubdirectoryModel
                {
                    Name       = name,
                    Path       = Path + "/" + name,
                    Plugin     = Plugin,
                    PluginLock = PluginLock
                });
            }
        });
    }

    async Task<List<string>> ListSubdirectoriesAsync()
    {
        List<string> names = [];

        await PluginLock.WaitAsync();

        try
        {
            ErrorNumber errno = Plugin.OpenDir(Path, out IDirNode node);

            if(errno != ErrorNumber.NoError)
            {
                AaruLogging.Error(string.Format(UI.Error_0_trying_to_read_1_of_chosen_filesystem, errno, Path));

                return names;
            }

            while(Plugin.ReadDir(node, out string dirent) == ErrorNumber.NoError && dirent is not null)
            {
                errno = Plugin.Stat(Path + "/" + dirent, out FileEntryInfo stat);

                if(errno != ErrorNumber.NoError)
                {
                    AaruLogging.Error(string.Format(UI.Error_0_trying_to_get_information_about_filesystem_entry_named_1,
                                                    errno,
                                                    dirent));

                    continue;
                }

                if(stat.Attributes.HasFlag(FileAttributes.Directory)) names.Add(dirent);
            }

            Plugin.CloseDir(node);
        }
        finally
        {
            PluginLock.Release();
        }

        return names;
    }
}