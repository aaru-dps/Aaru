// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Mount.cs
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
public sealed partial class HTFS
{
    /// <inheritdoc />
    public ErrorNumber Mount(IMediaImage                imagePlugin, Partition partition, Encoding encoding,
                             Dictionary<string, string> options,     string    @namespace)
    {
        AaruLogging.Debug(MODULE_NAME, "Mounting HTFS volume");

        ErrorNumber errno = Initialize(imagePlugin, partition, encoding);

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

        _directoryCache.Clear();
        _imagePlugin = null;
        _encoding    = null;
        _logInodes   = null;
        _mounted     = false;

        return ErrorNumber.NoError;
    }

    /// <summary>Reads the superblock and the root directory inode</summary>
    /// <param name="imagePlugin">Image to read from</param>
    /// <param name="partition">Partition that holds the volume</param>
    /// <param name="encoding">Encoding for names, Latin-1 if <c>null</c></param>
    /// <returns>Error number</returns>
    ErrorNumber Initialize(IMediaImage imagePlugin, Partition partition, Encoding encoding)
    {
        _imagePlugin = imagePlugin;
        _partition   = partition;
        _encoding    = encoding ?? Encoding.GetEncoding("iso-8859-1");
        _directoryCache.Clear();

        ErrorNumber errno = ReadSuperBlock(imagePlugin, partition, out _superBlock);

        if(errno != ErrorNumber.NoError)
        {
            AaruLogging.Debug(MODULE_NAME, "Error reading the superblock: {0}", errno);

            return errno;
        }

        _blockSize      = GetBlockSize(_superBlock);
        _inodesPerBlock = _blockSize / INODE_SIZE;
        _logInodes      = [];

        if(_superBlock.s_logino  != 0) _logInodes.Add(_superBlock.s_logino);
        if(_superBlock.s_slogino != 0) _logInodes.Add(_superBlock.s_slogino);

        AaruLogging.Debug(MODULE_NAME, "{0} blocks of {1} bytes, inode list ends at block {2}, logs at inodes {3} and {4}",
                          _superBlock.s_fsize, _blockSize, _superBlock.s_isize, _superBlock.s_logino,
                          _superBlock.s_slogino);

        errno = ReadInode(ROOT_INODE, out _rootInode);

        if(errno != ErrorNumber.NoError)
        {
            AaruLogging.Debug(MODULE_NAME, "Error reading the root inode: {0}", errno);

            return errno;
        }

        if(GetFileType(_rootInode) != FileType.Directory) return ErrorNumber.InvalidArgument;

        return ErrorNumber.NoError;
    }

    /// <summary>Reads the superblock and checks it</summary>
    /// <param name="imagePlugin">Image to read from</param>
    /// <param name="partition">Partition that holds the volume</param>
    /// <param name="superBlock">The superblock</param>
    /// <returns>Error number</returns>
    static ErrorNumber ReadSuperBlock(IMediaImage imagePlugin, Partition partition, out SuperBlock superBlock)
    {
        superBlock = default(SuperBlock);

        if(partition.Start >= partition.End) return ErrorNumber.InvalidArgument;

        ErrorNumber errno = ReadBytes(imagePlugin, partition, SUPERBLOCK_OFFSET, SUPERBLOCK_SIZE, out byte[] data);

        if(errno != ErrorNumber.NoError) return errno;

        superBlock = Marshal.ByteArrayToStructureLittleEndian<SuperBlock>(data);

        if(superBlock.s_magic != HTFS32_MAGIC) return ErrorNumber.InvalidArgument;

        // The kernel only mounts volumes with 512 or 1024 byte blocks
        if(superBlock.s_type is not (TYPE_512 or TYPE_1024)) return ErrorNumber.InvalidArgument;

        uint  blockSize       = GetBlockSize(superBlock);
        ulong partitionBlocks = (partition.End - partition.Start + 1) * imagePlugin.Info.SectorSize / blockSize;

        if(superBlock.s_fsize > partitionBlocks || superBlock.s_isize <= 2 || superBlock.s_isize >= superBlock.s_fsize)
            return ErrorNumber.InvalidArgument;

        return ErrorNumber.NoError;
    }

    /// <summary>Gets the block size of a volume</summary>
    /// <param name="superBlock">Superblock</param>
    /// <returns>Block size in bytes</returns>
    static uint GetBlockSize(SuperBlock superBlock)
    {
        return superBlock.s_type == TYPE_512 ? 512u : 1024u;
    }

    /// <summary>Gets whether the volume was cleanly unmounted</summary>
    /// <param name="superBlock">Superblock</param>
    /// <returns><c>true</c> if clean</returns>
    static bool IsClean(SuperBlock superBlock)
    {
        return unchecked((uint)superBlock.s_time + superBlock.s_state) == STATE_OKAY;
    }

    /// <summary>Gets the volume name, the filesystem name or the pack name when the former is empty</summary>
    /// <param name="superBlock">Superblock</param>
    /// <param name="encoding">Encoding for names</param>
    /// <returns>Volume name</returns>
    static string GetVolumeName(SuperBlock superBlock, Encoding encoding)
    {
        string name = StringHandlers.CToString(superBlock.s_fname, encoding);

        return string.IsNullOrWhiteSpace(name) ? StringHandlers.CToString(superBlock.s_fpack, encoding) : name;
    }

    /// <summary>Builds the filesystem metadata of a volume</summary>
    /// <param name="superBlock">Superblock</param>
    /// <param name="encoding">Encoding for names</param>
    /// <returns>The metadata</returns>
    static FileSystem BuildMetadata(SuperBlock superBlock, Encoding encoding)
    {
        uint blockSize = GetBlockSize(superBlock);

        return new FileSystem
        {
            Type             = FS_TYPE,
            VolumeName       = GetVolumeName(superBlock, encoding),
            Clusters         = superBlock.s_fsize,
            ClusterSize      = blockSize,
            FreeClusters     = superBlock.s_tfree,
            Files            = (ulong)(superBlock.s_isize - 2) * (blockSize / INODE_SIZE),
            ModificationDate = DateHandlers.UnixToDateTime(superBlock.s_time),
            Dirty            = !IsClean(superBlock)
        };
    }

    /// <summary>Builds the filesystem metadata of an initialized volume</summary>
    /// <returns>The metadata</returns>
    FileSystem BuildMetadata()
    {
        FileSystem metadata = BuildMetadata(_superBlock, _encoding);

        if(_rootInode.di_crtime != 0) metadata.CreationDate = DateHandlers.UnixToDateTime(_rootInode.di_crtime);

        return metadata;
    }
}