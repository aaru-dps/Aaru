// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Structs.cs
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

using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using Aaru.CommonTypes.Interfaces;

namespace Aaru.Filesystems;

/// <inheritdoc />
[SuppressMessage("ReSharper", "NotAccessedField.Local")]
[SuppressMessage("ReSharper", "UnusedMember.Local")]
public sealed partial class NSS
{
#region Nested type: PartitionStamp

    /// <summary>Media Manager partition stamp, the first sector of each partition Media Manager carves</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    readonly struct PartitionStamp
    {
        /// <summary>0x000, 1</summary>
        public readonly byte One;
        /// <summary>0x001, <see cref="STAMP_SIGNATURE" />, NUL padded</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 15)]
        public readonly byte[] Signature;
        /// <summary>0x010, 0x100 ORed with the partition type, <see cref="STAMP_TYPE_NSS" /> for NSS</summary>
        public readonly uint Type;
        /// <summary>0x014, sectors in the partition, including the stamp and the private area</summary>
        public readonly uint Size;
        /// <summary>0x018, Media Manager unique identifier</summary>
        public readonly uint Identifier;
        /// <summary>0x01C, unused</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 0x80)]
        public readonly byte[] Reserved;
        /// <summary>0x09C, server identifier of shared partitions</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)]
        public readonly byte[] ServerId;
        /// <summary>0x0AC, partition GUID</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)]
        public readonly byte[] Guid;
        /// <summary>0x0BC, sector of the device with the next stamp, 0 if this is the last one</summary>
        public readonly uint NextStamp;
        /// <summary>0x0C0, "SHRD" if the device is shared</summary>
        public readonly uint Shared;
    }

#endregion

#region Nested type: ConfigInfo

    /// <summary>ZLSS configuration information, in sector <see cref="CONFIG_INFO_SECTOR" /> of an NSS partition</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    readonly struct ConfigInfo
    {
        /// <summary>0x000, <see cref="CONFIG_INFO_SIGNATURE" /></summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)]
        public readonly byte[] Signature;
        /// <summary>0x010, unused</summary>
        public readonly uint Reserved;
        /// <summary>0x014, <see cref="CONFIG_INFO_MAGIC" /></summary>
        public readonly uint Magic;
        /// <summary>0x018, creation time of the pool</summary>
        public readonly uint CreationTime;
        /// <summary>0x01C, bytes in a unit</summary>
        public readonly uint UnitSize;
        /// <summary>0x020, units in this segment of the pool</summary>
        public readonly ulong Units;
        /// <summary>0x028, pool name, UTF-16</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = VOLUME_NAME_SIZE)]
        public readonly byte[] Name;
        /// <summary>0x0A8, GUID</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)]
        public readonly byte[] Guid;
    }

#endregion

#region Nested type: SuperBlockHeader

    /// <summary>Superblock header, "SPB5", in the second block of each superblock group</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    readonly struct SuperBlockHeader
    {
        /// <summary>0x000, <see cref="SUPERBLOCK_MAGIC" /></summary>
        public readonly uint Signature;
        /// <summary>0x004, major version, <see cref="SUPERBLOCK_VERSION" /></summary>
        public readonly ushort VersionMajor;
        /// <summary>0x006, minor version</summary>
        public readonly ushort VersionMinor;
        /// <summary>0x008, major version of the media format</summary>
        public readonly ushort MediaMajor;
        /// <summary>0x00A, minor version of the media format</summary>
        public readonly ushort MediaMinor;
        /// <summary>0x00C, items moved</summary>
        public readonly uint ItemsMoved;
        /// <summary>0x010, pool GUID</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)]
        public readonly byte[] InternalId;
        /// <summary>0x020, bytes used by the header, covered by its checksum</summary>
        public readonly uint PackedSize;
        /// <summary>0x024, checksum, the 32-bit words sum -1</summary>
        public readonly uint Checksum;
        /// <summary>0x028, synchronization identifier</summary>
        public readonly uint SyncId;
        /// <summary>0x02C, first block of each superblock group</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = SUPERBLOCK_GROUPS)]
        public readonly ulong[] SuperLocation;
        /// <summary>0x04C, physical size used</summary>
        public readonly uint PhysSizeUsed;
        /// <summary>0x050, size used</summary>
        public readonly uint SizeUsed;
        /// <summary>0x054, last update</summary>
        public readonly uint TimeStamp;
        /// <summary>0x058, unused</summary>
        public readonly uint Reserved0;
        /// <summary>0x05C, logged pool data block</summary>
        public readonly ulong LoggedPoolDataBlock;
        /// <summary>0x064, pool data block</summary>
        public readonly ulong PoolDataBlock;
        /// <summary>0x06C, previous pool GUID</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)]
        public readonly byte[] OldInternalId;
        /// <summary>0x07C, start of the conversion to logical volumes</summary>
        public readonly uint PoolToLvStart;
        /// <summary>0x080, end of the conversion to logical volumes</summary>
        public readonly uint PoolToLvEnd;
        /// <summary>0x084, major version of the media format the pool was created with</summary>
        public readonly ushort MediaMajorCreate;
        /// <summary>0x086, minor version of the media format the pool was created with</summary>
        public readonly ushort MediaMinorCreate;
        /// <summary>0x088, blocks moved</summary>
        public readonly uint BlocksMoved;
        /// <summary>0x08C, temporary blocks</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)]
        public readonly uint[] TemporaryBlocks;
        /// <summary>0x09C, magic number</summary>
        public readonly uint MagicNumber;
        /// <summary>0x0A0, class of the pool</summary>
        public readonly uint PoolClass;
        /// <summary>0x0A4, pool identifier</summary>
        public readonly uint PoolId;
        /// <summary>0x0A8, creation time</summary>
        public readonly uint CreationTime;
        /// <summary>0x0AC, logged volume data block of the internal volume</summary>
        public readonly ulong LoggedVolumeDataBlock;
        /// <summary>0x0B4, volume data block of the internal volume</summary>
        public readonly ulong VolumeDataBlock;
        /// <summary>0x0BC, system beast block of the internal volume</summary>
        public readonly ulong SystemBeastBlock;
        /// <summary>0x0C4, blocks in the pool</summary>
        public readonly ulong TotalBlocks;
        /// <summary>0x0CC, pool name, UTF-16</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = VOLUME_NAME_SIZE)]
        public readonly byte[] Name;
    }

#endregion

#region Nested type: CheckpointHeader

    /// <summary>Checkpoint header, "CKP7", in the third block of each superblock group</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    readonly struct CheckpointHeader
    {
        /// <summary>0x000, <see cref="CHECKPOINT_MAGIC" /></summary>
        public readonly uint Signature;
        /// <summary>0x004, major version, <see cref="CHECKPOINT_VERSION" /></summary>
        public readonly ushort VersionMajor;
        /// <summary>0x006, minor version</summary>
        public readonly ushort VersionMinor;
        /// <summary>0x008, bytes used by the checkpoint, covered by its checksum</summary>
        public readonly uint PackedSize;
        /// <summary>0x00C, checksum, the 32-bit words sum -1</summary>
        public readonly uint Checksum;
        /// <summary>0x010, synchronization identifier, the newest checkpoint has the highest</summary>
        public readonly ulong SyncId;
        /// <summary>0x018, time it was written</summary>
        public readonly uint ModifiedTime;
        /// <summary>0x01C, packed beasts that follow</summary>
        public readonly uint PackedBeasts;
        /// <summary>0x020, restart identifier</summary>
        public readonly uint RestartId;
        /// <summary>0x024, why the checkpoint was taken</summary>
        public readonly uint State;
    }

#endregion

#region Nested type: VolumeDataBlock

    /// <summary>Volume data block, "ZVol"</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    readonly struct VolumeDataBlock
    {
        /// <summary>0x000, <see cref="VOLUME_DATA_MAGIC" /></summary>
        public readonly uint Signature;
        /// <summary>0x004, version</summary>
        public readonly uint Version;
        /// <summary>0x008, checksum of the first <see cref="VOLUME_DATA_CHECKSUM_LENGTH" /> bytes</summary>
        public readonly uint Checksum;
        /// <summary>0x00C, times zids were renumbered</summary>
        public readonly ushort RezidCount;
        /// <summary>0x00E, blocks to read ahead</summary>
        public readonly ushort ReadAheadBlocks;
        /// <summary>0x010, volume GUID</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)]
        public readonly byte[] InternalId;
        /// <summary>0x020, logged volume data block</summary>
        public readonly ulong LoggedVolumeDataBlock;
        /// <summary>0x028, this block</summary>
        public readonly ulong Self;
        /// <summary>0x030, system beast block</summary>
        public readonly ulong SystemBeastBlock;
        /// <summary>0x038, times the volume was activated</summary>
        public readonly uint ActivationCount;
        /// <summary>0x03C, volume identifier</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)]
        public readonly byte[] VolumeId;
        /// <summary>0x04C, log sequence number</summary>
        public readonly ulong Lsn;
        /// <summary>0x054, unused</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 0x2C)]
        public readonly byte[] Reserved1;
        /// <summary>0x080, volume identifier of a non-unique volume</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)]
        public readonly byte[] NonUniqueVolumeId;
        /// <summary>0x090, versions of beasts in the volume</summary>
        public readonly ulong BeastVersionMask;
        /// <summary>0x098, bytes in a block</summary>
        public readonly uint BlockSize;
        /// <summary>0x09C, shift of the block size</summary>
        public readonly uint BlockShift;
        /// <summary>0x0A0, attributes of older versions</summary>
        public readonly uint OldAttributes;
        /// <summary>0x0A4, name spaces of the volume, a bit for each</summary>
        public readonly uint NameSpaceMask;
        /// <summary>0x0A8, Macintosh information</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)]
        public readonly byte[] Mac;
        /// <summary>0x0C8, authorization model</summary>
        public readonly uint AuthModel;
        /// <summary>0x0CC, least time deleted files are kept</summary>
        public readonly uint MinKeepSeconds;
        /// <summary>0x0D0, most time deleted files are kept</summary>
        public readonly uint MaxKeepSeconds;
        /// <summary>0x0D4, low water mark of purgeable space</summary>
        public readonly byte LowWaterMark;
        /// <summary>0x0D5, high water mark of purgeable space</summary>
        public readonly byte HighWaterMark;
        /// <summary>0x0D6, version of beasts</summary>
        public readonly ushort BeastVersion;
        /// <summary>0x0D8, state attributes</summary>
        public readonly uint StateAttributes;
        /// <summary>0x0DC, times the volume was rebuilt</summary>
        public readonly uint RebuildCount;
        /// <summary>0x0E0, object identifier in the directory</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)]
        public readonly byte[] NdsObjectId;
        /// <summary>0x0F0, enabled attributes</summary>
        public readonly ulong EnabledAttributes;
        /// <summary>0x0F8, major version of the compression implementation</summary>
        public readonly byte CompressionMajor;
        /// <summary>0x0F9, minor version of the compression implementation</summary>
        public readonly byte CompressionMinor;
        /// <summary>0x0FA, compression algorithm</summary>
        public readonly byte CompressionAlgorithm;
        /// <summary>0x0FB, version of the compression algorithm</summary>
        public readonly byte CompressionAlgorithmVersion;
        /// <summary>0x0FC, compression flags</summary>
        public readonly uint CompressionFlags;
        /// <summary>0x100, compression chunk size</summary>
        public readonly ulong ChunkSize;
        /// <summary>0x108, compression algorithms used</summary>
        public readonly ulong AlgorithmsUsed;
        /// <summary>0x110, major version of the media format</summary>
        public readonly uint MediaMajor;
        /// <summary>0x114, minor version of the media format</summary>
        public readonly uint MediaMinor;
        /// <summary>0x118, major version of the media format the volume was created with</summary>
        public readonly uint MediaMajorCreate;
        /// <summary>0x11C, minor version of the media format the volume was created with</summary>
        public readonly uint MediaMinorCreate;
        /// <summary>0x120, creation time</summary>
        public readonly uint CreationTime;
        /// <summary>0x124, last verification</summary>
        public readonly uint VerifyTime;
        /// <summary>0x128, last rebuild</summary>
        public readonly uint RebuildTime;
        /// <summary>0x12C, last activation</summary>
        public readonly uint ActivationTime;
    }

#endregion

#region Nested type: LoggedVolumeDataBlock

    /// <summary>Logged volume data block, "ZVLo", with the volume counters</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    readonly struct LoggedVolumeDataBlock
    {
        /// <summary>0x000, <see cref="LOGGED_VOLUME_DATA_MAGIC" /></summary>
        public readonly uint Signature;
        /// <summary>0x004, version</summary>
        public readonly uint Version;
        /// <summary>0x008, log sequence number</summary>
        public readonly ulong Lsn;
        /// <summary>0x010, volume GUID</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)]
        public readonly byte[] InternalId;
        /// <summary>0x020, unused</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 0x60)]
        public readonly byte[] Reserved;
        /// <summary>0x080, next zid to give</summary>
        public readonly ulong NextZid;
        /// <summary>0x088, files</summary>
        public readonly ulong Files;
        /// <summary>0x090, beasts</summary>
        public readonly ulong Objects;
        /// <summary>0x098, blocks the volume may use</summary>
        public readonly ulong TotalBlocks;
        /// <summary>0x0A0, blocks in use</summary>
        public readonly ulong InUseBlocks;
        /// <summary>0x0A8, blocks used by deleted files</summary>
        public readonly ulong PurgeableBlocks;
        /// <summary>0x0B0, blocks used by files</summary>
        public readonly ulong NonPurgeableBlocks;
        /// <summary>0x0B8, deleted files</summary>
        public readonly ulong DeletedFiles;
    }

#endregion

#region Nested type: VolumeLocator

    /// <summary>Volume locator, "ZVL ", the class data of the beasts the internal volume has for each volume</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    readonly struct VolumeLocator
    {
        /// <summary>0x000, <see cref="VOLUME_LOCATOR_MAGIC" /></summary>
        public readonly uint Signature;
        /// <summary>0x004, major version</summary>
        public readonly ushort VersionMajor;
        /// <summary>0x006, minor version</summary>
        public readonly ushort VersionMinor;
        /// <summary>0x008, logged volume data block</summary>
        public readonly ulong LoggedVolumeDataBlock;
        /// <summary>0x010, volume data block</summary>
        public readonly ulong VolumeDataBlock;
        /// <summary>0x018, system beast block</summary>
        public readonly ulong SystemBeastBlock;
        /// <summary>0x020, volume identifier</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)]
        public readonly byte[] VolumeId;
        /// <summary>0x030, state</summary>
        public readonly uint State;
        /// <summary>0x034, substate</summary>
        public readonly uint SubState;
        /// <summary>0x038, volume GUID</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)]
        public readonly byte[] InternalId;
        /// <summary>0x048, original volume identifier</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)]
        public readonly byte[] OriginalVolumeId;
        /// <summary>0x058, volume name, UTF-16</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = VOLUME_NAME_SIZE)]
        public readonly byte[] Name;
        /// <summary>0x0D8, when the volume was deleted</summary>
        public readonly uint DeleteTime;
        /// <summary>0x0DC, not 0 if the volume was deleted</summary>
        public readonly uint DeleteState;
    }

#endregion

#region Nested type: Beast

    /// <summary>An unpacked beast, an object of a volume</summary>
    struct Beast
    {
        /// <summary>Class</summary>
        public BeastClass Class;
        /// <summary>Zid, the object number</summary>
        public ulong Zid;
        /// <summary>Layout version of the packed beast</summary>
        public byte Layout;
        /// <summary>Shift of the size of the blocks of its data</summary>
        public byte BlockShift;
        /// <summary>Bytes of data</summary>
        public ulong Size;
        /// <summary>Owner</summary>
        public byte[] Owner;
        /// <summary>Extents of the data in the beast, in file block order</summary>
        public Extent[] Extents;
        /// <summary>Root of the file map tree with the rest of the extents, 0 if none</summary>
        public ulong FileMapRoot;
        /// <summary>Whether it has a named part</summary>
        public bool IsNamed;
        /// <summary>Attributes</summary>
        public Attributes Attributes;
        /// <summary>Names in each of its parents</summary>
        public ParentEntry[] Parents;
        /// <summary>Whether it has a file part with times</summary>
        public bool HasTimes;
        /// <summary>Last access</summary>
        public uint AccessTime;
        /// <summary>Creation</summary>
        public uint CreationTime;
        /// <summary>Last modification</summary>
        public uint ModificationTime;
        /// <summary>Last metadata change</summary>
        public uint MetadataTime;
        /// <summary>Last backup, 0 if never</summary>
        public uint ArchiveTime;
        /// <summary>Inherited rights mask</summary>
        public uint InheritedRights;
        /// <summary>Trustees, pairs of a 16-byte user ID and a 16-bit rights mask</summary>
        public byte[] Trustees;
        /// <summary>Finder information, <c>null</c> if none</summary>
        public byte[] FinderInfo;
        /// <summary>ProDOS information, <c>null</c> if none</summary>
        public byte[] ProDosInfo;
        /// <summary>Whether it has UNIX information</summary>
        public bool HasUnixInfo;
        /// <summary>UNIX mode</summary>
        public uint UnixMode;
        /// <summary>UNIX user</summary>
        public uint UnixUid;
        /// <summary>UNIX group</summary>
        public uint UnixGid;
        /// <summary>Zid of the beast with the compressed data, 0 if it is not compressed</summary>
        public ulong CompressionZid;
        /// <summary>Valid uncompressed copies of the data, the beast's own data is valid if not 0</summary>
        public uint UncompressedCopies;
        /// <summary>Valid compressed copies of the data</summary>
        public uint CompressedCopies;
        /// <summary>Raw packed beast</summary>
        public byte[] Raw;
        /// <summary>Offset of the class data in <see cref="Raw" /></summary>
        public int ClassData;
    }

#endregion

#region Nested type: Extent

    /// <summary>A run of file blocks stored in consecutive pool blocks</summary>
    readonly struct Extent(ulong start, ulong end, ulong block)
    {
        /// <summary>First file block</summary>
        public readonly ulong Start = start;
        /// <summary>File block after the last one</summary>
        public readonly ulong End = end;
        /// <summary>Pool block of the first file block, 0 for a hole</summary>
        public readonly ulong Block = block;
    }

#endregion

#region Nested type: ParentEntry

    /// <summary>The names a beast has in one of its parents</summary>
    struct ParentEntry
    {
        /// <summary>Zid of the parent</summary>
        public ulong ParentZid;
        /// <summary>What the beast is to its parent</summary>
        public NameType NameType;
        /// <summary>Name space the beast was created in</summary>
        public byte PrimaryNameSpace;
        /// <summary>Names, with the name spaces each one is valid in</summary>
        public (uint nameSpaces, string name)[] Names;
    }

#endregion

#region Nested type: NameRecord

    /// <summary>An entry of the name tree</summary>
    readonly struct NameRecord(uint nameSpaces, ulong zid, ulong parentZid, NameType nameType, string name)
    {
        /// <summary>Name spaces the name is valid in, a bit for each</summary>
        public readonly uint NameSpaces = nameSpaces;
        /// <summary>Zid of the named beast</summary>
        public readonly ulong Zid = zid;
        /// <summary>Zid of the parent</summary>
        public readonly ulong ParentZid = parentZid;
        /// <summary>What the beast is to its parent</summary>
        public readonly NameType NameType = nameType;
        /// <summary>Name</summary>
        public readonly string Name = name;
    }

#endregion

#region Nested type: VolumeInfo

    /// <summary>A volume of the pool</summary>
    struct VolumeInfo
    {
        /// <summary>Name</summary>
        public string Name;
        /// <summary>Volume data block</summary>
        public ulong VolumeDataBlock;
        /// <summary>Logged volume data block</summary>
        public ulong LoggedVolumeDataBlock;
        /// <summary>System beast block</summary>
        public ulong SystemBeastBlock;
        /// <summary>Whether it is the internal volume of the pool</summary>
        public bool IsInternal;
    }

#endregion

#region Nested type: NssDirNode

    /// <summary>An open directory</summary>
    sealed class NssDirNode : IDirNode
    {
        /// <summary>Names of the entries</summary>
        internal string[] Entries;
        /// <summary>Position in <see cref="Entries" /></summary>
        internal int Position;

        /// <inheritdoc />
        public string Path { get; init; }
    }

#endregion

#region Nested type: NssFileNode

    /// <summary>An open file</summary>
    sealed class NssFileNode : IFileNode
    {
        /// <summary>Beast with the data</summary>
        internal Beast Beast;
        /// <summary>Expanded data of a compressed file, <c>null</c> if it is not compressed</summary>
        internal byte[] Expanded;
        /// <summary>Contents of the block in <see cref="CachedBlock" /></summary>
        internal byte[] BlockData;
        /// <summary>File block cached in <see cref="BlockData" />, -1 if none</summary>
        internal long CachedBlock;

        /// <inheritdoc />
        public string Path { get; init; }

        /// <inheritdoc />
        public long Length { get; init; }

        /// <inheritdoc />
        public long Offset { get; set; }
    }

#endregion
}