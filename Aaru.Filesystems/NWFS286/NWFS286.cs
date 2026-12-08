// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : NWFS286.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : NetWare 286 file system plugin.
//
// --[ Description ] ----------------------------------------------------------
//
//     The on-disk structures were reverse engineered from VREPAIR and the kernel
//     of NetWare 2.2.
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
/// <summary>Implements the NetWare 286 file system, the file system of Novell NetWare 2.x</summary>
public sealed partial class NWFS286 : IReadOnlyFilesystem
{
    const string MODULE_NAME = "NetWare 286 plugin";

    /// <summary>Loaded directories, by the entry number of the directory</summary>
    readonly Dictionary<uint, Dictionary<string, Entry>> _directoryCache = [];

    /// <summary>Files and directories, by the entry number of the directory that holds them</summary>
    Dictionary<uint, List<Entry>> _children;

    /// <summary>Raw directory, copy 0</summary>
    byte[] _directory;

    /// <summary>Contents of DIRSTAMP.SYS, with a 64-byte record per directory entry; <c>null</c> if missing</summary>
    byte[] _dirStamp;

    /// <summary>The encoding used for DOS names</summary>
    Encoding _encoding;

    /// <summary>Files and directories, by entry number</summary>
    Dictionary<uint, Entry> _entries;

    /// <summary>Next block of each block of the volume, from the FAT</summary>
    ushort[] _fatNext;

    /// <summary>Position in its file of each block of the volume, from the FAT</summary>
    ushort[] _fatSequence;

    /// <summary>The media image plugin used to read from the device</summary>
    IMediaImage _imagePlugin;

    /// <summary>The encoding used for Macintosh names</summary>
    Encoding _macEncoding;

    /// <summary>Whether the filesystem is mounted</summary>
    bool _mounted;

    /// <summary>Whether Macintosh names are shown when an entry has one</summary>
    bool _useMacNames;

    /// <summary>The volume being mounted</summary>
    VolumeInfo _volume;

    /// <summary>The disk the volume is on</summary>
    DiskInfo _disk;

    /// <inheritdoc />
    public FileSystem Metadata { get; private set; }

    /// <inheritdoc />
    public IEnumerable<(string name, Type type, string description)> SupportedOptions { get; } =
        [
            ("volume", typeof(string), Localization.NWFS286_Volume_option)
        ];

    /// <inheritdoc />
    public Dictionary<string, string> Namespaces { get; } = new()
    {
        {
            "best", Localization.NWFS286_Namespace_best
        },
        {
            "dos", Localization.NWFS286_Namespace_dos
        },
        {
            "mac", Localization.NWFS286_Namespace_mac
        }
    };

#region IFilesystem Members

    /// <inheritdoc />
    public string Name => Localization.NWFS286_Name;

    /// <inheritdoc />
    public Guid Id => new("A4920817-7039-4888-9B78-469C9B552608");

    /// <inheritdoc />
    public string Author => Authors.NataliaPortillo;

#endregion
}