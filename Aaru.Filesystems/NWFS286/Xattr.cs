// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Xattr.cs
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
using Aaru.CommonTypes.Enums;
using Aaru.Helpers;

namespace Aaru.Filesystems;

/// <inheritdoc />
public sealed partial class NWFS286
{
    /// <inheritdoc />
    public ErrorNumber ListXAttr(string path, out List<string> xattrs)
    {
        xattrs = null;

        if(!_mounted) return ErrorNumber.AccessDenied;

        ErrorNumber errno = GetEntry(path, out Entry entry);

        if(errno != ErrorNumber.NoError) return errno;

        xattrs = GetXattrs(entry).Keys.ToList();

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber GetXattr(string path, string xattr, ref byte[] buf)
    {
        if(!_mounted) return ErrorNumber.AccessDenied;

        ErrorNumber errno = GetEntry(path, out Entry entry);

        if(errno != ErrorNumber.NoError) return errno;

        if(!GetXattrs(entry).TryGetValue(xattr, out Func<byte[]> getter)) return ErrorNumber.NoSuchExtendedAttribute;

        byte[] value = getter();

        if(value is null) return ErrorNumber.InvalidArgument;

        buf = value;

        return ErrorNumber.NoError;
    }

    /// <summary>Gets the extended attributes of an entry, with a function that reads each one</summary>
    /// <param name="entry">Entry</param>
    /// <returns>Readers of the extended attributes, by name</returns>
    Dictionary<string, Func<byte[]>> GetXattrs(Entry entry)
    {
        Dictionary<string, Func<byte[]>> xattrs = new(StringComparer.Ordinal);

        int    offset = EntryOffset(entry.Number);
        byte[] record = GetDirStampRecord(entry.Number);

        // The attributes and the extended attributes of files are the two low bytes of the NetWare 386 attributes
        uint attributes = _directory[offset + 0x10];

        if(!entry.IsDirectory) attributes |= (uint)_directory[offset + 0x11] << 8;

        xattrs[Xattrs.XATTR_NETWARE_ATTRIBUTES] = () => BitConverter.GetBytes(attributes);

        // Directories keep their owner in their entry, files in DIRSTAMP.SYS
        uint owner = entry.IsDirectory
                         ? BigEndianBitConverter.ToUInt32(_directory, offset + 0x16)
                         : record is null
                             ? 0
                             : BigEndianBitConverter.ToUInt32(record, 0);

        if(owner != 0) xattrs[Xattrs.XATTR_NETWARE_OWNER] = () => BitConverter.GetBytes(owner);

        if(entry.IsDirectory)
        {
            ushort maximumRights = _directory[offset + 0x11];

            xattrs[Xattrs.XATTR_NETWARE_INHERITED_RIGHTS] = () => BitConverter.GetBytes(maximumRights);

            byte[] trustees = GetTrustees(BigEndianBitConverter.ToUInt16(_directory, offset + 0x1E), entry.Number);

            if(trustees.Length > 0) xattrs[Xattrs.XATTR_NETWARE_TRUSTEES] = () => trustees;
        }

        if(record is not null) AddMacXattrs(entry, record, xattrs);

        return xattrs;
    }

    /// <summary>Adds the Macintosh Finder information, ProDOS information and resource fork</summary>
    /// <param name="entry">Entry</param>
    /// <param name="record">Its record of DIRSTAMP.SYS</param>
    /// <param name="xattrs">Extended attributes</param>
    void AddMacXattrs(Entry entry, byte[] record, Dictionary<string, Func<byte[]>> xattrs)
    {
        byte[] finderInfo = record.AsSpan(0x20, FINDER_INFO_SIZE).ToArray();

        if(finderInfo.Any(static b => b != 0))
        {
            xattrs[Xattrs.XATTR_APPLE_FINDER_INFO] = () => finderInfo;

            // Files start their Finder information with their type and creator, as stored by the Macintosh
            if(!entry.IsDirectory)
            {
                byte[] type    = finderInfo[..4];
                byte[] creator = finderInfo[4..8];

                if(type.Any(static b => b != 0)) xattrs[Xattrs.XATTR_APPLE_HFS_OSTYPE] = () => type;

                if(creator.Any(static b => b != 0)) xattrs[Xattrs.XATTR_APPLE_HFS_CREATOR] = () => creator;
            }
        }

        byte[] proDosInfo = record.AsSpan(0x10, PRODOS_INFO_SIZE).ToArray();

        if(proDosInfo.Any(static b => b != 0)) xattrs[Xattrs.XATTR_NETWARE_PRODOS_INFO] = () => proDosInfo;

        if(entry.IsDirectory || entry.ResourceForkEntry == 0) return;

        int forkOffset = EntryOffset(entry.ResourceForkEntry);

        if(BigEndianBitConverter.ToUInt32(_directory, forkOffset + 0x12) == 0) return;

        xattrs[Xattrs.XATTR_APPLE_RESOURCE_FORK] = () =>
        {
            if(GetEntryStream(entry.ResourceForkEntry, out DataStream stream) != ErrorNumber.NoError) return null;

            return ReadStream(stream, out byte[] data) == ErrorNumber.NoError ? data : null;
        };
    }

    /// <summary>Gets the trustees of a directory</summary>
    /// <param name="first">Entry number of its first trustee entry, 0 if none</param>
    /// <param name="directory">Entry number of the directory</param>
    /// <returns>Pairs of a 32-bit object ID and a 16-bit rights mask, little-endian</returns>
    byte[] GetTrustees(uint first, uint directory)
    {
        List<byte>    list  = [];
        HashSet<uint> seen  = [];
        uint          count = (uint)(_directory.Length / ENTRY_SIZE);
        uint          next  = first;

        while(next != 0 && next < count && seen.Add(next) && GetEntryType(next) == EntryType.Trustee)
        {
            int offset = EntryOffset(next);

            if(BigEndianBitConverter.ToUInt16(_directory, offset + 0x1C) != directory) break;

            for(int i = 0; i < TRUSTEES_PER_ENTRY; i++)
            {
                uint id = BigEndianBitConverter.ToUInt32(_directory, offset + 2 + i * 4);

                if(id == 0) continue;

                list.AddRange(BitConverter.GetBytes(id));
                list.AddRange(BitConverter.GetBytes((ushort)_directory[offset + 0x16 + i]));
            }

            next = BigEndianBitConverter.ToUInt16(_directory, offset + 0x1E);
        }

        return list.ToArray();
    }
}