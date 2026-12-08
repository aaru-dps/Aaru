// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Structs.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : NetWare 386 file system plugin.
//
// --[ Description ] ----------------------------------------------------------
//
//     The on-disk structures follow the NetWare file system reference written
//     by Jeff V. Merkey (Copyright © 1997-2022 Jeff V. Merkey, LGPL 2.1+).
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

namespace Aaru.Filesystems;

/// <inheritdoc />
[SuppressMessage("ReSharper", "NotAccessedField.Local")]
[SuppressMessage("ReSharper", "UnusedMember.Local")]
public sealed partial class NWFS386
{
#region Nested type: DirectoryRecordHeader

    /// <summary>Start of every directory record</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    readonly struct DirectoryRecordHeader
    {
        /// <summary>0x00, directory number of the parent directory, or a negative record type</summary>
        public readonly int               Subdirectory;
        /// <summary>0x04, attributes</summary>
        public readonly NetWareAttributes FileAttributes;
        /// <summary>0x08, unique ID</summary>
        public readonly byte              UniqueId;
        /// <summary>0x09, flags</summary>
        public readonly DirectoryFlags    Flags;
        /// <summary>0x0A, name space of the record</summary>
        public readonly NameSpace         NameSpace;
        /// <summary>0x0B, length of the name</summary>
        public readonly byte              FileNameLength;
    }

#endregion

#region Nested type: DosDirectoryRecord

    /// <summary>DOS name space record of a directory</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    readonly struct DosDirectoryRecord
    {
        /// <summary>0x00, directory number of the parent directory</summary>
        public readonly int               Subdirectory;
        /// <summary>0x04, attributes</summary>
        public readonly NetWareAttributes FileAttributes;
        /// <summary>0x08, unique ID</summary>
        public readonly byte              UniqueId;
        /// <summary>0x09, flags</summary>
        public readonly DirectoryFlags    Flags;
        /// <summary>0x0A, name space of the record</summary>
        public readonly NameSpace         NameSpace;
        /// <summary>0x0B, length of the name</summary>
        public readonly byte              FileNameLength;
        /// <summary>0x0C, name</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = DOS_NAME_LENGTH)]
        public readonly byte[] FileName;
        /// <summary>0x18, creation date and time</summary>
        public readonly uint CreateDateAndTime;
        /// <summary>0x1C, object ID of the owner</summary>
        public readonly uint OwnerId;
        /// <summary>0x20, last archival date and time</summary>
        public readonly uint LastArchivedDateAndTime;
        /// <summary>0x24, object ID of who archived it last</summary>
        public readonly uint LastArchivedId;
        /// <summary>0x28, last modification date and time</summary>
        public readonly uint LastModifiedDateAndTime;
        /// <summary>0x2C, directory number of the next trustee record</summary>
        public readonly uint NextTrusteeEntry;
        /// <summary>0x30, object IDs of the trustees</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)]
        public readonly uint[] Trustees;
        /// <summary>0x50, rights of the trustees</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)]
        public readonly ushort[] TrusteeMask;
        /// <summary>0x60, space restriction</summary>
        public readonly uint   MaximumSpace;
        /// <summary>0x64, inherited rights mask</summary>
        public readonly ushort MaximumAccessMask;
        /// <summary>0x66, first block gone</summary>
        public readonly ushort SubdirectoryFirstBlockGone;
        /// <summary>0x68, migration bind ID</summary>
        public readonly uint   MigrationBindId;
        /// <summary>0x6C, reserved</summary>
        public readonly uint   Reserved;
        /// <summary>0x70, record of the list of extended attributes in the extended directory</summary>
        public readonly uint   ExtendedAttributes;
        /// <summary>0x74, last modification time in seconds</summary>
        public readonly uint   LastModifiedInSeconds;
        /// <summary>0x78, directory number of the DOS record</summary>
        public readonly uint   PrimaryEntry;
        /// <summary>0x7C, directory number of the record of the next name space</summary>
        public readonly uint   NameList;
    }

#endregion

#region Nested type: DosFileRecord

    /// <summary>DOS name space record of a file</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    readonly struct DosFileRecord
    {
        /// <summary>0x00, directory number of the parent directory</summary>
        public readonly int               Subdirectory;
        /// <summary>0x04, attributes</summary>
        public readonly NetWareAttributes FileAttributes;
        /// <summary>0x08, unique ID</summary>
        public readonly byte              UniqueId;
        /// <summary>0x09, flags</summary>
        public readonly DirectoryFlags    Flags;
        /// <summary>0x0A, name space of the record</summary>
        public readonly NameSpace         NameSpace;
        /// <summary>0x0B, length of the name</summary>
        public readonly byte              FileNameLength;
        /// <summary>0x0C, name</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = DOS_NAME_LENGTH)]
        public readonly byte[] FileName;
        /// <summary>0x18, creation date and time</summary>
        public readonly uint CreateDateAndTime;
        /// <summary>0x1C, object ID of the owner</summary>
        public readonly uint OwnerId;
        /// <summary>0x20, last archival date and time</summary>
        public readonly uint LastArchivedDateAndTime;
        /// <summary>0x24, object ID of who archived it last</summary>
        public readonly uint LastArchivedId;
        /// <summary>0x28, last modification date and time</summary>
        public readonly uint LastUpdatedDateAndTime;
        /// <summary>0x2C, object ID of who modified it last</summary>
        public readonly uint LastUpdatedId;
        /// <summary>0x30, size of the data stream</summary>
        public readonly uint FileSize;
        /// <summary>0x34, first cluster of the data stream</summary>
        public readonly uint FirstBlock;
        /// <summary>0x38, directory number of the next trustee record</summary>
        public readonly uint NextTrusteeEntry;
        /// <summary>0x3C, object IDs of the trustees</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)]
        public readonly uint[] Trustees;
        /// <summary>0x4C, look up entry number</summary>
        public readonly uint LookUpEntryNumber;
        /// <summary>0x50, last modification time in seconds</summary>
        public readonly uint LastUpdatedInSeconds;
        /// <summary>0x54, rights of the trustees</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)]
        public readonly ushort[] TrusteeMask;
        /// <summary>0x5C, change reference ID</summary>
        public readonly ushort ChangeReferenceId;
        /// <summary>0x5E, reserved</summary>
        public readonly ushort Reserved;
        /// <summary>0x60, inherited rights mask</summary>
        public readonly ushort MaximumAccessMask;
        /// <summary>0x62, last access date</summary>
        public readonly ushort LastAccessedDate;
        /// <summary>0x64, deletion time</summary>
        public readonly uint   DeletedFileTime;
        /// <summary>0x68, deletion date and time</summary>
        public readonly uint   DeletedDateAndTime;
        /// <summary>0x6C, object ID of who deleted it</summary>
        public readonly uint   DeletedId;
        /// <summary>0x70, record of the list of extended attributes in the extended directory</summary>
        public readonly uint   ExtendedAttributes;
        /// <summary>0x74, deleted block sequence number</summary>
        public readonly uint   DeletedBlockSequenceNumber;
        /// <summary>0x78, directory number of the DOS record</summary>
        public readonly uint   PrimaryEntry;
        /// <summary>0x7C, directory number of the record of the next name space</summary>
        public readonly uint   NameList;
    }

#endregion

#region Nested type: HotFixSector

    /// <summary>Hotfix sector, at sector 32 of the partition and copied at sectors 64, 96 and 128</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    readonly struct HotFixSector
    {
        /// <summary>0x00, <see cref="HOTFIX_SIGNATURE" /></summary>
        public readonly ulong Signature;
        /// <summary>0x08, partition ID</summary>
        public readonly uint  PartitionId;
        /// <summary>0x0C, flags</summary>
        public readonly uint  Flags;
        /// <summary>0x10, date stamp</summary>
        public readonly uint  DateStamp;
        /// <summary>0x14, sectors in the data area</summary>
        public readonly uint  TotalSectors;
        /// <summary>0x18, sectors in the hotfix area, the data area follows it</summary>
        public readonly uint  HotFixSize;
        /// <summary>
        ///     0x1C, sectors of the redirection tables and bad block bitmaps, and of their copies, four for each 1024
        ///     redirection blocks
        /// </summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = HOTFIX_TABLE_ENTRIES * 4)]
        public readonly uint[] HotFixTable;
    }

#endregion

#region Nested type: LongRecord

    /// <summary>Long name space record</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    readonly struct LongRecord
    {
        /// <summary>0x00, directory number of the parent directory</summary>
        public readonly int               Subdirectory;
        /// <summary>0x04, attributes</summary>
        public readonly NetWareAttributes FileAttributes;
        /// <summary>0x08, unique ID</summary>
        public readonly byte              UniqueId;
        /// <summary>0x09, flags</summary>
        public readonly DirectoryFlags    Flags;
        /// <summary>0x0A, name space of the record</summary>
        public readonly NameSpace         NameSpace;
        /// <summary>0x0B, length of the whole name</summary>
        public readonly byte              FileNameLength;
        /// <summary>0x0C, start of the name</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = LONG_NAME_LENGTH)]
        public readonly byte[] FileName;
        /// <summary>0x5C, record in the extended directory with the rest of the name</summary>
        public readonly uint ExtendedSpace;
        /// <summary>0x60, extended directory records used by the rest of the name</summary>
        public readonly byte ExtantsUsed;
        /// <summary>0x61, length of the rest of the name</summary>
        public readonly byte LengthData;
        /// <summary>0x62, reserved</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 18)]
        public readonly byte[] Reserved1;
        /// <summary>0x74, reserved</summary>
        public readonly uint Reserved2;
        /// <summary>0x78, directory number of the DOS record</summary>
        public readonly uint PrimaryEntry;
        /// <summary>0x7C, directory number of the record of the next name space</summary>
        public readonly uint NameList;
    }

#endregion

#region Nested type: MacRecord

    /// <summary>Macintosh name space record</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    readonly struct MacRecord
    {
        /// <summary>0x00, directory number of the parent directory</summary>
        public readonly int               Subdirectory;
        /// <summary>0x04, attributes</summary>
        public readonly NetWareAttributes FileAttributes;
        /// <summary>0x08, unique ID</summary>
        public readonly byte              UniqueId;
        /// <summary>0x09, flags</summary>
        public readonly DirectoryFlags    Flags;
        /// <summary>0x0A, name space of the record</summary>
        public readonly NameSpace         NameSpace;
        /// <summary>0x0B, length of the name</summary>
        public readonly byte              FileNameLength;
        /// <summary>0x0C, name</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = MAC_NAME_LENGTH)]
        public readonly byte[] FileName;
        /// <summary>0x2C, first cluster of the resource fork</summary>
        public readonly uint ResourceFork;
        /// <summary>0x30, size of the resource fork</summary>
        public readonly uint ResourceForkSize;
        /// <summary>0x34, Finder information</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = FINDER_INFO_SIZE)]
        public readonly byte[] FinderInfo;
        /// <summary>0x54, ProDOS information</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = PRODOS_INFO_SIZE)]
        public readonly byte[] ProDosInfo;
        /// <summary>0x5A, directory rights mask</summary>
        public readonly uint   DirRightsMask;
        /// <summary>0x5E, reserved</summary>
        public readonly ushort Reserved0;
        /// <summary>0x60, creation time</summary>
        public readonly uint   CreateTime;
        /// <summary>0x64, backup time</summary>
        public readonly uint   BackupTime;
        /// <summary>0x68, reserved</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 12)]
        public readonly byte[] Reserved1;
        /// <summary>0x74, deleted block sequence number</summary>
        public readonly uint DeletedBlockSequenceNumber;
        /// <summary>0x78, directory number of the DOS record</summary>
        public readonly uint PrimaryEntry;
        /// <summary>0x7C, directory number of the record of the next name space</summary>
        public readonly uint NameList;
    }

#endregion

#region Nested type: NfsRecord

    /// <summary>NFS name space record</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    readonly struct NfsRecord
    {
        /// <summary>0x00, directory number of the parent directory</summary>
        public readonly int               Subdirectory;
        /// <summary>0x04, attributes</summary>
        public readonly NetWareAttributes FileAttributes;
        /// <summary>0x08, unique ID</summary>
        public readonly byte              UniqueId;
        /// <summary>0x09, flags</summary>
        public readonly DirectoryFlags    Flags;
        /// <summary>0x0A, name space of the record</summary>
        public readonly NameSpace         NameSpace;
        /// <summary>0x0B, length of the start of the name kept in the record</summary>
        public readonly byte              FileNameLength;
        /// <summary>0x0C, start of the name</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = NFS_NAME_LENGTH)]
        public readonly byte[] FileName;
        /// <summary>0x34, length of the whole name</summary>
        public readonly byte   TotalFileNameLength;
        /// <summary>0x35, extended directory records used by the rest of the name</summary>
        public readonly byte   ExtantsUsed;
        /// <summary>0x36, record in the extended directory with the rest of the name</summary>
        public readonly uint   StartExtantNumber;
        /// <summary>0x3A, UNIX mode</summary>
        public readonly uint   Mode;
        /// <summary>0x3E, flags</summary>
        public readonly uint   NfsFlags;
        /// <summary>0x42, group ID</summary>
        public readonly uint   Gid;
        /// <summary>0x46, device number</summary>
        public readonly uint   Rdev;
        /// <summary>0x4A, number of links</summary>
        public readonly uint   Nlinks;
        /// <summary>0x4E, link flags</summary>
        public readonly byte   LinkedFlag;
        /// <summary>0x4F, first created</summary>
        public readonly byte   FirstCreated;
        /// <summary>0x50, next hard link</summary>
        public readonly uint   LinkNextDirNo;
        /// <summary>0x54, last hard link</summary>
        public readonly uint   LinkEndDirNo;
        /// <summary>0x58, previous hard link</summary>
        public readonly uint   LinkPrevDirNo;
        /// <summary>0x5C, user ID</summary>
        public readonly uint   Uid;
        /// <summary>0x60, ACS flags</summary>
        public readonly byte   AcsFlags;
        /// <summary>0x61, last access time</summary>
        public readonly ushort LastAccessedTime;
        /// <summary>0x63, reserved</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)]
        public readonly byte[] Reserved;
        /// <summary>0x74, deleted block sequence number</summary>
        public readonly uint DeletedBlockSequenceNumber;
        /// <summary>0x78, directory number of the DOS record</summary>
        public readonly uint PrimaryEntry;
        /// <summary>0x7C, directory number of the record of the next name space</summary>
        public readonly uint NameList;
    }

#endregion

#region Nested type: RootRecord

    /// <summary>Root directory record, the first record of the directory</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    readonly struct RootRecord
    {
        /// <summary>0x00, <c>-3</c></summary>
        public readonly int               Subdirectory;
        /// <summary>0x04, attributes</summary>
        public readonly NetWareAttributes FileAttributes;
        /// <summary>0x08, unique ID</summary>
        public readonly byte              UniqueId;
        /// <summary>0x09, flags</summary>
        public readonly DirectoryFlags    Flags;
        /// <summary>0x0A, name space of the record</summary>
        public readonly NameSpace         NameSpace;
        /// <summary>0x0B, name spaces the volume has</summary>
        public readonly byte              NameSpaceCount;
        /// <summary>
        ///     0x0C, on NetWare 3.x the name spaces, one per byte. On NetWare 4.x the Directory Services object ID followed
        ///     by the name spaces, one per nibble, low nibble first
        /// </summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 10)]
        public readonly byte[] NameSpaceTable;
        /// <summary>0x16, DOS type</summary>
        public readonly byte        DosType;
        /// <summary>0x17, volume flags</summary>
        public readonly VolumeFlags VolumeFlags;
        /// <summary>0x18, creation date and time</summary>
        public readonly uint        CreateDateAndTime;
        /// <summary>0x1C, object ID of the owner</summary>
        public readonly uint        OwnerId;
        /// <summary>0x20, last archival date and time</summary>
        public readonly uint        LastArchivedDateAndTime;
        /// <summary>0x24, object ID of who archived it last</summary>
        public readonly uint        LastArchivedId;
        /// <summary>0x28, last modification date and time</summary>
        public readonly uint        LastModifiedDateAndTime;
        /// <summary>0x2C, directory number of the next trustee record</summary>
        public readonly uint        NextTrusteeEntry;
        /// <summary>0x30, object IDs of the trustees</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)]
        public readonly uint[] Trustees;
        /// <summary>0x50, rights of the trustees</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)]
        public readonly ushort[] TrusteeMask;
        /// <summary>0x60, space restriction</summary>
        public readonly uint   MaximumSpace;
        /// <summary>0x64, inherited rights mask</summary>
        public readonly ushort MaximumAccessMask;
        /// <summary>0x66, first block gone</summary>
        public readonly ushort SubdirectoryFirstBlockGone;
        /// <summary>0x68, first cluster of the extended directory</summary>
        public readonly uint   ExtendedDirectoryChain0;
        /// <summary>0x6C, first cluster of the copy of the extended directory</summary>
        public readonly uint   ExtendedDirectoryChain1;
        /// <summary>0x70, record of the list of extended attributes in the extended directory</summary>
        public readonly uint   ExtendedAttributes;
        /// <summary>0x74, last modification time in seconds</summary>
        public readonly uint   ModifyTimeInSeconds;
        /// <summary>0x78, directory number of the first suballocation record</summary>
        public readonly uint   SubAllocationList;
        /// <summary>0x7C, directory number of the root record of the next name space</summary>
        public readonly uint   NameList;
    }

#endregion

#region Nested type: SubAllocRecord

    /// <summary>Suballocation record, with the first clusters of the chains of 28 bins</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    readonly struct SubAllocRecord
    {
        /// <summary>0x00, <c>-5</c></summary>
        public readonly int    Flag;
        /// <summary>0x04, reserved</summary>
        public readonly uint   Reserved1;
        /// <summary>0x08, ID</summary>
        public readonly byte   Id;
        /// <summary>0x09, sequence number, the first bin is 28 times it</summary>
        public readonly byte   SequenceNumber;
        /// <summary>0x0A, reserved</summary>
        public readonly ushort Reserved2;
        /// <summary>0x0C, directory number of the next suballocation record, 0 if none</summary>
        public readonly uint   SubAllocationList;
        /// <summary>0x10, first cluster of the chain of each bin, 0 if empty</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = BINS_PER_SUBALLOC_RECORD)]
        public readonly uint[] StartingFatChain;
    }

#endregion

#region Nested type: TrusteeRecord

    /// <summary>Trustee record, with the trustees that do not fit in the record of a file or directory</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    readonly struct TrusteeRecord
    {
        /// <summary>0x00, <c>-2</c></summary>
        public readonly int  Flag;
        /// <summary>0x04, attributes</summary>
        public readonly uint Attributes;
        /// <summary>0x08, ID</summary>
        public readonly byte Id;
        /// <summary>0x09, trustees in the record</summary>
        public readonly byte TrusteeCount;
        /// <summary>0x0A, flags</summary>
        public readonly byte Flags;
        /// <summary>0x0B, reserved</summary>
        public readonly byte Reserved1;
        /// <summary>0x0C, directory number of the file or directory</summary>
        public readonly uint Subdirectory;
        /// <summary>0x10, directory number of the next trustee record</summary>
        public readonly uint NextTrusteeEntry;
        /// <summary>0x14, file entry number</summary>
        public readonly uint FileEntryNumber;
        /// <summary>0x18, object IDs of the trustees</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)]
        public readonly uint[] Trustees;
        /// <summary>0x58, rights of the trustees</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)]
        public readonly ushort[] TrusteeMask;
        /// <summary>0x78, reserved</summary>
        public readonly uint Reserved2;
        /// <summary>0x7C, deleted block sequence number</summary>
        public readonly uint DeletedBlockSequenceNumber;
    }

#endregion

#region Nested type: VolumeTableEntry

    /// <summary>Entry of the volume table, one per volume segment in the partition</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    readonly struct VolumeTableEntry
    {
        /// <summary>0x00, volume name, length-prefixed</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)]
        public readonly byte[] VolumeName;
        /// <summary>0x10, segments in the volume minus one</summary>
        public readonly uint LastVolumeSegment;
        /// <summary>0x14, cluster size code in bits 0-7, segments in bits 8-15 and segment number in bits 16-23</summary>
        public readonly uint VolumeSignature;
        /// <summary>0x18, first sector of the segment, relative to the data area</summary>
        public readonly uint VolumeRoot;
        /// <summary>0x1C, sectors in the segment</summary>
        public readonly uint SegmentSectors;
        /// <summary>0x20, clusters in the volume</summary>
        public readonly uint VolumeClusters;
        /// <summary>0x24, first cluster of the volume in the segment</summary>
        public readonly uint SegmentClusterStart;
        /// <summary>0x28, first cluster of the file allocation table</summary>
        public readonly uint FirstFat;
        /// <summary>0x2C, first cluster of the copy of the file allocation table</summary>
        public readonly uint SecondFat;
        /// <summary>0x30, first cluster of the directory</summary>
        public readonly uint FirstDirectory;
        /// <summary>0x34, first cluster of the copy of the directory</summary>
        public readonly uint SecondDirectory;
        /// <summary>0x38, padding</summary>
        public readonly uint Padding;
    }

#endregion
}