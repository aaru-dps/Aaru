// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : NSS.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Novell Storage Services plugin.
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
using Aaru.CommonTypes.AaruMetadata;
using Aaru.CommonTypes.Interfaces;
using Partition = Aaru.CommonTypes.Partition;

namespace Aaru.Filesystems;

/// <inheritdoc />
/// <summary>Implements Novell Storage Services, the journaled file system of Novell NetWare 5.x and later</summary>
public sealed partial class NSS : IReadOnlyFilesystem
{
    const string MODULE_NAME = "NSS plugin";

    /// <summary>Beasts already read, by zid</summary>
    readonly Dictionary<ulong, Beast> _beastCache = new();

    /// <summary>Loaded directories, entry zids by name, by the zid of the directory</summary>
    readonly Dictionary<ulong, Dictionary<string, ulong>> _directoryCache = new();

    /// <summary>System beasts of the volume, by zid</summary>
    readonly Dictionary<ulong, Beast> _systemBeasts = new();

    /// <summary>Root block of the beast tree of the volume</summary>
    ulong _beastTreeRoot;

    /// <summary>Whether the pool was deactivated cleanly</summary>
    bool _clean;

    /// <summary>The media image plugin used to read from the device</summary>
    IMediaImage _imagePlugin;

    /// <summary>Whether the filesystem is mounted</summary>
    bool _mounted;

    /// <summary>Root block of the name tree of the volume</summary>
    ulong _nameTreeRoot;

    /// <summary>Whether the pool stores 64-bit block numbers, as pools made by OES 2015 and later can</summary>
    bool _wide;

    /// <summary>Whether the volume uses the UNIX authorization model instead of trustees</summary>
    bool _unixAuth;

    /// <summary>Name space whose names are shown, <c>null</c> to show the best one each entry has</summary>
    NameSpace? _namespace;

    /// <summary>The partition being mounted</summary>
    Partition _partition;

    /// <summary>Offset in bytes of the pool data area from the start of the partition</summary>
    ulong _poolOffset;

    /// <summary>The superblock header of the pool</summary>
    SuperBlockHeader _superBlock;

    /// <summary>The volume being mounted</summary>
    VolumeInfo _volume;

    /// <summary>The volume data block of the volume being mounted</summary>
    VolumeDataBlock _volumeData;

    /// <inheritdoc />
    public FileSystem Metadata { get; private set; }

    /// <inheritdoc />
    public IEnumerable<(string name, Type type, string description)> SupportedOptions { get; } =
        [
            ("volume", typeof(string), Localization.NSS_Volume_option)
        ];

    /// <inheritdoc />
    public Dictionary<string, string> Namespaces { get; } = new()
    {
        {
            "best", Localization.NSS_Namespace_best
        },
        {
            "dos", Localization.NSS_Namespace_dos
        },
        {
            "mac", Localization.NSS_Namespace_mac
        },
        {
            "nfs", Localization.NSS_Namespace_nfs
        },
        {
            "long", Localization.NSS_Namespace_long
        }
    };

#region IFilesystem Members

    /// <inheritdoc />
    public string Name => Localization.NSS_Name;

    /// <inheritdoc />
    public Guid Id => new("7C3F1A52-6B0E-4D8A-9E21-5F4B8C6D2A93");

    /// <inheritdoc />
    public string Author => Authors.NataliaPortillo;

#endregion
}