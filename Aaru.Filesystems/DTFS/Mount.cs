// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Mount.cs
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
public sealed partial class DTFS
{
    /// <inheritdoc />
    public ErrorNumber Mount(IMediaImage                imagePlugin, Partition partition, Encoding encoding,
                             Dictionary<string, string> options,     string    @namespace)
    {
        AaruLogging.Debug(MODULE_NAME, "Mounting DTFS volume");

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
        _mounted     = false;

        return ErrorNumber.NoError;
    }

    /// <summary>Reads the superblock and the root directory dnode</summary>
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

        ErrorNumber errno = ReadSuperBlock(imagePlugin, partition, out _superBlock, out bool checksumOk);

        if(errno != ErrorNumber.NoError)
        {
            AaruLogging.Debug(MODULE_NAME, "Error reading the superblock: {0}", errno);

            return errno;
        }

        // The kernel refuses volumes with a bad checksum, but the rest of the volume can still be read
        if(!checksumOk) AaruLogging.Debug(MODULE_NAME, "Superblock checksum is incorrect");

        // Data is mapped and compressed in 4096 byte pages, the only page size the kernel mounts
        if(_superBlock.s_pgsize != PAGE_SIZE)
        {
            AaruLogging.Debug(MODULE_NAME, "Unsupported page size {0}", _superBlock.s_pgsize);

            return ErrorNumber.NotSupported;
        }

        AaruLogging.Debug(MODULE_NAME, "Version {0}, {1} blocks, {2} free, root dnode at block {3}",
                          _superBlock.s_version, _superBlock.s_nblock, _superBlock.s_nfree, _superBlock.s_rootdtbn);

        errno = ReadDnode(ROOT_DTNO, out _rootDnode);

        if(errno != ErrorNumber.NoError)
        {
            AaruLogging.Debug(MODULE_NAME, "Error reading the root dnode: {0}", errno);

            return errno;
        }

        if(GetFileType(_rootDnode) != FileType.Directory) return ErrorNumber.InvalidArgument;

        return ErrorNumber.NoError;
    }

    /// <summary>Reads the superblock and checks it</summary>
    /// <param name="imagePlugin">Image to read from</param>
    /// <param name="partition">Partition that holds the volume</param>
    /// <param name="superBlock">The superblock</param>
    /// <param name="checksumOk">Whether the superblock checksum is correct</param>
    /// <returns>Error number</returns>
    static ErrorNumber ReadSuperBlock(IMediaImage imagePlugin, Partition partition, out SuperBlock superBlock,
                                      out bool checksumOk)
    {
        superBlock = default(SuperBlock);
        checksumOk = false;

        if(partition.Start >= partition.End) return ErrorNumber.InvalidArgument;

        ErrorNumber errno = ReadBlocks(imagePlugin, partition, SUPERBLOCK_BLOCK, 1, out byte[] data);

        if(errno != ErrorNumber.NoError) return errno;

        superBlock = Marshal.ByteArrayToStructureLittleEndian<SuperBlock>(data);

        if(superBlock.s_magic != DTFS_MAGIC) return ErrorNumber.InvalidArgument;

        if(superBlock.s_version is < DTFS_VERSION_MIN or > DTFS_VERSION_MAX) return ErrorNumber.InvalidArgument;

        ulong partitionBlocks = (partition.End - partition.Start + 1) * imagePlugin.Info.SectorSize / BLOCK_SIZE;

        if(superBlock.s_nblock > partitionBlocks || superBlock.s_rootdtbn >= superBlock.s_nblock ||
           superBlock.s_rootdtbn <= SUPERBLOCK_BLOCK)
            return ErrorNumber.InvalidArgument;

        checksumOk = Checksum(data) == superBlock.s_cksum;

        return ErrorNumber.NoError;
    }

    /// <summary>Calculates the superblock checksum</summary>
    /// <param name="data">Superblock</param>
    /// <returns>The checksum, the sum of the bytes before it with its complement in the upper half</returns>
    static uint Checksum(byte[] data)
    {
        uint sum = 0;

        for(int i = 0; i < SUPERBLOCK_CHECKSUM_LENGTH; i++) sum += data[i];

        return ~sum << 16 | sum;
    }

    /// <summary>Gets the volume name, the filesystem name or the volume name when the former is empty</summary>
    /// <param name="superBlock">Superblock</param>
    /// <param name="encoding">Encoding for names</param>
    /// <returns>Volume name</returns>
    static string GetVolumeName(SuperBlock superBlock, Encoding encoding)
    {
        string name = StringHandlers.CToString(superBlock.s_fname, encoding);

        return string.IsNullOrWhiteSpace(name) ? StringHandlers.CToString(superBlock.s_vname, encoding) : name;
    }

    /// <summary>Builds the filesystem metadata of an initialized volume</summary>
    /// <returns>The metadata</returns>
    FileSystem BuildMetadata()
    {
        return new FileSystem
        {
            Type             = FS_TYPE,
            VolumeName       = GetVolumeName(_superBlock, _encoding),
            Clusters         = _superBlock.s_nblock,
            ClusterSize      = BLOCK_SIZE,
            FreeClusters     = _superBlock.s_nfree,
            Files            = _superBlock.s_ndtno,
            CreationDate     = DateHandlers.UnixToDateTime(_rootDnode.od_crtime),
            ModificationDate = DateHandlers.UnixToDateTime(_superBlock.s_time)
        };
    }
}