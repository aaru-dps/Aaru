// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Mount.cs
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
using System.Text;
using Aaru.CommonTypes.AaruMetadata;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.Helpers;
using Aaru.Logging;
using Partition = Aaru.CommonTypes.Partition;

namespace Aaru.Filesystems;

/// <inheritdoc />
public sealed partial class NSS
{
    /// <inheritdoc />
    public ErrorNumber Mount(IMediaImage                imagePlugin, Partition partition, Encoding encoding,
                             Dictionary<string, string> options,     string    @namespace)
    {
        AaruLogging.Debug(MODULE_NAME, "Mounting NSS volume");

        options ??= new Dictionary<string, string>();
        options.TryGetValue("volume", out string volumeName);

        _namespace = @namespace?.ToLowerInvariant() switch
                     {
                         "dos"  => NameSpace.Dos,
                         "mac"  => NameSpace.Mac,
                         "nfs"  => NameSpace.Nfs,
                         "long" => NameSpace.Long,
                         _      => null
                     };

        ErrorNumber errno = Initialize(imagePlugin, partition, volumeName);

        if(errno != ErrorNumber.NoError)
        {
            Clear();

            return errno;
        }

        Metadata = BuildMetadata();

        _mounted = true;

        AaruLogging.Debug(MODULE_NAME, "Volume {0} mounted successfully", _volume.Name);

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber Unmount()
    {
        if(!_mounted) return ErrorNumber.AccessDenied;

        Clear();

        return ErrorNumber.NoError;
    }

    /// <summary>Forgets everything read from the pool</summary>
    void Clear()
    {
        _beastCache.Clear();
        _systemBeasts.Clear();
        _directoryCache.Clear();
        _imagePlugin = null;
        _mounted     = false;
    }

    /// <summary>Finds the pool and opens one of its volumes</summary>
    /// <param name="imagePlugin">Image to read from</param>
    /// <param name="partition">Partition that holds the pool</param>
    /// <param name="volumeName">Name of the volume, the first one that is not the internal volume if <c>null</c></param>
    /// <returns>Error number</returns>
    ErrorNumber Initialize(IMediaImage imagePlugin, Partition partition, string volumeName)
    {
        _imagePlugin = imagePlugin;
        _partition   = partition;

        ErrorNumber errno = FindPool(imagePlugin, partition, out _poolOffset, out _superBlock);

        if(errno != ErrorNumber.NoError) return errno;

        _wide = _superBlock.Signature == SUPERBLOCK64_MAGIC;

        AaruLogging.Debug(MODULE_NAME,
                          "Pool {0} at byte {1}, {2} blocks",
                          GetName(_superBlock.Name, 0, VOLUME_NAME_SIZE),
                          _poolOffset,
                          _superBlock.TotalBlocks);

        // Metadata changed after the last checkpoint is in the journal, which is not replayed
        _clean = IsClean();

        if(!_clean) AaruLogging.Debug(MODULE_NAME, "Pool was not deactivated cleanly, its journal is not replayed");

        errno = GetVolumes(out List<VolumeInfo> volumes);

        if(errno != ErrorNumber.NoError) return errno;

        VolumeInfo? found = null;

        foreach(VolumeInfo volume in volumes)
        {
            if(volumeName is null ? volume.IsInternal : !volume.Name.Equals(volumeName, StringComparison.OrdinalIgnoreCase))
                continue;

            found = volume;

            break;
        }

        // Only the internal volume can be mounted when the pool has no other
        if(found is null && volumeName is null && volumes.Count > 0) found = volumes[0];

        if(found is null)
        {
            AaruLogging.Debug(MODULE_NAME, "Volume {0} not found", volumeName);

            return ErrorNumber.NoSuchFile;
        }

        _volume = found.Value;

        errno = ReadVolumeData(_volume.VolumeDataBlock, out _volumeData, out _);

        if(errno != ErrorNumber.NoError) return errno;

        if(_volumeData.BlockSize != 0 && _volumeData.BlockSize != BLOCK_SIZE)
        {
            AaruLogging.Debug(MODULE_NAME, "Unsupported block size {0}", _volumeData.BlockSize);

            return ErrorNumber.NotSupported;
        }

        // The data of encrypted volumes cannot be read without their key
        if((_volumeData.EnabledAttributes & VOLUME_ENCRYPTED) != 0)
        {
            AaruLogging.Debug(MODULE_NAME, "Volume {0} is encrypted", _volume.Name);

            return ErrorNumber.NotSupported;
        }

        errno = OpenVolume(_volume);

        if(errno != ErrorNumber.NoError) return errno;

        errno = GetBeast(ZID_ROOT, out Beast root);

        if(errno != ErrorNumber.NoError)
        {
            AaruLogging.Debug(MODULE_NAME, "Error reading the root directory: {0}", errno);

            return errno;
        }

        return root.Attributes.HasFlag(Attributes.Directory) ? ErrorNumber.NoError : ErrorNumber.InvalidArgument;
    }

    /// <summary>Builds the filesystem metadata of an initialized volume</summary>
    /// <returns>The metadata</returns>
    FileSystem BuildMetadata()
    {
        FileSystem metadata = new()
        {
            Type         = FS_TYPE,
            VolumeName   = _volume.Name,
            ClusterSize  = BLOCK_SIZE,
            Clusters     = _superBlock.TotalBlocks,
            VolumeSerial = GuidToString(_volumeData.InternalId),
            Dirty        = !_clean
        };

        if(_volumeData.CreationTime != 0)
            metadata.CreationDate = DateHandlers.UnixUnsignedToDateTime(_volumeData.CreationTime);

        if(ReadLoggedVolumeData(out LoggedVolumeDataBlock logged) == ErrorNumber.NoError)
        {
            metadata.Files = logged.Files;

            if(GetPoolBlocksInUse(out ulong inUse) == ErrorNumber.NoError && inUse <= _superBlock.TotalBlocks)
                metadata.FreeClusters = _superBlock.TotalBlocks - inUse;
        }

        if(GetBeast(ZID_ROOT, out Beast root) == ErrorNumber.NoError && root.ModificationTime != 0)
            metadata.ModificationDate = DateHandlers.UnixUnsignedToDateTime(root.ModificationTime);

        return metadata;
    }

    /// <summary>Gets the blocks of the pool in use, from the logged pool data block</summary>
    /// <param name="inUse">Blocks in use</param>
    /// <returns>Error number</returns>
    ErrorNumber GetPoolBlocksInUse(out ulong inUse)
    {
        inUse = 0;

        ErrorNumber errno = ReadBlock(_superBlock.LoggedPoolDataBlock, out byte[] data);

        if(errno != ErrorNumber.NoError) return errno;

        if(BitConverter.ToUInt32(data, 0) != LOGGED_POOL_DATA_MAGIC) return ErrorNumber.InvalidArgument;

        inUse = BitConverter.ToUInt64(data, LOGGED_POOL_IN_USE);

        return ErrorNumber.NoError;
    }
}