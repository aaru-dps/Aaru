// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : QemuBackingFile.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Opens and reads the backing file of differencing QEMU disk images.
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
using System.Text;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.Helpers;
using Aaru.Logging;

namespace Aaru.Images;

/// <summary>Backing file of a differencing QEMU disk image, read at byte addresses as QEMU's block layer does</summary>
sealed class QemuBackingFile
{
    /// <summary>Deepest backing chain that will be opened</summary>
    const int MAX_DEPTH = 16;
    /// <summary>Id of the raw image plugin, which is only used when nothing else recognizes the backing file</summary>
    const string RAW_PLUGIN_ID = "12345678-AAAA-BBBB-CCCC-123456789000";
    /// <summary>How many backing files are being opened on this thread, to stop backing chains that loop</summary>
    [ThreadStatic]
    static int _openDepth;
    /// <summary>Backing file opened through the image plugin that recognized it</summary>
    readonly IMediaImage _image;
    /// <summary>Backing file read as raw bytes</summary>
    readonly Stream _stream;

    QemuBackingFile(IMediaImage image, Stream stream)
    {
        _image  = image;
        _stream = stream;
    }

    /// <summary>Reads a backing filename stored in the image, QEMU stores its bytes as given without a NUL</summary>
    internal static string ReadFilename(Stream stream, ulong offset, uint length)
    {
        byte[] nameB = new byte[length];
        stream.Seek((long)offset, SeekOrigin.Begin);
        stream.EnsureRead(nameB, 0, nameB.Length);
        string name = Encoding.UTF8.GetString(nameB);
        int    nul  = name.IndexOf('\0');

        return nul >= 0 ? name[..nul] : name;
    }

    /// <summary>Opens a backing file</summary>
    /// <param name="imageFilter">Filter of the differencing image, relative backing paths are from its folder</param>
    /// <param name="backingFilename">Backing filename as stored in the differencing image</param>
    /// <param name="raw">The backing format is raw and must not be probed</param>
    /// <param name="backing">Opened backing file</param>
    internal static ErrorNumber Open(IFilter imageFilter, string backingFilename, bool raw,
                                     out QemuBackingFile backing)
    {
        backing = null;

        if(_openDepth >= MAX_DEPTH)
        {
            AaruLogging.Error(Localization.Too_many_nested_backing_files);

            return ErrorNumber.InvalidArgument;
        }

        IFilter backingFilter = GetFilter(imageFilter, backingFilename);

        if(backingFilter is null)
        {
            AaruLogging.Error(string.Format(Localization.Cannot_find_backing_file_0, backingFilename));

            return ErrorNumber.NoSuchFile;
        }

        if(raw)
        {
            backing = new QemuBackingFile(null, backingFilter.GetDataForkStream());

            return ErrorNumber.NoError;
        }

        foreach(IMediaImage plugin in PluginRegister.Singleton.MediaImages.Values)
        {
            if(plugin is null || plugin.Id == new Guid(RAW_PLUGIN_ID)) continue;

            try
            {
                if(!plugin.Identify(backingFilter)) continue;
            }
            catch(Exception ex)
            {
                AaruLogging.Exception(ex, Localization.Exception_trying_to_identify_image_file_0, backingFilename);

                continue;
            }

            ErrorNumber errno;
            _openDepth++;

            try
            {
                errno = plugin.Open(backingFilter);
            }
            finally
            {
                _openDepth--;
            }

            if(errno != ErrorNumber.NoError)
            {
                AaruLogging.Error(string.Format(Localization.Error_0_opening_backing_file_1, errno, backingFilename));

                return errno;
            }

            backing = new QemuBackingFile(plugin, null);

            return ErrorNumber.NoError;
        }

        // Like QEMU, files whose format cannot be probed are raw
        AaruLogging.Debug("QEMU backing file", Localization.Backing_file_format_not_recognized_reading_as_raw);
        backing = new QemuBackingFile(null, backingFilter.GetDataForkStream());

        return ErrorNumber.NoError;
    }

    /// <summary>Gets a filter for the backing file, relative paths are relative to the folder of the image</summary>
    static IFilter GetFilter(IFilter imageFilter, string backingFilename)
    {
        if(string.IsNullOrEmpty(backingFilename)) return null;

        string path = Path.IsPathRooted(backingFilename)
                          ? backingFilename
                          : Path.Combine(imageFilter.ParentFolder, backingFilename);

        if(File.Exists(path)) return PluginRegister.Singleton.GetFilter(path);

        // Not in QEMU: images archived away from the host that made them keep their backing file alongside
        string filename = Path.GetFileName(backingFilename.Replace('\\', '/'));

        if(string.IsNullOrEmpty(filename)) return null;

        path = Path.Combine(imageFilter.ParentFolder, filename);

        return File.Exists(path) ? PluginRegister.Singleton.GetFilter(path) : null;
    }

    /// <summary>Reads 512 bytes at the given byte address, those past the end of the backing file are zeros</summary>
    internal ErrorNumber Read(ulong byteAddress, byte[] buffer)
    {
        if(_stream != null)
        {
            if(byteAddress >= (ulong)_stream.Length) return ErrorNumber.NoError;

            int length = (int)Math.Min(512, (ulong)_stream.Length - byteAddress);
            _stream.Seek((long)byteAddress, SeekOrigin.Begin);
            _stream.EnsureRead(buffer, 0, length);

            return ErrorNumber.NoError;
        }

        ulong sectorSize = _image.Info.SectorSize;
        ulong imageSize  = _image.Info.Sectors * sectorSize;
        int   position   = 0;

        while(position < 512 && byteAddress + (ulong)position < imageSize)
        {
            ulong address = byteAddress + (ulong)position;

            ErrorNumber errno = _image.ReadSector(address / sectorSize, false, out byte[] sector, out _);

            if(errno != ErrorNumber.NoError) return errno;

            int offset = (int)(address % sectorSize);
            int count  = Math.Min(512 - position, sector.Length - offset);

            if(count <= 0) break;

            Array.Copy(sector, offset, buffer, position, count);
            position += count;
        }

        return ErrorNumber.NoError;
    }
}