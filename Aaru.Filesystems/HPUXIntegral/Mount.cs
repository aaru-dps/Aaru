// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Mount.cs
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
using System.Buffers.Binary;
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
public sealed partial class HPUXIntegral
{
    /// <inheritdoc />
    public ErrorNumber Mount(IMediaImage                imagePlugin, Partition partition, Encoding encoding,
                             Dictionary<string, string> options,     string    @namespace)
    {
        AaruLogging.Debug(MODULE_NAME, "Mounting HP-UX Integral PC volume");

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

        AaruLogging.Debug(MODULE_NAME, "{0} blocks, inode list ends at block {1}, {2} free blocks, {3} free inodes",
                          _superBlock.s_fsize, _superBlock.s_isize, _superBlock.s_tfree, _superBlock.s_tinode);

        errno = ReadInode(ROOT_INODE, out _rootInode);

        if(errno != ErrorNumber.NoError)
        {
            AaruLogging.Debug(MODULE_NAME, "Error reading the root inode: {0}", errno);

            return errno;
        }

        if(!IsRootDirectory(imagePlugin, partition, _superBlock, _rootInode)) return ErrorNumber.InvalidArgument;

        Metadata = BuildMetadata(_superBlock,
                                 ReadVolumeHeader(imagePlugin, partition, out VolumeHeader header) ? header : null,
                                 _encoding);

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
        _mounted     = false;
        Metadata     = null;

        return ErrorNumber.NoError;
    }

    /// <summary>Reads the superblock and checks it, as it has no magic number</summary>
    /// <param name="imagePlugin">Image to read from</param>
    /// <param name="partition">Partition that holds the volume</param>
    /// <param name="superBlock">The superblock</param>
    /// <returns>Error number</returns>
    static ErrorNumber ReadSuperBlock(IMediaImage imagePlugin, Partition partition, out SuperBlock superBlock)
    {
        superBlock = default(SuperBlock);

        if(partition.Start >= partition.End || imagePlugin.Info.SectorSize == 0) return ErrorNumber.InvalidArgument;

        ulong partitionBytes = (partition.End - partition.Start + 1) * imagePlugin.Info.SectorSize;

        if(partitionBytes < SUPERBLOCK_OFFSET + SUPERBLOCK_SIZE) return ErrorNumber.InvalidArgument;

        ErrorNumber errno = ReadBytes(imagePlugin, partition, SUPERBLOCK_OFFSET, SUPERBLOCK_SIZE, out byte[] data);

        if(errno != ErrorNumber.NoError) return errno;

        superBlock = new SuperBlock(data);

        // A System V superblock with 16-bit counts reads here as an inode list ending past the volume
        if(superBlock.s_isize <= FIRST_INODE_BLOCK                  ||
           superBlock.s_isize >= superBlock.s_fsize                 ||
           (ulong)superBlock.s_fsize * BLOCK_SIZE > partitionBytes ||
           superBlock.s_nfree > NICFREE                             ||
           superBlock.s_tfree >= superBlock.s_fsize                 ||
           superBlock.s_tinode > GetInodeCount(superBlock))
            return ErrorNumber.InvalidArgument;

        if(superBlock.sysv_magic                                      == SYSV_MAGIC ||
           BinaryPrimitives.ReverseEndianness(superBlock.sysv_magic) == SYSV_MAGIC)
            return ErrorNumber.InvalidArgument;

        return ErrorNumber.NoError;
    }

    /// <summary>Checks that an inode is a root directory, starting with "." and ".." pointing to itself</summary>
    /// <param name="imagePlugin">Image to read from</param>
    /// <param name="partition">Partition that holds the volume</param>
    /// <param name="superBlock">Superblock</param>
    /// <param name="root">Inode of the root directory</param>
    /// <returns><c>true</c> if it looks like the root directory</returns>
    static bool IsRootDirectory(IMediaImage imagePlugin, Partition partition, SuperBlock superBlock, Inode root)
    {
        if(GetFileType(root) != FileType.Directory || root.di_nlink < 2) return false;

        if(root.di_size < 2 * DIRENT_SIZE || root.di_size % DIRENT_SIZE != 0) return false;

        uint block = root.di_addr[0];

        if(block < superBlock.s_isize || block >= superBlock.s_fsize) return false;

        if(ReadBytes(imagePlugin, partition, (ulong)block * BLOCK_SIZE, 2 * DIRENT_SIZE, out byte[] data) !=
           ErrorNumber.NoError)
            return false;

        return BinaryPrimitives.ReadUInt16BigEndian(data)                   == ROOT_INODE &&
               data[2]                                                      == '.'        &&
               data[3]                                                      == 0          &&
               BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(DIRENT_SIZE)) == ROOT_INODE &&
               data[DIRENT_SIZE + 2]                                        == '.'        &&
               data[DIRENT_SIZE + 3]                                        == '.'        &&
               data[DIRENT_SIZE + 4]                                        == 0;
    }

    /// <summary>Reads the LIF-like volume header in front of the file system</summary>
    /// <param name="imagePlugin">Image to read from</param>
    /// <param name="partition">Partition that holds the volume</param>
    /// <param name="header">The volume header</param>
    /// <returns><c>true</c> if the volume has the header</returns>
    static bool ReadVolumeHeader(IMediaImage imagePlugin, Partition partition, out VolumeHeader header)
    {
        header = default(VolumeHeader);

        if(ReadBytes(imagePlugin, partition, 0, LIF_SECTOR_SIZE, out byte[] data) != ErrorNumber.NoError) return false;

        header = new VolumeHeader(data);

        return header.identifier == VOLUME_HEADER_ID;
    }

    /// <summary>Gets the number of inodes of a volume</summary>
    /// <param name="superBlock">Superblock</param>
    /// <returns>Inodes in the inode list</returns>
    static ulong GetInodeCount(SuperBlock superBlock)
    {
        if(superBlock.s_isize <= FIRST_INODE_BLOCK) return 0;

        return (ulong)(superBlock.s_isize - FIRST_INODE_BLOCK) * INODES_PER_BLOCK;
    }

    /// <summary>Builds the filesystem metadata of a volume</summary>
    /// <param name="superBlock">Superblock</param>
    /// <param name="header">Volume header, if the volume has one</param>
    /// <param name="encoding">Encoding for names</param>
    /// <returns>The metadata</returns>
    static FileSystem BuildMetadata(SuperBlock superBlock, VolumeHeader? header, Encoding encoding)
    {
        string name = StringHandlers.CToString(superBlock.s_fname, encoding);

        if(string.IsNullOrWhiteSpace(name)) name = StringHandlers.CToString(superBlock.s_fpack, encoding);

        if(string.IsNullOrWhiteSpace(name) && header.HasValue)
            name = StringHandlers.CToString(header.Value.label, encoding);

        FileSystem metadata = new()
        {
            Type             = FS_TYPE,
            VolumeName       = name,
            Clusters         = superBlock.s_fsize,
            ClusterSize      = BLOCK_SIZE,
            FreeClusters     = superBlock.s_tfree,
            Files            = GetInodeCount(superBlock) - superBlock.s_tinode,
            ModificationDate = DateHandlers.UnixToDateTime(superBlock.s_time)
        };

        if(header.HasValue) metadata.CreationDate = DateHandlers.LifToDateTime(header.Value.date);

        return metadata;
    }
}