// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : DTFS.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : SCO DeskTop File System plugin.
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
/// <summary>Implements the SCO DeskTop File System (DTFS), by Programmed Logic Corporation</summary>
public sealed partial class DTFS : IReadOnlyFilesystem
{
    const string MODULE_NAME = "DTFS plugin";

    /// <summary>Loaded directories, by dnode number</summary>
    readonly Dictionary<uint, Dictionary<string, DirectoryEntry>> _directoryCache = new();

    /// <summary>The encoding used for names</summary>
    Encoding _encoding;

    /// <summary>The media image plugin used to read from the device</summary>
    IMediaImage _imagePlugin;

    /// <summary>Whether the filesystem is mounted</summary>
    bool _mounted;

    /// <summary>The partition being mounted</summary>
    Partition _partition;

    /// <summary>The root directory dnode</summary>
    Dnode _rootDnode;

    /// <summary>The superblock</summary>
    SuperBlock _superBlock;

    /// <inheritdoc />
    public FileSystem Metadata { get; private set; }

    /// <inheritdoc />
    public IEnumerable<(string name, Type type, string description)> SupportedOptions { get; } = [];

    /// <inheritdoc />
    public Dictionary<string, string> Namespaces { get; } = [];

#region IFilesystem Members

    /// <inheritdoc />
    public string Name => Localization.DTFS_Name;

    /// <inheritdoc />
    public Guid Id => new("5B0E6F7A-3D2C-4C1B-9E8F-0A7D4B6C2E19");

    /// <inheritdoc />
    public string Author => Authors.NataliaPortillo;

#endregion
}