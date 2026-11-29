// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : ZZZNoFilter.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Filters.
//
// --[ Description ] ----------------------------------------------------------
//
//     Provides a filter to open single files.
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
using System.IO;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.Logging;

namespace Aaru.Filters;

/// <inheritdoc />
/// <summary>No filter for reading files not recognized by any filter</summary>
public sealed class ZZZNoFilter : IFilter
{
    const string MODULE_NAME = "No filter";
    Stream       _dataStream;
    string       _rsrcPath;

#region IFilter Members

    /// <inheritdoc />
    public string Name => Localization.ZZZNoFilter_Name;

    /// <inheritdoc />
    public Guid Id => new("12345678-AAAA-BBBB-CCCC-123456789000");

    /// <inheritdoc />
    public string Author => Authors.NataliaPortillo;

    /// <inheritdoc />
    public void Close()
    {
        _dataStream?.Close();
        _dataStream        = null;
        _rsrcPath          = null;
        ResourceForkLength = 0;
        BasePath           = null;
    }

    /// <inheritdoc />
    public string BasePath { get; private set; }

    /// <inheritdoc />
    public Stream GetDataForkStream() => _dataStream;

    /// <inheritdoc />
    public string Path => BasePath;

    /// <inheritdoc />
    public Stream GetResourceForkStream()
    {
        if(_rsrcPath is null) return null;

        return new FileStream(_rsrcPath, FileMode.Open, FileAccess.Read, FileShare.Read);
    }

    /// <inheritdoc />
    public bool HasResourceFork => ResourceForkLength > 0;

    /// <inheritdoc />
    public bool Identify(byte[] buffer) => buffer is { Length: > 0 };

    /// <inheritdoc />
    public bool Identify(Stream stream) => stream is { Length: > 0 };

    /// <inheritdoc />
    public bool Identify(string path) => File.Exists(path);

    /// <inheritdoc />
    public ErrorNumber Open(byte[] buffer)
    {
        _dataStream        = new MemoryStream(buffer);
        _rsrcPath          = null;
        ResourceForkLength = 0;
        BasePath           = null;
        CreationTime       = DateTime.UtcNow;
        LastWriteTime      = CreationTime;

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber Open(Stream stream)
    {
        _dataStream        = stream;
        _rsrcPath          = null;
        ResourceForkLength = 0;
        BasePath           = null;
        CreationTime       = DateTime.UtcNow;
        LastWriteTime      = CreationTime;

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber Open(string path)
    {
        _dataStream = new FileStream(path, FileMode.Open, FileAccess.Read);
        BasePath    = System.IO.Path.GetFullPath(path);
        var fi = new FileInfo(path);
        CreationTime  = fi.CreationTimeUtc;
        LastWriteTime = fi.LastWriteTimeUtc;

        _rsrcPath          = null;
        ResourceForkLength = 0;

        string rsrcPath;

        // macOS exposes the native resource fork as a named fork pseudo-path, while on Windows
        // Services for Macintosh (and SMB servers serving Mac clients) store it in an alternate data stream
        if(OperatingSystem.IsMacOS())
            rsrcPath = System.IO.Path.Combine(BasePath, "..namedfork", "rsrc");
        else if(OperatingSystem.IsWindows())
            rsrcPath = BasePath + ":AFP_Resource";
        else
            return ErrorNumber.NoError;

        try
        {
            using var rsrcStream = new FileStream(rsrcPath, FileMode.Open, FileAccess.Read, FileShare.Read);

            if(rsrcStream.Length <= 0) return ErrorNumber.NoError;

            _rsrcPath          = rsrcPath;
            ResourceForkLength = rsrcStream.Length;
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            // Volume does not support named forks or fork is not readable, treat as having no resource fork
            AaruLogging.Debug(MODULE_NAME, "Could not access resource fork: {0}", ex.Message);
        }

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public DateTime CreationTime { get; private set; }

    /// <inheritdoc />
    public long DataForkLength => _dataStream.Length;

    /// <inheritdoc />
    public DateTime LastWriteTime { get; private set; }

    /// <inheritdoc />
    /// <remarks>Data fork only, as raw images (e.g. CUE/BIN) compute their size from it</remarks>
    public long Length => _dataStream.Length;

    /// <inheritdoc />
    public long ResourceForkLength { get; private set; }

    /// <inheritdoc />
    public string Filename => System.IO.Path.GetFileName(BasePath);

    /// <inheritdoc />
    public string ParentFolder => System.IO.Path.GetDirectoryName(BasePath);

#endregion
}