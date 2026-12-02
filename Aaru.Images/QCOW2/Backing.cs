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
//     Reads the backing file of differencing QEMU Copy-On-Write v2 and v3 images.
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
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.Helpers;
using Aaru.Logging;

namespace Aaru.Images;

public sealed partial class Qcow2
{
    /// <summary>Opens the backing file of a differencing image, as QEMU's qcow2_do_open does</summary>
    /// <param name="imageFilter">Filter of this image, backing filenames are relative to its folder</param>
    /// <param name="stream">Stream of this image</param>
    ErrorNumber OpenBackingFile(IFilter imageFilter, Stream stream)
    {
        ErrorNumber errno = ReadBackingFormat(stream, out string backingFormat);

        if(errno != ErrorNumber.NoError) return errno;

        // QEMU compares the size against an unsigned difference, offsets past the first cluster only limit it to 1023
        ulong maxLength = Math.Min(MAX_BACKING_FILENAME, (ulong)_clusterSize - _qHdr.backing_file_offset);

        if(_qHdr.backing_file_size > maxLength)
        {
            AaruLogging.Error(Localization.Backing_filename_is_too_long);

            return ErrorNumber.InvalidArgument;
        }

        string backingFilename =
            QemuBackingFile.ReadFilename(stream, _qHdr.backing_file_offset, _qHdr.backing_file_size);

        AaruLogging.Debug(MODULE_NAME, Localization.Backing_file_0,   backingFilename);
        AaruLogging.Debug(MODULE_NAME, Localization.Backing_format_0, backingFormat);

        // QEMU opens the backing file with the format named in the header, or probes it when there is none. Aaru
        // probes any format but raw, as its plugins do not carry QEMU's driver names
        return QemuBackingFile.Open(imageFilter, backingFilename, backingFormat == "raw", out _backing);
    }

    /// <summary>Reads the backing format from the header extensions, as QEMU's qcow2_read_extensions does</summary>
    ErrorNumber ReadBackingFormat(Stream stream, out string backingFormat)
    {
        backingFormat = null;

        // Version 2 headers are 72 bytes, extensions end at the backing filename or at the end of the first cluster
        ulong offset    = _qHdr.version >= QCOW_VERSION3 ? _qHdr.header_length : QCOW_VERSION2_HEADER_LENGTH;
        ulong endOffset = _qHdr.backing_file_offset != 0 ? _qHdr.backing_file_offset : (ulong)_clusterSize;
        byte[] ext      = new byte[8];

        while(offset < endOffset)
        {
            stream.Seek((long)offset, SeekOrigin.Begin);
            stream.EnsureRead(ext, 0, 8);
            uint magic  = BigEndianBitConverter.ToUInt32(ext, 0);
            uint length = BigEndianBitConverter.ToUInt32(ext, 4);
            offset += 8;

            if(offset > endOffset || length > endOffset - offset)
            {
                AaruLogging.Error(Localization.Header_extension_too_large);

                return ErrorNumber.InvalidArgument;
            }

            switch(magic)
            {
                case QCOW_HEADER_EXTENSION_END:
                    return ErrorNumber.NoError;
                case QCOW_HEADER_EXTENSION_BACKING_FORMAT:
                    if(length >= MAX_BACKING_FORMAT)
                    {
                        AaruLogging.Error(Localization.Backing_format_name_too_long);

                        return ErrorNumber.InvalidArgument;
                    }

                    byte[] format = new byte[length];
                    stream.EnsureRead(format, 0, format.Length);
                    backingFormat = Encoding.ASCII.GetString(format).TrimEnd('\0');

                    break;
            }

            offset += length + 7 & ~7UL;
        }

        return ErrorNumber.NoError;
    }
}