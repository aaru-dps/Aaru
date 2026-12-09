// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Pool.cs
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
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.Helpers;
using Aaru.Logging;
using Partition = Aaru.CommonTypes.Partition;

namespace Aaru.Filesystems;

/// <inheritdoc />
public sealed partial class NSS
{
    /// <summary>Reads bytes of a partition</summary>
    /// <param name="imagePlugin">Image to read from</param>
    /// <param name="partition">Partition</param>
    /// <param name="offset">Offset in bytes from the start of the partition</param>
    /// <param name="length">Bytes to read</param>
    /// <param name="data">The bytes</param>
    /// <returns>Error number</returns>
    static ErrorNumber ReadBytes(IMediaImage imagePlugin, Partition partition, ulong offset, uint length,
                                 out byte[]  data)
    {
        data = null;

        uint sectorSize = imagePlugin.Info.SectorSize;

        if(length == 0 || sectorSize == 0) return ErrorNumber.InvalidArgument;

        ulong first    = offset / sectorSize;
        int   inSector = (int)(offset % sectorSize);
        uint  count    = (uint)(((ulong)inSector + length + sectorSize - 1) / sectorSize);

        if(partition.Start + first + count - 1 > partition.End) return ErrorNumber.InvalidArgument;

        ErrorNumber errno = imagePlugin.ReadSectors(partition.Start + first, false, count, out byte[] buffer, out _);

        if(errno != ErrorNumber.NoError) return errno;

        if(buffer.Length < inSector + length) return ErrorNumber.InvalidArgument;

        if(inSector == 0 && buffer.Length == length)
        {
            data = buffer;

            return ErrorNumber.NoError;
        }

        data = new byte[length];
        Array.Copy(buffer, inSector, data, 0, length);

        return ErrorNumber.NoError;
    }

    /// <summary>Reads a pool block</summary>
    /// <param name="imagePlugin">Image to read from</param>
    /// <param name="partition">Partition</param>
    /// <param name="poolOffset">Offset in bytes of the pool data area from the start of the partition</param>
    /// <param name="block">Pool block</param>
    /// <param name="data">Block contents</param>
    /// <returns>Error number</returns>
    static ErrorNumber ReadPoolBlock(IMediaImage imagePlugin, Partition partition, ulong poolOffset, ulong block,
                                     out byte[]  data)
    {
        data = null;

        if(block >= (ulong.MaxValue - poolOffset) / BLOCK_SIZE) return ErrorNumber.InvalidArgument;

        return ReadBytes(imagePlugin, partition, poolOffset + block * BLOCK_SIZE, BLOCK_SIZE, out data);
    }

    /// <summary>Reads a pool block of the mounted pool</summary>
    /// <param name="block">Pool block</param>
    /// <param name="data">Block contents</param>
    /// <returns>Error number</returns>
    ErrorNumber ReadBlock(ulong block, out byte[] data) =>
        ReadPoolBlock(_imagePlugin, _partition, _poolOffset, block, out data);

    /// <summary>Checks the checksum of a block, 1 plus the sum of its 32-bit words must be 0</summary>
    /// <param name="data">Data</param>
    /// <param name="length">Bytes covered by the checksum</param>
    /// <returns><c>true</c> if the checksum is correct</returns>
    static bool ChecksumIsValid(byte[] data, int length)
    {
        if(length <= 0 || length > data.Length || (length & 3) != 0) return false;

        uint sum = 1;

        for(int i = 0; i < length; i += 4) sum += BitConverter.ToUInt32(data, i);

        return sum == 0;
    }

    /// <summary>Gets a NUL terminated UTF-16 name</summary>
    /// <param name="data">Data</param>
    /// <param name="offset">Offset of the name</param>
    /// <param name="size">Bytes the name may take</param>
    /// <returns>The name</returns>
    static string GetName(byte[] data, int offset, int size)
    {
        if(offset >= data.Length) return "";

        size = Math.Min(size, data.Length - offset) & ~1;

        int length = 0;

        while(length < size && (data[offset + length] != 0 || data[offset + length + 1] != 0)) length += 2;

        return Encoding.Unicode.GetString(data, offset, length);
    }

    /// <summary>Formats a GUID as stored by NSS</summary>
    /// <param name="guid">GUID bytes</param>
    /// <returns>The GUID</returns>
    static string GuidToString(byte[] guid) => guid is { Length: 16 } ? new Guid(guid).ToString() : "";

    /// <summary>Finds the pool in a partition</summary>
    /// <param name="imagePlugin">Image to read from</param>
    /// <param name="partition">Partition</param>
    /// <param name="poolOffset">Offset in bytes of the pool data area from the start of the partition</param>
    /// <param name="superBlock">The superblock header</param>
    /// <returns>Error number</returns>
    static ErrorNumber FindPool(IMediaImage imagePlugin, Partition partition, out ulong poolOffset,
                                out SuperBlockHeader superBlock)
    {
        poolOffset = 0;
        superBlock = default(SuperBlockHeader);

        if(partition.Start >= partition.End) return ErrorNumber.InvalidArgument;

        ulong partitionBytes = (partition.End - partition.Start + 1) * imagePlugin.Info.SectorSize;

        // The pool lives in a Media Manager partition of type 0x69, after the 0x20 sectors of its private area
        ulong            stamp  = 0;
        HashSet<ulong> visited = [];

        for(int i = 0; i < MAX_STAMPS && visited.Add(stamp); i++)
        {
            if(stamp + MM_SECTOR_SIZE > partitionBytes) break;

            if(ReadBytes(imagePlugin, partition, stamp, MM_SECTOR_SIZE, out byte[] sector) != ErrorNumber.NoError)
                break;

            if(sector[0] != 1 || Encoding.ASCII.GetString(sector, 1, STAMP_SIGNATURE.Length) != STAMP_SIGNATURE)
                break;

            PartitionStamp partitionStamp = Marshal.ByteArrayToStructureLittleEndian<PartitionStamp>(sector);

            AaruLogging.Debug(MODULE_NAME,
                              "Partition stamp at byte {0}: type 0x{1:X}, {2} sectors, next at sector {3}",
                              stamp,
                              partitionStamp.Type,
                              partitionStamp.Size,
                              partitionStamp.NextStamp);

            if((partitionStamp.Type & 0xFF) == STAMP_TYPE_NSS &&
               CheckConfigInfo(imagePlugin, partition, stamp + CONFIG_INFO_SECTOR * MM_SECTOR_SIZE))
            {
                ulong offset = stamp + GetDataAreaStart(imagePlugin, partition, stamp) * MM_SECTOR_SIZE;

                if(ReadSuperBlock(imagePlugin, partition, offset, out superBlock) == ErrorNumber.NoError)
                {
                    poolOffset = offset;

                    return ErrorNumber.NoError;
                }
            }

            // The next stamp is given as a sector of the device
            ulong partitionStart = partition.Start * imagePlugin.Info.SectorSize / MM_SECTOR_SIZE;

            if(partitionStamp.NextStamp == 0 || partitionStamp.NextStamp <= partitionStart) break;

            stamp = (partitionStamp.NextStamp - partitionStart) * MM_SECTOR_SIZE;
        }

        // Without a stamp, the pool can still start after the private area
        if(ReadSuperBlock(imagePlugin, partition, STAMP_PRIVATE_SECTORS * MM_SECTOR_SIZE, out superBlock) !=
           ErrorNumber.NoError)
            return ErrorNumber.InvalidArgument;

        poolOffset = STAMP_PRIVATE_SECTORS * MM_SECTOR_SIZE;

        return ErrorNumber.NoError;
    }

    /// <summary>Gets where the pool data area of an NSS partition starts</summary>
    /// <remarks>
    ///     NetWare 6.0 keeps the hotfix and mirror areas of traditional NetWare partitions after the private area,
    ///     and the pool starts after the hotfix area. Later versions start the pool right after the private area.
    /// </remarks>
    /// <param name="imagePlugin">Image to read from</param>
    /// <param name="partition">Partition</param>
    /// <param name="stamp">Offset in bytes of the partition stamp from the start of the partition</param>
    /// <returns>Sectors from the stamp to the pool data area</returns>
    static ulong GetDataAreaStart(IMediaImage imagePlugin, Partition partition, ulong stamp)
    {
        if(ReadBytes(imagePlugin,
                     partition,
                     stamp + STAMP_PRIVATE_SECTORS * MM_SECTOR_SIZE,
                     2 * MM_SECTOR_SIZE,
                     out byte[] sectors) !=
           ErrorNumber.NoError)
            return STAMP_PRIVATE_SECTORS;

        if(BitConverter.ToUInt64(sectors, 0)             != HOTFIX_SIGNATURE ||
           BitConverter.ToUInt64(sectors, MM_SECTOR_SIZE) != MIRROR_SIGNATURE)
            return STAMP_PRIVATE_SECTORS;

        uint hotFixSize = BitConverter.ToUInt32(sectors, HOTFIX_SIZE_OFFSET);

        AaruLogging.Debug(MODULE_NAME, "Partition has a hotfix area, pool starts at sector {0}", hotFixSize);

        return hotFixSize > STAMP_PRIVATE_SECTORS ? hotFixSize : STAMP_PRIVATE_SECTORS;
    }

    /// <summary>Checks the ZLSS configuration information of an NSS partition</summary>
    /// <param name="imagePlugin">Image to read from</param>
    /// <param name="partition">Partition</param>
    /// <param name="offset">Offset in bytes of the configuration information from the start of the partition</param>
    /// <returns><c>true</c> if it is valid</returns>
    static bool CheckConfigInfo(IMediaImage imagePlugin, Partition partition, ulong offset)
    {
        if(ReadBytes(imagePlugin, partition, offset, MM_SECTOR_SIZE, out byte[] sector) != ErrorNumber.NoError)
            return false;

        ConfigInfo info = Marshal.ByteArrayToStructureLittleEndian<ConfigInfo>(sector);

        return Encoding.ASCII.GetString(info.Signature) == CONFIG_INFO_SIGNATURE && info.Magic == CONFIG_INFO_MAGIC;
    }

    /// <summary>Reads the superblock header, from the first superblock group that has a valid one</summary>
    /// <param name="imagePlugin">Image to read from</param>
    /// <param name="partition">Partition</param>
    /// <param name="poolOffset">Offset in bytes of the pool data area from the start of the partition</param>
    /// <param name="superBlock">The superblock header</param>
    /// <returns>Error number</returns>
    static ErrorNumber ReadSuperBlock(IMediaImage imagePlugin, Partition partition, ulong poolOffset,
                                      out SuperBlockHeader superBlock)
    {
        superBlock = default(SuperBlockHeader);

        // The first two groups are at fixed places, the last two depend on the size of the pool
        foreach(ulong group in new ulong[]
                {
                    0, 0x100
                })
        {
            if(ReadPoolBlock(imagePlugin, partition, poolOffset, group + SUPERBLOCK_OFFSET, out byte[] data) !=
               ErrorNumber.NoError)
                continue;

            SuperBlockHeader header = Marshal.ByteArrayToStructureLittleEndian<SuperBlockHeader>(data);

            // Pools with 64-bit block numbers have their own signature and version, with the same header
            if(!(header.Signature == SUPERBLOCK_MAGIC   && header.VersionMajor == SUPERBLOCK_VERSION) &&
               !(header.Signature == SUPERBLOCK64_MAGIC && header.VersionMajor == SUPERBLOCK64_VERSION))
                continue;

            if(!ChecksumIsValid(data, (int)Math.Min(header.PackedSize, BLOCK_SIZE)))
            {
                AaruLogging.Debug(MODULE_NAME, "Superblock header in group at block {0} has a bad checksum", group);

                continue;
            }

            if(header.SuperLocation[group == 0 ? 0 : 1] != group || header.TotalBlocks == 0) continue;

            superBlock = header;

            return ErrorNumber.NoError;
        }

        return ErrorNumber.InvalidArgument;
    }

    /// <summary>Finds the newest checkpoint and tells if the pool was cleanly deactivated</summary>
    /// <returns><c>true</c> if the pool was deactivated cleanly and its journal has nothing to replay</returns>
    bool IsClean()
    {
        CheckpointHeader newest     = default(CheckpointHeader);
        byte[]           newestData = null;

        foreach(ulong group in _superBlock.SuperLocation)
        {
            if(ReadBlock(group + CHECKPOINT_OFFSET, out byte[] data) != ErrorNumber.NoError) continue;

            CheckpointHeader checkpoint = Marshal.ByteArrayToStructureLittleEndian<CheckpointHeader>(data);

            if(checkpoint.Signature    != CHECKPOINT_MAGIC                                        ||
               checkpoint.VersionMajor != CHECKPOINT_VERSION                                      ||
               !ChecksumIsValid(data, (int)Math.Min(checkpoint.PackedSize, BLOCK_SIZE) & ~3) ||
               newestData != null && checkpoint.SyncId <= newest.SyncId)
                continue;

            newest     = checkpoint;
            newestData = data;
        }

        if(newestData is null)
        {
            AaruLogging.Debug(MODULE_NAME, "No valid checkpoint found");

            return false;
        }

        AaruLogging.Debug(MODULE_NAME, "Newest checkpoint {0}, state 0x{1:X}", newest.SyncId, newest.State);

        if((newest.State & CHECKPOINT_STATE_DEACTIVATE) == 0) return false;

        // The transaction log beast in the checkpoint ends with the log information, nothing to replay if the end
        // of the log is the oldest record still needed
        int end = (int)Math.Min(newest.PackedSize, BLOCK_SIZE);

        for(int i = CHECKPOINT_PACKED_DATA; i + ZLOG_HOME_LSN + 8 <= end; i += 4)
        {
            if(BitConverter.ToUInt32(newestData, i) != ZLOG_MAGIC) continue;

            return BitConverter.ToUInt64(newestData, i + ZLOG_ACTIVE_LSN) ==
                   BitConverter.ToUInt64(newestData, i + ZLOG_HOME_LSN);
        }

        return false;
    }

    /// <summary>Reads the volume data block of a volume</summary>
    /// <param name="block">Pool block of the volume data block</param>
    /// <param name="volumeData">Volume data block</param>
    /// <param name="name">Name in the volume data block</param>
    /// <returns>Error number</returns>
    ErrorNumber ReadVolumeData(ulong block, out VolumeDataBlock volumeData, out string name)
    {
        volumeData = default(VolumeDataBlock);
        name       = null;

        ErrorNumber errno = ReadBlock(block, out byte[] data);

        if(errno != ErrorNumber.NoError) return errno;

        volumeData = Marshal.ByteArrayToStructureLittleEndian<VolumeDataBlock>(data);

        if(volumeData.Signature != VOLUME_DATA_MAGIC) return ErrorNumber.InvalidArgument;

        if(!ChecksumIsValid(data, VOLUME_DATA_CHECKSUM_LENGTH))
            AaruLogging.Debug(MODULE_NAME, "Volume data block {0} has a bad checksum", block);

        name = GetName(data, VOLUME_DATA_NAME_OFFSET, VOLUME_NAME_SIZE);

        return ErrorNumber.NoError;
    }

    /// <summary>Reads the logged volume data block of the mounted volume</summary>
    /// <param name="logged">Logged volume data block</param>
    /// <returns>Error number</returns>
    ErrorNumber ReadLoggedVolumeData(out LoggedVolumeDataBlock logged)
    {
        logged = default(LoggedVolumeDataBlock);

        ErrorNumber errno = ReadBlock(_volume.LoggedVolumeDataBlock, out byte[] data);

        if(errno != ErrorNumber.NoError) return errno;

        logged = Marshal.ByteArrayToStructureLittleEndian<LoggedVolumeDataBlock>(data);

        return logged.Signature == LOGGED_VOLUME_DATA_MAGIC ? ErrorNumber.NoError : ErrorNumber.InvalidArgument;
    }

    /// <summary>Gets the volumes of the pool, the internal volume first</summary>
    /// <param name="volumes">The volumes</param>
    /// <returns>Error number</returns>
    ErrorNumber GetVolumes(out List<VolumeInfo> volumes)
    {
        volumes = [];

        VolumeInfo internalVolume = new()
        {
            VolumeDataBlock       = _superBlock.VolumeDataBlock,
            LoggedVolumeDataBlock = _superBlock.LoggedVolumeDataBlock,
            SystemBeastBlock      = _superBlock.SystemBeastBlock,
            IsInternal            = true
        };

        ErrorNumber errno = ReadVolumeData(internalVolume.VolumeDataBlock, out _, out internalVolume.Name);

        if(errno != ErrorNumber.NoError)
        {
            AaruLogging.Debug(MODULE_NAME, "Error reading the internal volume data block: {0}", errno);

            return errno;
        }

        volumes.Add(internalVolume);

        errno = OpenVolume(internalVolume);

        if(errno != ErrorNumber.NoError)
        {
            AaruLogging.Debug(MODULE_NAME, "Error opening the internal volume: {0}", errno);

            return errno;
        }

        // The internal volume has a directory with a locator beast for each volume
        foreach(NameRecord directory in GetNames(ZID_ROOT))
        {
            if(directory.NameType != NameType.Normal) continue;

            foreach(NameRecord locatorName in GetNames(directory.Zid))
            {
                if(locatorName.NameType != NameType.Normal) continue;

                if(GetBeast(locatorName.Zid, out Beast beast) != ErrorNumber.NoError ||
                   beast.Class                                != BeastClass.VolumeLocator)
                    continue;

                if(beast.ClassData + Marshal.SizeOf<VolumeLocator>() > beast.Raw.Length) continue;

                VolumeLocator locator =
                    Marshal.ByteArrayToStructureLittleEndian<VolumeLocator>(beast.Raw,
                                                                            beast.ClassData,
                                                                            Marshal.SizeOf<VolumeLocator>());

                if(locator.Signature != VOLUME_LOCATOR_MAGIC) continue;

                string name = GetName(locator.Name, 0, VOLUME_NAME_SIZE);

                // Volumes being created, being deleted or deleted and waiting to be purged are not live
                if(locator.State != VOLUME_STATE_CREATED)
                {
                    AaruLogging.Debug(MODULE_NAME, "Skipping volume {0} in state {1}", name, locator.State);

                    continue;
                }

                if(ReadVolumeData(locator.VolumeDataBlock, out _, out _) != ErrorNumber.NoError)
                {
                    AaruLogging.Debug(MODULE_NAME, "Volume {0} has no valid volume data block", name);

                    continue;
                }

                if(volumes.Exists(v => v.VolumeDataBlock == locator.VolumeDataBlock)) continue;

                volumes.Add(new VolumeInfo
                {
                    Name                  = name,
                    VolumeDataBlock       = locator.VolumeDataBlock,
                    LoggedVolumeDataBlock = locator.LoggedVolumeDataBlock,
                    SystemBeastBlock      = locator.SystemBeastBlock
                });
            }
        }

        return ErrorNumber.NoError;
    }
}