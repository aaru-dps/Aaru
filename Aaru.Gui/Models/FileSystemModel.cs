// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FileSystemModel.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : GUI data models.
//
// --[ Description ] ----------------------------------------------------------
//
//     Contains information about a filesystem.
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
using System.Text;
using System.Threading;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Interfaces;
using Aaru.Gui.ViewModels.Panels;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Aaru.Gui.Models;

[INotifyPropertyChanged]
public sealed partial class FileSystemModel : RootModel
{
    [ObservableProperty]
    FileSystemViewModel _viewModel;
    [ObservableProperty]
    string _volumeName;

    public FileSystemModel()
    {
        Roots      = [];
        Namespaces = [];
        Encodings  = [];
    }

    public IFilesystem                             Filesystem         { get; set; }
    public IReadOnlyFilesystem                     ReadOnlyFilesystem { get; set; }
    public ObservableCollection<SubdirectoryModel> Roots              { get; set; }
    public Bitmap                                  Icon               { get; set; }

    /// <summary>Image the filesystem lives on, needed to mount it again</summary>
    public IMediaImage Image { get; set; }

    /// <summary>Partition the filesystem lives on, needed to mount it again</summary>
    public Partition Partition { get; set; }

    /// <summary>Serializes every access to the image this filesystem lives on, shared by all its directories</summary>
    public SemaphoreSlim PluginLock { get; set; }

    /// <summary>Information about the filesystem as given by the plugin</summary>
    public string Information { get; set; }

    /// <summary>Namespace the filesystem is mounted with, <c>null</c> for the plugin's default</summary>
    public string Namespace { get; set; }

    /// <summary>Namespaces the filesystem can be mounted with, empty when it offers only one</summary>
    public ObservableCollection<MountChoiceModel> Namespaces { get; }

    /// <summary>Whether the filesystem can be mounted with several namespaces</summary>
    public bool HasNamespaces => Namespaces.Count > 1;

    /// <summary>Name of the encoding the filesystem is read with, <c>null</c> for the plugin's default</summary>
    public string EncodingName { get; set; }

    /// <summary>Encoding the filesystem is read with, <c>null</c> for the plugin's default</summary>
    public Encoding Encoding { get; set; }

    /// <summary>Encodings the filesystem can be read with</summary>
    public ObservableCollection<MountChoiceModel> Encodings { get; }
}