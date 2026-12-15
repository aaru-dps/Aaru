// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : RemoteFloppyBoards.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Aaru Remote.
//
// --[ Description ] ----------------------------------------------------------
//
//     Floppy boards on Aaru Remote servers.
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

namespace Aaru.Devices.Remote;

/// <summary>Floppy boards attached to aaruremote servers, and the URIs that name them</summary>
public static class RemoteFloppyBoards
{
    /// <summary>The URI of a board on a server</summary>
    /// <param name="authority">Host, and port if not the default, the server is reached at</param>
    /// <param name="path">Path of the board on the server, as listed</param>
    /// <returns>The URI, <c>aaru://host/path</c></returns>
    public static string BoardUri(string authority, string path)
    {
        return path.StartsWith('/') ? $"aaru://{authority}{path}" : $"aaru://{authority}/{path}";
    }

    /// <summary>Splits a remote URI into the server and the path on it, as storage devices are named</summary>
    /// <param name="uri">The URI, <c>aaru://host/path</c></param>
    /// <param name="aaruUri">The server's URI</param>
    /// <param name="path">The path on the server</param>
    /// <returns><c>true</c> if the URI names something on a server</returns>
    public static bool TryParseUri(string uri, out Uri aaruUri, out string path)
    {
        path = null;

        if(uri is null                                           ||
           !Uri.TryCreate(uri, UriKind.Absolute, out aaruUri) ||
           aaruUri.Scheme is not ("aaru" or "dic"))
        {
            aaruUri = null;

            return false;
        }

        // As the URI is written: Uri.AbsolutePath would turn backslashes into slashes
        int schemeEnd = uri.IndexOf("://", StringComparison.Ordinal);
        int pathStart = schemeEnd < 0 ? -1 : uri.IndexOfAny(['/', '\\'], schemeEnd + 3);

        path = pathStart < 0 ? aaruUri.AbsolutePath : uri[pathStart..];

        if(path.StartsWith('/')) path = path[1..];

        if(path.StartsWith("dev", StringComparison.Ordinal)) path = $"/{path}";

        return path.Length > 0;
    }
}