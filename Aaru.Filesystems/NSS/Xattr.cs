// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Xattr.cs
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
using System.Linq;
using Aaru.CommonTypes.Enums;

namespace Aaru.Filesystems;

/// <inheritdoc />
public sealed partial class NSS
{
    /// <inheritdoc />
    public ErrorNumber ListXAttr(string path, out List<string> xattrs)
    {
        xattrs = null;

        if(!_mounted) return ErrorNumber.AccessDenied;

        ErrorNumber errno = GetEntry(path, out Beast beast);

        if(errno != ErrorNumber.NoError) return errno;

        xattrs = GetXattrs(beast).Keys.ToList();

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber GetXattr(string path, string xattr, ref byte[] buf)
    {
        if(!_mounted) return ErrorNumber.AccessDenied;

        ErrorNumber errno = GetEntry(path, out Beast beast);

        if(errno != ErrorNumber.NoError) return errno;

        if(!GetXattrs(beast).TryGetValue(xattr, out Func<byte[]> getter)) return ErrorNumber.NoSuchExtendedAttribute;

        byte[] value = getter();

        if(value is null) return ErrorNumber.InvalidArgument;

        buf = value;

        return ErrorNumber.NoError;
    }

    /// <summary>Gets the extended attributes of a beast, with a function that reads each one</summary>
    /// <param name="beast">Beast</param>
    /// <returns>Readers of the extended attributes, by name</returns>
    Dictionary<string, Func<byte[]>> GetXattrs(Beast beast)
    {
        Dictionary<string, Func<byte[]>> xattrs = new(StringComparer.Ordinal);

        uint attributes = (uint)beast.Attributes;

        xattrs[Xattrs.XATTR_NETWARE_ATTRIBUTES] = () => BitConverter.GetBytes(attributes);

        if(beast.Owner is not null && beast.Owner.Any(b => b != 0))
        {
            byte[] owner = beast.Owner;

            xattrs[Xattrs.XATTR_NETWARE_OWNER] = () => owner;
        }

        if(beast.InheritedRights != 0)
        {
            uint rights = beast.InheritedRights;

            xattrs[Xattrs.XATTR_NETWARE_INHERITED_RIGHTS] = () => BitConverter.GetBytes(rights);
        }

        // NSS trustees are 16-byte user IDs, each followed by its 16-bit rights mask
        if(beast.Trustees is { Length: > 0 })
        {
            byte[] trustees = beast.Trustees;

            xattrs[Xattrs.XATTR_NETWARE_TRUSTEES] = () => trustees;
        }

        if(beast.FinderInfo is not null && beast.FinderInfo.Any(b => b != 0))
        {
            byte[] finderInfo = beast.FinderInfo;

            xattrs[Xattrs.XATTR_APPLE_FINDER_INFO] = () => finderInfo;

            // Files start their Finder information with their type and creator
            if(!beast.Attributes.HasFlag(Attributes.Directory))
            {
                byte[] type    = finderInfo[..4];
                byte[] creator = finderInfo[4..8];

                if(type.Any(b => b != 0)) xattrs[Xattrs.XATTR_APPLE_HFS_OSTYPE] = () => type;

                if(creator.Any(b => b != 0)) xattrs[Xattrs.XATTR_APPLE_HFS_CREATOR] = () => creator;
            }
        }

        if(beast.ProDosInfo is not null && beast.ProDosInfo.Any(b => b != 0))
        {
            byte[] proDosInfo = beast.ProDosInfo;

            xattrs[Xattrs.XATTR_NETWARE_PRODOS_INFO] = () => proDosInfo;
        }

        // Data streams and extended attributes are beasts named in their file
        foreach(NameRecord record in GetNames(beast.Zid))
        {
            string name;

            switch(record.NameType)
            {
                case NameType.DataStream:
                    name = record.Name == RESOURCE_FORK_STREAM ? Xattrs.XATTR_APPLE_RESOURCE_FORK
                                                               : STREAM_XATTR_PREFIX + record.Name;

                    break;
                case NameType.ExtendedAttribute:
                    name = Os2Ea.ToXattr(record.Name);

                    break;
                default:
                    continue;
            }

            if(xattrs.ContainsKey(name)) continue;

            ulong zid = record.Zid;

            xattrs[name] = () => GetBeast(zid, out Beast stream) == ErrorNumber.NoError &&
                                 ReadStream(stream, out byte[] data) == ErrorNumber.NoError
                                     ? data
                                     : null;
        }

        return xattrs;
    }
}