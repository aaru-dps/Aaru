// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : HPUXIntegral.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : HP-UX Integral PC filesystem plugin.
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
/// <summary>
///     Implements the HP-UX file system of the HP Integral PC (HP 9807A): a System III file system with 1024 byte
///     blocks whose superblock has 32-bit counts and no magic number, behind a LIF-like volume header.
/// </summary>
public sealed partial class HPUXIntegral : IReadOnlyFilesystem
{
    const string MODULE_NAME = "HP-UX Integral PC plugin";

    /// <summary>Loaded directories, by inode number</summary>
    readonly Dictionary<uint, Dictionary<string, DirectoryEntry>> _directoryCache = new();

    /// <summary>The encoding used for names</summary>
    Encoding _encoding;

    /// <summary>The media image plugin used to read from the device</summary>
    IMediaImage _imagePlugin;

    /// <summary>Whether the filesystem is mounted</summary>
    bool _mounted;

    /// <summary>The partition being mounted</summary>
    Partition _partition;

    /// <summary>The root directory inode</summary>
    Inode _rootInode;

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
    public string Name => Localization.HPUXIntegral_Name;

    /// <inheritdoc />
    public Guid Id => new("5B0E7C3A-91D4-4E26-8F3B-2A6C9D184E70");

    /// <inheritdoc />
    public string Author => Authors.NataliaPortillo;

#endregion
}