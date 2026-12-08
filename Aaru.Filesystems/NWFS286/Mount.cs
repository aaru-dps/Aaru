// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Mount.cs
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
using System.Linq;
using System.Text;
using Aaru.CommonTypes.AaruMetadata;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.Helpers;
using Aaru.Logging;
using Partition = Aaru.CommonTypes.Partition;

namespace Aaru.Filesystems;

/// <inheritdoc />
public sealed partial class NWFS286
{
    /// <inheritdoc />
    public ErrorNumber Mount(IMediaImage                imagePlugin, Partition partition, Encoding encoding,
                             Dictionary<string, string> options,     string    @namespace)
    {
        AaruLogging.Debug(MODULE_NAME, "Mounting NetWare 286 volume");

        switch(@namespace?.ToLowerInvariant())
        {
            case null:
            case "best":
            case "mac":
                _useMacNames = true;

                break;
            case "dos":
                _useMacNames = false;

                break;
            default:
                return ErrorNumber.InvalidArgument;
        }

        string volumeName = null;

        options?.TryGetValue("volume", out volumeName);

        ErrorNumber errno = Initialize(imagePlugin, partition, encoding, volumeName);

        if(errno != ErrorNumber.NoError) return errno;

        Metadata = BuildMetadata();

        _mounted = true;

        AaruLogging.Debug(MODULE_NAME, "Volume mounted successfully");

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber Unmount()
    {
        if(!_mounted) return ErrorNumber.AccessDenied;

        Clear();

        _mounted = false;

        return ErrorNumber.NoError;
    }

    /// <summary>Frees everything read from the volume</summary>
    void Clear()
    {
        _directoryCache.Clear();
        _children    = null;
        _directory   = null;
        _dirStamp    = null;
        _disk        = null;
        _entries     = null;
        _fatNext     = null;
        _fatSequence = null;
        _imagePlugin = null;
        _volume      = null;
    }

    /// <summary>Reads the structures of a volume needed to read its files</summary>
    /// <param name="imagePlugin">Image to read from</param>
    /// <param name="partition">The NetWare partition</param>
    /// <param name="encoding">Encoding for names, code page 437 if <c>null</c></param>
    /// <param name="volumeName">Name of the volume to read, the first one if <c>null</c></param>
    /// <returns>Error number</returns>
    ErrorNumber Initialize(IMediaImage imagePlugin, Partition partition, Encoding encoding, string volumeName)
    {
        Clear();

        _imagePlugin = imagePlugin;
        _encoding    = encoding ?? Encoding.GetEncoding("IBM437");
        _macEncoding = Encoding.GetEncoding("macintosh");

        ErrorNumber errno = ReadDisk(imagePlugin, partition, _encoding, out _disk);

        if(errno != ErrorNumber.NoError) return errno;

        _volume = volumeName is null
                      ? _disk.Volumes[0]
                      : _disk.Volumes.FirstOrDefault(v => v.Name.Equals(volumeName,
                                                                        StringComparison.OrdinalIgnoreCase));

        if(_volume is null) return ErrorNumber.NoSuchFile;

        AaruLogging.Debug(MODULE_NAME,
                          "Volume {0}, {1} blocks from block {2}",
                          _volume.Name,
                          _volume.Blocks,
                          _volume.Start);

        errno = LoadFat();

        if(errno != ErrorNumber.NoError)
        {
            AaruLogging.Debug(MODULE_NAME, "Error reading the FAT: {0}", errno);

            return errno;
        }

        errno = LoadEntries();

        if(errno != ErrorNumber.NoError)
        {
            AaruLogging.Debug(MODULE_NAME, "Error reading the directory: {0}", errno);

            return errno;
        }

        return ErrorNumber.NoError;
    }

    /// <summary>Builds the filesystem metadata of an initialized volume</summary>
    /// <returns>The metadata</returns>
    FileSystem BuildMetadata()
    {
        int root = EntryOffset(ROOT_ENTRY);

        return new FileSystem
        {
            Type         = FS_TYPE,
            VolumeName   = _volume.Name,
            Clusters     = _volume.Blocks,
            ClusterSize  = BLOCK_SIZE,
            FreeClusters = CountFreeBlocks(),
            Files        = (ulong)_entries.Count,
            CreationDate = ToDateTime(BigEndianBitConverter.ToUInt16(_directory, root + 0x12),
                                      BigEndianBitConverter.ToUInt16(_directory, root + 0x14))
        };
    }
}