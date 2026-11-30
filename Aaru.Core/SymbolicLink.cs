// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : SymbolicLink.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Core algorithms.
//
// --[ Description ] ----------------------------------------------------------
//
//     Creates host symbolic links for symbolic links extracted from
//     filesystems.
//
// --[ License ] --------------------------------------------------------------
//
//     This program is free software: you can redistribute it and/or modify
//     it under the terms of the GNU General Public License as
//     published by the Free Software Foundation, either version 3 of the
//     License, or (at your option) any later version.
//
//     This program is distributed in the hope that it will be useful,
//     but WITHOUT ANY WARRANTY; without even the implied warranty of
//     MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
//     GNU General Public License for more details.
//
//     You should have received a copy of the GNU General Public License
//     along with this program.  If not, see <http://www.gnu.org/licenses/>.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/

using System;
using System.Collections.Generic;
using System.IO;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Sentry;
using FileAttributes = Aaru.CommonTypes.Structs.FileAttributes;

namespace Aaru.Core;

/// <summary>Creates symbolic links in the host filesystem for symbolic links found in a filesystem</summary>
public static class SymbolicLink
{
    /// <summary>
    ///     Reads the symbolic link at <paramref name="fsPath" /> in <paramref name="fs" /> and creates an equivalent
    ///     symbolic link at <paramref name="outputPath" /> in the host filesystem.
    /// </summary>
    /// <param name="fs">Filesystem the symbolic link is in</param>
    /// <param name="fsPath">Path to the symbolic link inside the filesystem</param>
    /// <param name="outputPath">Host path where the symbolic link will be created</param>
    /// <param name="target">Target of the symbolic link, as stored in the filesystem</param>
    /// <returns>Error number</returns>
    public static ErrorNumber Extract(IReadOnlyFilesystem fs, string fsPath, string outputPath, out string target)
    {
        ErrorNumber error = fs.ReadLink(fsPath, out target);

        if(error != ErrorNumber.NoError) return error;

        if(string.IsNullOrEmpty(target)) return ErrorNumber.InvalidArgument;

        try
        {
            if(OperatingSystem.IsWindows())
            {
                string hostTarget = target.Replace('/', '\\');

                // Windows distinguishes symbolic links to files from symbolic links to directories
                if(fs.Stat(ResolveTarget(fsPath, target), out FileEntryInfo stat) == ErrorNumber.NoError &&
                   stat.Attributes.HasFlag(FileAttributes.Directory))
                    Directory.CreateSymbolicLink(outputPath, hostTarget);
                else
                    File.CreateSymbolicLink(outputPath, hostTarget);
            }
            else
                File.CreateSymbolicLink(outputPath, target);
        }
        catch(UnauthorizedAccessException)
        {
            return ErrorNumber.AccessDenied;
        }
        catch(IOException)
        {
            return ErrorNumber.InOutError;
        }
        catch(Exception ex)
        {
            SentrySdk.CaptureException(ex);

            return ErrorNumber.InvalidArgument;
        }

        return ErrorNumber.NoError;
    }

    /// <summary>Checks if the given host path is a symbolic link, even if it points nowhere</summary>
    /// <param name="path">Host path</param>
    /// <returns><c>true</c> if <paramref name="path" /> is a symbolic link</returns>
    public static bool IsSymbolicLink(string path)
    {
        try
        {
            return new FileInfo(path).LinkTarget is not null;
        }
        catch(IOException)
        {
            return false;
        }
        catch(UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Resolves a symbolic link target relative to the link's location inside the filesystem</summary>
    static string ResolveTarget(string linkPath, string target)
    {
        string combined;

        if(target.StartsWith('/'))
            combined = target;
        else
        {
            int lastSlash = linkPath.LastIndexOf('/');
            combined = (lastSlash >= 0 ? linkPath[..lastSlash] : "") + "/" + target;
        }

        List<string> components = [];

        foreach(string component in combined.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            switch(component)
            {
                case ".":
                    continue;
                case "..":
                    if(components.Count > 0) components.RemoveAt(components.Count - 1);

                    continue;
                default:
                    components.Add(component);

                    break;
            }
        }

        return "/" + string.Join('/', components);
    }
}