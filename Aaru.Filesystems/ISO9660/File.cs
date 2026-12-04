// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : File.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : ISO9660 filesystem plugin.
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
// In the loving memory of Facunda "Tata" Suárez Domínguez, R.I.P. 2019/07/24
// ****************************************************************************/

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Helpers;
using Aaru.Logging;
using FileAttributes = Aaru.CommonTypes.Structs.FileAttributes;

namespace Aaru.Filesystems;

public sealed partial class ISO9660
{
    ErrorNumber GetFileEntry(string path, out DecodedDirectoryEntry entry)
    {
        entry = null;

        string cutPath = path.StartsWith("/", StringComparison.Ordinal)
                             ? path[1..].ToLower(CultureInfo.CurrentUICulture)
                             : path.ToLower(CultureInfo.CurrentUICulture);

        string[] pieces = cutPath.Split(['/'], StringSplitOptions.RemoveEmptyEntries);

        if(pieces.Length == 0) return ErrorNumber.InvalidArgument;

        var parentPath = string.Join("/", pieces, 0, pieces.Length - 1);

        if(!_directoryCache.TryGetValue(parentPath, out _))
        {
            ErrorNumber err = OpenDir(parentPath, out IDirNode node);

            if(err != ErrorNumber.NoError) return err;

            CloseDir(node);
        }

        Dictionary<string, DecodedDirectoryEntry> parent;

        if(pieces.Length == 1)
            parent = _rootDirectoryCache;
        else if(!_directoryCache.TryGetValue(parentPath, out parent)) return ErrorNumber.InvalidArgument;

        // Scanning the directory for every lookup made big directories take hours, so index it once. The first entry
        // of names only differing in case wins, as when scanning.
        if(!_directoryIndex.TryGetValue(parent, out Dictionary<string, DecodedDirectoryEntry> index))
        {
            index = new Dictionary<string, DecodedDirectoryEntry>(StringComparer.CurrentCultureIgnoreCase);

            foreach(KeyValuePair<string, DecodedDirectoryEntry> child in parent) index.TryAdd(child.Key, child.Value);

            _directoryIndex[parent] = index;
        }

        if(index.TryGetValue(pieces[^1], out entry)) return ErrorNumber.NoError;

        if(!_joliet && !pieces[^1].EndsWith(";1", StringComparison.Ordinal) &&
           index.TryGetValue(pieces[^1] + ";1", out entry))
            return ErrorNumber.NoError;

        return ErrorNumber.NoSuchFile;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    ErrorNumber ReadSingleExtent(long size, uint startingSector, out byte[] buffer, bool interleaved = false,
                                 byte fileNumber = 0) => ReadWithExtents(0,
                                                                         size,
                                                                         [(startingSector, (uint)size)],
                                                                         interleaved,
                                                                         fileNumber,
                                                                         out buffer);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    ErrorNumber ReadSingleExtent(long offset,              long size, uint startingSector, out byte[] buffer,
                                 bool interleaved = false, byte fileNumber = 0) => ReadWithExtents(offset,
        size,
        [(startingSector, (uint)size)],
        interleaved,
        fileNumber,
        out buffer);

    // Cannot think how to make this faster, as we don't know the mode sector until it is read, but we have size in bytes
    ErrorNumber ReadWithExtents(long offset,     long size, List<(uint extent, uint size)> extents, bool interleaved,
                                byte fileNumber, out byte[] buffer)
    {
        // Allocate the result once and copy each sector directly into its slice
        var  result      = new byte[size];
        long written     = 0;
        long extentStart = 0;

        for(var i = 0; i < extents.Count; i++)
        {
            if(extentStart + extents[i].size <= offset)
            {
                extentStart += extents[i].size;

                continue;
            }

            long offsetInExtent      = offset > extentStart ? offset - extentStart : 0;
            var  currentExtentSector = (uint)(offsetInExtent / 2048);
            long leftExtentSize      = extents[i].size - currentExtentSector * 2048;

            while(leftExtentSize > 0)
            {
                ErrorNumber errno = ReadSector(extents[i].extent + currentExtentSector,
                                               out byte[] sector,
                                               interleaved,
                                               fileNumber);

                if(errno != ErrorNumber.NoError)
                {
                    buffer = written == size ? result : result[..(int)written];

                    return errno;
                }

                if(sector is null)
                {
                    currentExtentSector++;
                    leftExtentSize -= 2048;

                    continue;
                }

                long sectorStart = (long)currentExtentSector * 2048;

                if(offsetInExtent > sectorStart + sector.Length)
                {
                    currentExtentSector++;
                    leftExtentSize -= sector.Length;

                    continue;
                }

                int skip   = offsetInExtent > sectorStart ? (int)(offsetInExtent - sectorStart) : 0;
                var toCopy = (int)Math.Min(sector.Length - skip, size - written);

                if(toCopy > 0)
                {
                    Array.Copy(sector, skip, result, written, toCopy);
                    written += toCopy;
                }

                currentExtentSector++;
                leftExtentSize -= sector.Length;

                if(written >= size) break;
            }

            extentStart += extents[i].size;

            if(written >= size) break;
        }

        buffer = written == size ? result : result[..(int)written];

        return ErrorNumber.NoError;
    }

    byte[] ReadSubheaderWithExtents(List<(uint extent, uint size)> extents, bool copy)
    {
        var ms = new MemoryStream();

        for(var i = 0; i < extents.Count; i++)
        {
            long leftExtentSize      = extents[i].size;
            uint currentExtentSector = 0;

            while(leftExtentSize > 0)
            {
                ErrorNumber errno = _image.ReadSectorTag((extents[i].extent + currentExtentSector) * _blockSize / 2048,
                                                         false,
                                                         SectorTagType.CdSectorSubHeader,
                                                         out byte[] fullSector);

                if(errno != ErrorNumber.NoError) return null;

                ms.Write(fullSector, copy ? 0 : 4, 4);

                currentExtentSector++;
                leftExtentSize -= 2048;
            }
        }

        return ms.ToArray();
    }

#region IReadOnlyFilesystem Members

    /// <inheritdoc />
    public ErrorNumber OpenFile(string path, out IFileNode node)
    {
        node = null;

        if(!_mounted) return ErrorNumber.AccessDenied;

        ErrorNumber err = GetFileEntry(path, out DecodedDirectoryEntry entry);

        if(err != ErrorNumber.NoError) return err;

        if(entry.Flags.HasFlag(FileFlags.Directory) && !_debug) return ErrorNumber.IsDirectory;

        if(entry.Extents is null) return ErrorNumber.InvalidArgument;

        node = new Iso9660FileNode
        {
            Path   = path,
            Length = VirtualFileLength(entry),
            Offset = 0,
            Dentry = entry
        };

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber CloseFile(IFileNode node)
    {
        if(!_mounted) return ErrorNumber.AccessDenied;

        if(node is not Iso9660FileNode mynode) return ErrorNumber.InvalidArgument;

        mynode.Dentry = null;

        return ErrorNumber.NoError;
    }

    // TODO: Resolve symbolic link
    /// <inheritdoc />
    public ErrorNumber ReadFile(IFileNode node, long length, byte[] buffer, out long read)
    {
        read = 0;

        if(!_mounted) return ErrorNumber.AccessDenied;

        if(buffer is null || buffer.Length < length) return ErrorNumber.InvalidArgument;

        if(node is not Iso9660FileNode mynode) return ErrorNumber.InvalidArgument;

        read = length;

        if(length + mynode.Offset >= mynode.Length) read = mynode.Length - mynode.Offset;

        // Handle zisofs compressed files
        if(mynode.Dentry.Zisofs is not null)
        {
            ErrorNumber err = ReadZisofsFile(mynode.Offset, read, mynode.Dentry, out byte[] buf);

            if(err != ErrorNumber.NoError)
            {
                read = 0;

                return err;
            }

            Array.Copy(buf, 0, buffer, 0, Math.Min(buf.Length, (int)read));
            read = Math.Min(buf.Length, read);

            node.Offset += read;

            return ErrorNumber.NoError;
        }

        // Handle Rock Ridge sparse files
        if(mynode.Dentry.RripSparseSize is not null)
        {
            ErrorNumber err = ReadSparseFile(mynode.Offset, read, mynode.Dentry, out byte[] buf);

            if(err != ErrorNumber.NoError)
            {
                read = 0;

                return err;
            }

            Array.Copy(buf, 0, buffer, 0, Math.Min(buf.Length, (int)read));
            read = Math.Min(buf.Length, read);

            node.Offset += read;

            return ErrorNumber.NoError;
        }

        long offset = mynode.Offset + mynode.Dentry.XattrLength * _blockSize;

        if(mynode.Dentry.CdiSystemArea?.attributes.HasFlag(CdiAttributes.DigitalAudio) != true ||
           mynode.Dentry.Extents.Count                                                 != 1)
        {
            ErrorNumber err = ReadWithExtents(offset,
                                              read,
                                              mynode.Dentry.Extents,
                                              mynode.Dentry.XA?.signature == XA_MAGIC &&
                                              mynode.Dentry.XA?.attributes.HasFlag(XaAttributes.Interleaved) == true,
                                              mynode.Dentry.XA?.filenumber ?? 0,
                                              out byte[] buf);

            if(err != ErrorNumber.NoError)
            {
                read = 0;

                return err;
            }

            Array.Copy(buf, 0, buffer, 0, Math.Min(buf.Length, (int)read));
            read = Math.Min(buf.Length, read);

            node.Offset += read;

            return ErrorNumber.NoError;
        }

        try
        {
            long firstSector    = offset                  / 2352;
            long offsetInSector = offset                  % 2352;
            long sizeInSectors  = (read + offsetInSector) / 2352;

            if((read + offsetInSector) % 2352 > 0) sizeInSectors++;

            ErrorNumber errno = _image.ReadSectorsLong((ulong)(mynode.Dentry.Extents[0].extent + firstSector),
                                                       false,
                                                       (uint)sizeInSectors,
                                                       out byte[] buf,
                                                       out _);

            if(errno != ErrorNumber.NoError)
            {
                read = 0;

                return errno;
            }

            Array.Copy(buf, offsetInSector, buffer, 0, read);

            node.Offset += read;

            return ErrorNumber.NoError;
        }
        catch(Exception ex)
        {
            AaruLogging.Debug(MODULE_NAME, Localization.Exception_reading_CD_i_audio_file);
            AaruLogging.Exception(ex, Localization.Exception_reading_CD_i_audio_file);

            read = 0;

            return ErrorNumber.UnexpectedException;
        }
    }

    /// <inheritdoc />
    public ErrorNumber Stat(string path, out FileEntryInfo stat)
    {
        stat = null;

        if(!_mounted) return ErrorNumber.AccessDenied;

        ErrorNumber err = GetFileEntry(path, out DecodedDirectoryEntry entry);

        if(err != ErrorNumber.NoError) return err;

        // For zisofs compressed and Rock Ridge sparse files, use the decoded size
        long fileLength = VirtualFileLength(entry);

        stat = new FileEntryInfo
        {
            Attributes       = new FileAttributes(),
            Blocks           = fileLength / 2048,
            BlockSize        = 2048,
            Length           = fileLength,
            Links            = 1,
            LastWriteTimeUtc = entry.Timestamp
        };

        // The extent is unique on the disc, unlike the XA file number or the Rock Ridge file serial number, that some
        // writers repeat for different files
        if(entry.Extents?.Count > 0) stat.Inode = entry.Extents[0].extent;

        if(fileLength % 2048 > 0) stat.Blocks++;

        if(entry.Zisofs is not null) stat.Attributes |= FileAttributes.Compressed;

        // Only the encoded file section takes space on disc
        if(entry.RripSparseSize is not null)
        {
            stat.Attributes |= FileAttributes.Sparse;
            stat.Blocks     =  (long)((entry.Size + 2047) / 2048);
        }

        if(entry.Flags.HasFlag(FileFlags.Directory)) stat.Attributes |= FileAttributes.Directory;

        if(entry.Flags.HasFlag(FileFlags.Hidden)) stat.Attributes |= FileAttributes.Hidden;

        if(entry.FinderInfo?.fdFlags.HasFlag(AppleCommon.FinderFlags.kIsAlias) == true)
            stat.Attributes |= FileAttributes.Alias;

        if(entry.FinderInfo?.fdFlags.HasFlag(AppleCommon.FinderFlags.kIsInvisible) == true)
            stat.Attributes |= FileAttributes.Hidden;

        if(entry.FinderInfo?.fdFlags.HasFlag(AppleCommon.FinderFlags.kHasBeenInited) == true)
            stat.Attributes |= FileAttributes.HasBeenInited;

        if(entry.FinderInfo?.fdFlags.HasFlag(AppleCommon.FinderFlags.kHasCustomIcon) == true)
            stat.Attributes |= FileAttributes.HasCustomIcon;

        if(entry.FinderInfo?.fdFlags.HasFlag(AppleCommon.FinderFlags.kHasNoINITs) == true)
            stat.Attributes |= FileAttributes.HasNoINITs;

        if(entry.FinderInfo?.fdFlags.HasFlag(AppleCommon.FinderFlags.kIsOnDesk) == true)
            stat.Attributes |= FileAttributes.IsOnDesk;

        if(entry.FinderInfo?.fdFlags.HasFlag(AppleCommon.FinderFlags.kIsShared) == true)
            stat.Attributes |= FileAttributes.Shared;

        if(entry.FinderInfo?.fdFlags.HasFlag(AppleCommon.FinderFlags.kIsStationery) == true)
            stat.Attributes |= FileAttributes.Stationery;

        if(entry.FinderInfo?.fdFlags.HasFlag(AppleCommon.FinderFlags.kHasBundle) == true)
            stat.Attributes |= FileAttributes.Bundle;

        // Named "system file" by the Apple extensions to ISO 9660, before System 7 reused it as name locked
        if(entry.FinderInfo?.fdFlags.HasFlag(AppleCommon.FinderFlags.kNameLocked) == true)
            stat.Attributes |= FileAttributes.System;

        if(entry.AppleIcon != null) stat.Attributes |= FileAttributes.HasCustomIcon;

        if(entry.AcornSystemArea?.IsLocked == true) stat.Attributes |= FileAttributes.ReadOnly;

        if(entry.XA != null)
        {
            if(entry.XA.Value.attributes.HasFlag(XaAttributes.GroupExecute)) stat.Mode |= 8;

            if(entry.XA.Value.attributes.HasFlag(XaAttributes.GroupRead)) stat.Mode |= 32;

            if(entry.XA.Value.attributes.HasFlag(XaAttributes.OwnerExecute)) stat.Mode |= 64;

            if(entry.XA.Value.attributes.HasFlag(XaAttributes.OwnerRead)) stat.Mode |= 256;

            if(entry.XA.Value.attributes.HasFlag(XaAttributes.SystemExecute)) stat.Mode |= 1;

            if(entry.XA.Value.attributes.HasFlag(XaAttributes.SystemRead)) stat.Mode |= 4;

            stat.UID = entry.XA.Value.user;
            stat.GID = entry.XA.Value.group;
        }

        if(entry.PosixAttributes != null)
        {
            stat.Mode = (uint?)entry.PosixAttributes.Value.st_mode & 0x0FFF;

            stat.Attributes |= PosixFileType(entry.PosixAttributes.Value.st_mode);

            stat.Links = entry.PosixAttributes.Value.st_nlink;
            stat.UID   = entry.PosixAttributes.Value.st_uid;
            stat.GID   = entry.PosixAttributes.Value.st_gid;
        }
        else if(entry.PosixAttributesOld != null)
        {
            stat.Mode = (uint?)entry.PosixAttributesOld.Value.st_mode & 0x0FFF;

            stat.Attributes |= PosixFileType(entry.PosixAttributesOld.Value.st_mode);

            stat.Links = entry.PosixAttributesOld.Value.st_nlink;
            stat.UID   = entry.PosixAttributesOld.Value.st_uid;
            stat.GID   = entry.PosixAttributesOld.Value.st_gid;
        }

        if(entry.AmigaProtection != null)
        {
            // The "PX" entry is the POSIX view of the file, "AS" only replaces it when it is missing
            if(entry.PosixAttributes == null && entry.PosixAttributesOld == null)
                stat.Mode = AmigaProtectionToMode(entry.AmigaProtection.Value);

            if(entry.AmigaProtection.Value.Protection.HasFlag(AmigaAttributes.Archive))
                stat.Attributes |= FileAttributes.Archive;

            // Pure (reentrant) executables can be made resident, mapped as in the AmigaDOS filesystem
            if(entry.AmigaProtection.Value.Protection.HasFlag(AmigaAttributes.Reentrant))
                stat.Attributes |= FileAttributes.System;
        }

        if(entry.PosixDeviceNumber != null)
        {
            stat.DeviceNo = ((ulong)entry.PosixDeviceNumber.Value.dev_t_high << 32) +
                            entry.PosixDeviceNumber.Value.dev_t_low;
        }

        // RRIP 4.1.6, without a "TF" field the POSIX times are all the recording date of the directory record
        if(entry.PosixAttributes != null || entry.PosixAttributesOld != null)
        {
            stat.AccessTimeUtc       = entry.Timestamp;
            stat.StatusChangeTimeUtc = entry.Timestamp;
        }

        if(entry.RripCreation != null) stat.CreationTimeUtc = DecodeIsoDateTime(entry.RripCreation);

        if(entry.RripModify != null) stat.LastWriteTimeUtc = DecodeIsoDateTime(entry.RripModify);

        if(entry.RripAccess != null) stat.AccessTimeUtc = DecodeIsoDateTime(entry.RripAccess);

        if(entry.RripAttributeChange != null) stat.StatusChangeTimeUtc = DecodeIsoDateTime(entry.RripAttributeChange);

        if(entry.RripBackup != null) stat.BackupTimeUtc = DecodeIsoDateTime(entry.RripBackup);

        if(entry.SymbolicLink != null) stat.Attributes |= FileAttributes.Symlink;

        if(entry.XattrLength == 0 || _cdi || _highSierra) return ErrorNumber.NoError;

        if(entry.CdiSystemArea != null)
        {
            stat.UID = entry.CdiSystemArea.Value.owner;
            stat.GID = entry.CdiSystemArea.Value.group;

            if(entry.CdiSystemArea.Value.attributes.HasFlag(CdiAttributes.GroupExecute)) stat.Mode |= 8;

            if(entry.CdiSystemArea.Value.attributes.HasFlag(CdiAttributes.GroupRead)) stat.Mode |= 32;

            if(entry.CdiSystemArea.Value.attributes.HasFlag(CdiAttributes.OtherExecute)) stat.Mode |= 1;

            if(entry.CdiSystemArea.Value.attributes.HasFlag(CdiAttributes.OtherRead)) stat.Mode |= 4;

            if(entry.CdiSystemArea.Value.attributes.HasFlag(CdiAttributes.OwnerExecute)) stat.Mode |= 64;

            if(entry.CdiSystemArea.Value.attributes.HasFlag(CdiAttributes.OwnerRead)) stat.Mode |= 256;
        }

        if(entry.Extents.Count == 0) return ErrorNumber.NoError;

        ErrorNumber errno = ReadSingleExtent(entry.XattrLength * _blockSize, entry.Extents[0].extent, out byte[] ea);

        if(errno != ErrorNumber.NoError) return ErrorNumber.NoError;

        ExtendedAttributeRecord ear = Marshal.ByteArrayToStructureLittleEndian<ExtendedAttributeRecord>(ea);

        stat.UID = ear.owner;
        stat.GID = ear.group;

        stat.Mode = 0;

        if(ear.permissions.HasFlag(Permissions.GroupExecute)) stat.Mode |= 8;

        if(ear.permissions.HasFlag(Permissions.GroupRead)) stat.Mode |= 32;

        if(ear.permissions.HasFlag(Permissions.OwnerExecute)) stat.Mode |= 64;

        if(ear.permissions.HasFlag(Permissions.OwnerRead)) stat.Mode |= 256;

        if(ear.permissions.HasFlag(Permissions.OtherExecute)) stat.Mode |= 1;

        if(ear.permissions.HasFlag(Permissions.OtherRead)) stat.Mode |= 4;

        stat.CreationTimeUtc  = DateHandlers.Iso9660ToDateTime(ear.creation_date);
        stat.LastWriteTimeUtc = DateHandlers.Iso9660ToDateTime(ear.modification_date);

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadLink(string path, out string dest)
    {
        dest = null;

        ErrorNumber err = GetFileEntry(path, out DecodedDirectoryEntry entry);

        if(err != ErrorNumber.NoError) return err;

        if(entry.SymbolicLink is null) return ErrorNumber.InvalidArgument;

        dest = entry.SymbolicLink;

        return ErrorNumber.NoError;
    }

    /// <summary>Converts the protection bits of the Amiga "AS" Rock Ridge extension to a POSIX mode</summary>
    static uint AmigaProtectionToMode(AmigaProtection protection)
    {
        uint mode = 0;

        // Owner bits are set when the action is NOT allowed, as in AmigaOS
        if(!protection.Protection.HasFlag(AmigaAttributes.OwnerRead)) mode |= 256;

        if(!protection.Protection.HasFlag(AmigaAttributes.OwnerWrite)) mode |= 128;

        if(!protection.Protection.HasFlag(AmigaAttributes.OwnerExec)) mode |= 64;

        if(protection.Multiuser.HasFlag(AmigaMultiuser.GroupRead)) mode |= 32;

        if(protection.Multiuser.HasFlag(AmigaMultiuser.GroupWrite)) mode |= 16;

        if(protection.Multiuser.HasFlag(AmigaMultiuser.GroupExec)) mode |= 8;

        if(protection.Multiuser.HasFlag(AmigaMultiuser.OtherRead)) mode |= 4;

        if(protection.Multiuser.HasFlag(AmigaMultiuser.OtherWrite)) mode |= 2;

        if(protection.Multiuser.HasFlag(AmigaMultiuser.OtherExec)) mode |= 1;

        return mode;
    }

    /// <summary>Gets the length of the file contents, once decompressed or decoded</summary>
    static long VirtualFileLength(DecodedDirectoryEntry entry)
    {
        if(entry.Zisofs is not null) return entry.Zisofs.Value.uncomp_len;

        return entry.RripSparseSize is not null ? (long)entry.RripSparseSize.Value : (long)entry.Size;
    }

    /// <summary>Gets the file type attribute from the S_IFMT bits of a Rock Ridge POSIX file mode</summary>
    static FileAttributes PosixFileType(PosixMode mode)
    {
        return (mode & PosixMode.TypeMask) switch
               {
                   PosixMode.Block     => FileAttributes.BlockDevice,
                   PosixMode.Character => FileAttributes.CharDevice,
                   PosixMode.Pipe      => FileAttributes.Pipe,
                   PosixMode.Socket    => FileAttributes.Socket,
                   PosixMode.Symlink   => FileAttributes.Symlink,
                   _                   => FileAttributes.None
               };
    }

#endregion
}