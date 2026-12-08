// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Os2Ea.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : OS/2 extended attribute naming.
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

namespace Aaru.Filesystems;

/// <summary>Maps OS/2 extended attribute names to and from the extended attribute names Aaru exposes</summary>
static class Os2Ea
{
    /// <summary>Prefix given to the OS/2 extended attributes whose name starts with a dot</summary>
    const string PREFIX = "com.microsoft.os2";

    /// <summary>Converts an OS/2 extended attribute name to an extended attribute name</summary>
    /// <param name="eaName">The OS/2 extended attribute name</param>
    /// <returns>The extended attribute name</returns>
    internal static string ToXattr(string eaName)
    {
        if(string.IsNullOrEmpty(eaName)) return eaName;

        // .CLASSINFO becomes the workplace shell class info xattr
        if(eaName.Equals(".CLASSINFO", StringComparison.OrdinalIgnoreCase)) return Xattrs.XATTR_WORKPLACE_CLASSINFO;

        // EAs starting with "." get prefixed with com.microsoft.os2
        if(eaName.StartsWith(".", StringComparison.Ordinal)) return $"{PREFIX}{eaName}";

        // Other EA names are left untouched
        return eaName;
    }

    /// <summary>Converts an extended attribute name back to an OS/2 extended attribute name</summary>
    /// <param name="xattr">The extended attribute name</param>
    /// <returns>The OS/2 extended attribute name</returns>
    internal static string FromXattr(string xattr)
    {
        if(string.IsNullOrEmpty(xattr)) return xattr;

        // Workplace shell class info becomes .CLASSINFO
        if(xattr.Equals(Xattrs.XATTR_WORKPLACE_CLASSINFO, StringComparison.Ordinal)) return ".CLASSINFO";

        // Remove com.microsoft.os2 prefix if present
        if(xattr.StartsWith(PREFIX + ".", StringComparison.Ordinal)) return xattr[PREFIX.Length..];

        // Other xattr names are left untouched
        return xattr;
    }
}