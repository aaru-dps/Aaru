// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Backing.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Reads the backing file of differencing QEMU Enhanced Disk images.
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

public sealed partial class Qed
{
    /// <summary>Opens the backing file of a differencing image, as QEMU's bdrv_qed_do_open does</summary>
    /// <param name="imageFilter">Filter of this image, backing filenames are relative to its folder</param>
    /// <param name="stream">Stream of this image</param>
    ErrorNumber OpenBackingFile(IFilter imageFilter, Stream stream)
    {
        if((ulong)_qHdr.backing_filename_offset + _qHdr.backing_filename_size >
           (ulong)_qHdr.cluster_size * _qHdr.header_size)
        {
            AaruLogging.Error(Localization.Backing_filename_is_outside_the_header);

            return ErrorNumber.InvalidArgument;
        }

        if(_qHdr.backing_filename_size >= MAX_BACKING_FILENAME)
        {
            AaruLogging.Error(Localization.Backing_filename_is_too_long);

            return ErrorNumber.InvalidArgument;
        }

        if(_openDepth >= MAX_BACKING_DEPTH)
        {
            AaruLogging.Error(Localization.Too_many_nested_backing_files);

            return ErrorNumber.InvalidArgument;
        }

        // QEMU stores the filename bytes as given, without a terminating NUL
        byte[] nameB = new byte[_qHdr.backing_filename_size];
        stream.Seek(_qHdr.backing_filename_offset, SeekOrigin.Begin);
        stream.EnsureRead(nameB, 0, nameB.Length);
        string backingFilename = Encoding.UTF8.GetString(nameB);
        int    nul             = backingFilename.IndexOf('\0');

        if(nul >= 0) backingFilename = backingFilename[..nul];

        AaruLogging.Debug(MODULE_NAME, Localization.Backing_file_0, backingFilename);

        IFilter backingFilter = GetBackingFilter(imageFilter, backingFilename);

        if(backingFilter is null)
        {
            AaruLogging.Error(string.Format(Localization.Cannot_find_backing_file_0, backingFilename));

            return ErrorNumber.NoSuchFile;
        }

        // QED_F_BACKING_FORMAT_NO_PROBE means the backing file is raw, otherwise QEMU probes its format
        if((_qHdr.features & QED_FEATURE_RAW_BACKING) == QED_FEATURE_RAW_BACKING)
        {
            _backingStream = backingFilter.GetDataForkStream();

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

            _backingImage = plugin;

            return ErrorNumber.NoError;
        }

        // Like QEMU, files whose format cannot be probed are raw
        AaruLogging.Debug(MODULE_NAME, Localization.Backing_file_format_not_recognized_reading_as_raw);
        _backingStream = backingFilter.GetDataForkStream();

        return ErrorNumber.NoError;
    }

    /// <summary>Gets a filter for the backing file, relative paths are relative to the folder of this image</summary>
    static IFilter GetBackingFilter(IFilter imageFilter, string backingFilename)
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

    /// <summary>
    ///     Reads 512 bytes of the backing file at the given byte address, as QEMU's qed_read_backing_file does. Without
    ///     a backing file, or past its end, they are zeros.
    /// </summary>
    ErrorNumber ReadBacking(ulong byteAddress, byte[] buffer)
    {
        if(_backingStream != null)
        {
            if(byteAddress >= (ulong)_backingStream.Length) return ErrorNumber.NoError;

            int length = (int)Math.Min(512, (ulong)_backingStream.Length - byteAddress);
            _backingStream.Seek((long)byteAddress, SeekOrigin.Begin);
            _backingStream.EnsureRead(buffer, 0, length);

            return ErrorNumber.NoError;
        }

        if(_backingImage is null) return ErrorNumber.NoError;

        ulong backingSectorSize = _backingImage.Info.SectorSize;
        ulong backingLength     = _backingImage.Info.Sectors * backingSectorSize;
        int   position          = 0;

        while(position < 512 && byteAddress + (ulong)position < backingLength)
        {
            ulong address = byteAddress + (ulong)position;

            ErrorNumber errno = _backingImage.ReadSector(address / backingSectorSize,
                                                         false,
                                                         out byte[] sector,
                                                         out _);

            if(errno != ErrorNumber.NoError) return errno;

            int offset = (int)(address % backingSectorSize);
            int length = Math.Min(512 - position, sector.Length - offset);

            if(length <= 0) break;

            Array.Copy(sector, offset, buffer, position, length);
            position += length;
        }

        return ErrorNumber.NoError;
    }
}