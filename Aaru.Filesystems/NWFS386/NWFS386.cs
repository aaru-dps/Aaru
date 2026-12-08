// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : NWFS386.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : NetWare 386 file system plugin.
//
// --[ Description ] ----------------------------------------------------------
//
//     The on-disk structures follow the NetWare file system reference written
//     by Jeff V. Merkey (Copyright © 1997-2022 Jeff V. Merkey, LGPL 2.1+).
//
// --[ License ] --------------------------------------------------------------
//
//     This library is free software; you can redistribute it and/or modify
//     it under the terms of the GNU Lesser General Public License as
//     published by the Free Software Foundation; either version 2.1 of the
//     License, or (at your option) any later version.
//
//     This library is distributed in the hope that it will be useful, but
//     WITHOUT ANY WARRANTY; without even the implied warranty of
//     MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU
//     Lesser General Public License for more details.
//
//     You should have received a copy of the GNU Lesser General Public
//     License along with this library; if not, see <http://www.gnu.org/licenses/>.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/

using System;
using System.Collections.Generic;
using System.Text;
using Aaru.CommonTypes.AaruMetadata;
using Aaru.CommonTypes.Interfaces;
using Partition = Aaru.CommonTypes.Partition;

namespace Aaru.Filesystems;

/// <inheritdoc />
/// <summary>Implements the NetWare 386 file system, the traditional file system of Novell NetWare 3.x to 6.x</summary>
public sealed partial class NWFS386 : IReadOnlyFilesystem
{
    const string MODULE_NAME = "NetWare 386 plugin";

    /// <summary>Loaded directories, by the directory number of the directory</summary>
    readonly Dictionary<uint, Dictionary<string, Entry>> _directoryCache = new();

    /// <summary>Head clusters of the chains of the suballocation bins, by bin</summary>
    uint[] _bins;

    /// <summary>Clusters of the chains of the suballocation bins, by bin and cluster index</summary>
    readonly Dictionary<uint, Dictionary<uint, uint>> _binChains = new();

    /// <summary>Entries in the directory, by the number of their DOS record</summary>
    Dictionary<uint, Entry> _entries;

    /// <summary>Entries in the directory, by the number of the directory that holds them</summary>
    Dictionary<uint, List<Entry>> _children;

    /// <summary>Contents of the directory file</summary>
    byte[] _directory;

    /// <summary>The encoding used for names</summary>
    Encoding _encoding;

    /// <summary>The encoding used for names in the Macintosh name space</summary>
    Encoding _macEncoding;

    /// <summary>Contents of the extended directory file, <c>null</c> if the volume has none</summary>
    byte[] _extendedDirectory;

    /// <summary>Index in the chain of each cluster, from the file allocation table</summary>
    uint[] _fatIndex;

    /// <summary>Next cluster of each cluster, from the file allocation table</summary>
    uint[] _fatNext;

    /// <summary>The media image plugin used to read from the device</summary>
    IMediaImage _imagePlugin;

    /// <summary>Whether the filesystem is mounted</summary>
    bool _mounted;

    /// <summary>Name space whose names are shown, <c>null</c> to show the best one each entry has</summary>
    NameSpace? _namespace;

    /// <summary>The partition being mounted</summary>
    Partition _partition;

    /// <summary>The root directory record</summary>
    RootRecord _root;

    /// <summary>The volume being mounted</summary>
    VolumeInfo _volume;

    /// <inheritdoc />
    public FileSystem Metadata { get; private set; }

    /// <inheritdoc />
    public IEnumerable<(string name, Type type, string description)> SupportedOptions { get; } =
        [
            ("volume", typeof(string), Localization.NWFS386_Volume_option)
        ];

    /// <inheritdoc />
    public Dictionary<string, string> Namespaces { get; } = new()
    {
        {
            "best", Localization.NWFS386_Namespace_best
        },
        {
            "dos", Localization.NWFS386_Namespace_dos
        },
        {
            "mac", Localization.NWFS386_Namespace_mac
        },
        {
            "nfs", Localization.NWFS386_Namespace_nfs
        },
        {
            "long", Localization.NWFS386_Namespace_long
        }
    };

#region IFilesystem Members

    /// <inheritdoc />
    public string Name => Localization.NWFS386_Name;

    /// <inheritdoc />
    public Guid Id => new("0497E4F4-9A4D-4CF4-808F-70F8ACBF0F9C");

    /// <inheritdoc />
    public string Author => Authors.NataliaPortillo;

#endregion
}