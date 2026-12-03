// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : HTFS.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : SCO High Throughput File System plugin.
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
///     Implements the SCO High Throughput File System (HTFS), by Programmed Logic Corporation, in its 32-bit inode
///     variant. The 16-bit inode variant uses the System V layout and is handled by <see cref="SysVfs" />.
/// </summary>
public sealed partial class HTFS : IReadOnlyFilesystem
{
    const string MODULE_NAME = "HTFS plugin";

    /// <summary>Loaded directories, by inode number</summary>
    readonly Dictionary<uint, Dictionary<string, DirectoryEntry>> _directoryCache = new();

    /// <summary>Block size in bytes</summary>
    uint _blockSize;

    /// <summary>The encoding used for names</summary>
    Encoding _encoding;

    /// <summary>The media image plugin used to read from the device</summary>
    IMediaImage _imagePlugin;

    /// <summary>Inodes per block</summary>
    uint _inodesPerBlock;

    /// <summary>Inodes of the intent and synchronous write logs, hidden from directories</summary>
    HashSet<uint> _logInodes;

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
    public string Name => Localization.HTFS_Name;

    /// <inheritdoc />
    public Guid Id => new("8C1D3E52-6F4A-4B07-A2D9-3E5B71C0F468");

    /// <inheritdoc />
    public string Author => Authors.NataliaPortillo;

#endregion
}