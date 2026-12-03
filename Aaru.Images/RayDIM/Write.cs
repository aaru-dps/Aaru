// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Write.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Writes Ray Arachelian's disk images.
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
using System.IO;
using System.Linq;
using System.Text;
using Aaru.CommonTypes;
using Aaru.CommonTypes.AaruMetadata;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;
using Aaru.Helpers;
using Aaru.Logging;

namespace Aaru.Images;

public sealed partial class RayDim
{
#region IWritableImage Members

    /// <inheritdoc />
    public bool Create(string path,            MediaType mediaType, Dictionary<string, string> options, ulong sectors,
                       uint   negativeSectors, uint      overflowSectors, uint sectorSize)
    {
        if(sectorSize != 512)
        {
            ErrorMessage = Localization.Unsupported_sector_size;

            return false;
        }

        if(negativeSectors != 0)
        {
            ErrorMessage = Localization.Negative_sectors_are_not_supported;

            return false;
        }

        if(overflowSectors != 0)
        {
            ErrorMessage = Localization.Overflow_sectors_are_not_supported;

            return false;
        }

        if(sectors > 255 * 255 * 255)
        {
            ErrorMessage = Localization.Too_many_sectors;

            return false;
        }

        if(!SupportedMediaTypes.Contains(mediaType))
        {
            ErrorMessage = string.Format(Localization.Unsupported_media_format_0, mediaType);

            return false;
        }

        (ushort cylinders, byte heads, ushort sectorsPerTrack, uint bytesPerSector, MediaEncoding encoding, bool
            variableSectorsPerTrack, MediaType type) geometry = Geometry.GetGeometry(mediaType);

        // The image is laid out by tracks of 512 bytes sectors, it cannot be written without a known geometry
        if(geometry.sectorsPerTrack == 0 || geometry.bytesPerSector != 512)
        {
            ErrorMessage = string.Format(Localization.Unsupported_media_format_0, mediaType);

            return false;
        }

        _imageInfo = new ImageInfo
        {
            MediaType       = mediaType,
            SectorSize      = sectorSize,
            Sectors         = sectors,
            Cylinders       = geometry.cylinders,
            Heads           = geometry.heads,
            SectorsPerTrack = geometry.sectorsPerTrack
        };

        try
        {
            _writingStream = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
        }
        catch(IOException ex)
        {
            ErrorMessage = string.Format(Localization.Could_not_create_new_image_file_exception_0, ex.Message);
            AaruLogging.Exception(ex, Localization.Could_not_create_new_image_file_exception_0, ex.Message);

            return false;
        }

        IsWriting    = true;
        ErrorMessage = null;

        return true;
    }

    /// <inheritdoc />
    public bool WriteMediaTag(byte[] data, MediaTagType tag)
    {
        ErrorMessage = Localization.Writing_media_tags_is_not_supported;

        return false;
    }

    /// <inheritdoc />
    public bool WriteSector(byte[] data, ulong sectorAddress, bool negative, SectorStatus sectorStatus)
    {
        if(!IsWriting)
        {
            ErrorMessage = Localization.Tried_to_write_on_a_non_writable_image;

            return false;
        }

        if(negative)
        {
            ErrorMessage = Localization.Unsupported_feature;

            return false;
        }

        if(data.Length != 512)
        {
            ErrorMessage = Localization.Incorrect_data_size;

            return false;
        }

        if(sectorAddress >= _imageInfo.Sectors)
        {
            ErrorMessage = Localization.Tried_to_write_past_image_size;

            return false;
        }

        _writingStream.Seek(SectorOffset(sectorAddress), SeekOrigin.Begin);

        _writingStream.Write(data, 0, data.Length);

        ErrorMessage = "";

        return true;
    }

    /// <inheritdoc />
    public bool WriteSectors(byte[] data, ulong sectorAddress, bool negative, uint length, SectorStatus[] sectorStatus)
    {
        if(!IsWriting)
        {
            ErrorMessage = Localization.Tried_to_write_on_a_non_writable_image;

            return false;
        }

        if(negative)
        {
            ErrorMessage = Localization.Unsupported_feature;

            return false;
        }

        if(data.Length % 512 != 0)
        {
            ErrorMessage = Localization.Incorrect_data_size;

            return false;
        }

        if(sectorAddress + length > _imageInfo.Sectors)
        {
            ErrorMessage = Localization.Tried_to_write_past_image_size;

            return false;
        }

        // Sectors are not contiguous across tracks, as each track is followed by one byte per sector
        for(uint i = 0; i < length; i++)
        {
            _writingStream.Seek(SectorOffset(sectorAddress + i), SeekOrigin.Begin);
            _writingStream.Write(data, (int)(i * 512), 512);
        }

        ErrorMessage = "";

        return true;
    }

    /// <inheritdoc />
    public bool WriteSectorLong(byte[] data, ulong sectorAddress, bool negative, SectorStatus sectorStatus)
    {
        ErrorMessage = Localization.Writing_sectors_with_tags_is_not_supported;

        return false;
    }

    /// <inheritdoc />
    public bool WriteSectorsLong(byte[]         data, ulong sectorAddress, bool negative, uint length,
                                 SectorStatus[] sectorStatus)
    {
        ErrorMessage = Localization.Writing_sectors_with_tags_is_not_supported;

        return false;
    }

    /// <inheritdoc />
    public bool SetGeometry(uint cylinders, uint heads, uint sectorsPerTrack) => true;

    /// <inheritdoc />
    public bool WriteSectorTag(byte[] data, ulong sectorAddress, bool negative, SectorTagType tag)
    {
        ErrorMessage = Localization.Unsupported_feature;

        return false;
    }

    /// <inheritdoc />
    public bool WriteSectorsTag(byte[] data, ulong sectorAddress, bool negative, uint length, SectorTagType tag)
    {
        ErrorMessage = Localization.Unsupported_feature;

        return false;
    }

    /// <inheritdoc />
    public bool SetDumpHardware(List<DumpHardware> dumpHardware) => false;

    /// <inheritdoc />
    public bool SetMetadata(Metadata metadata) => false;

    /// <inheritdoc />
    public bool Close()
    {
        if(!IsWriting)
        {
            ErrorMessage = Localization.Image_is_not_opened_for_writing;

            return false;
        }

        var headerSignature = $"Disk IMage VER 1.0 Copyright (C) {DateTime.Now.Year
            :D4} Ray Arachelian, All Rights Reserved. Aaru ";

        var header = new Header
        {
            signature       = Encoding.ASCII.GetBytes(headerSignature),
            cylinders       = (byte)(_imageInfo.Cylinders - 1),
            diskType        = DiskTypeForMediaType(_imageInfo.MediaType),
            heads           = (byte)(_imageInfo.Heads - 1),
            sectorsPerTrack = (byte)_imageInfo.SectorsPerTrack
        };

        header.signature[0x4A] = 0x00;

        var  hdr    = new byte[Marshal.SizeOf<Header>()];
        nint hdrPtr = System.Runtime.InteropServices.Marshal.AllocHGlobal(Marshal.SizeOf<Header>());
        System.Runtime.InteropServices.Marshal.StructureToPtr(header, hdrPtr, true);
        System.Runtime.InteropServices.Marshal.Copy(hdrPtr, hdr, 0, hdr.Length);
        System.Runtime.InteropServices.Marshal.FreeHGlobal(hdrPtr);

        _writingStream.Seek(0, SeekOrigin.Begin);
        _writingStream.Write(hdr, 0, hdr.Length);

        // Make sure every track, with its trailing bytes, is in the file, unwritten areas read as zeroes
        long imageLength = TrackOffset(_imageInfo.Cylinders * _imageInfo.Heads);

        if(_writingStream.Length < imageLength) _writingStream.SetLength(imageLength);

        _writingStream.Flush();
        _writingStream.Close();

        IsWriting    = false;
        ErrorMessage = "";

        return true;
    }

    /// <inheritdoc />
    public bool SetImageInfo(ImageInfo imageInfo) => true;

    /// <summary>Gets the offset of a track in the image, each track is followed by one byte per sector</summary>
    /// <param name="track">Track number, counting all heads</param>
    /// <returns>Offset in bytes from the start of the image</returns>
    long TrackOffset(ulong track) => (long)((ulong)Marshal.SizeOf<Header>() +
                                            track * (_imageInfo.SectorsPerTrack * 512 + _imageInfo.SectorsPerTrack));

    /// <summary>Gets the offset of a sector in the image</summary>
    /// <param name="sectorAddress">Sector address</param>
    /// <returns>Offset in bytes from the start of the image</returns>
    long SectorOffset(ulong sectorAddress) => TrackOffset(sectorAddress / _imageInfo.SectorsPerTrack) +
                                              (long)(sectorAddress      % _imageInfo.SectorsPerTrack * 512);

    /// <summary>
    ///     Gets the disk type to record for a media type, the reader uses it to tell apart media types sharing the
    ///     same geometry
    /// </summary>
    /// <param name="mediaType">Media type</param>
    /// <returns>Disk type</returns>
    static RayDiskTypes DiskTypeForMediaType(MediaType mediaType) => mediaType switch
                                                                     {
                                                                         MediaType.DOS_525_SS_DD_8
                                                                          or MediaType.DOS_525_SS_DD_9
                                                                          or MediaType.DOS_525_DS_DD_8
                                                                          or MediaType.DOS_525_DS_DD_9 => RayDiskTypes
                                                                                .Md2dd,
                                                                         MediaType.DOS_525_HD
                                                                          or MediaType.FDFORMAT_525_HD
                                                                          or MediaType.XDF_525 => RayDiskTypes.Md2hd,
                                                                         MediaType.DOS_35_HD
                                                                          or MediaType.DMF
                                                                          or MediaType.FDFORMAT_35_HD
                                                                          or MediaType.XDF_35 => RayDiskTypes.Mf2hd,
                                                                         MediaType.DOS_35_ED => RayDiskTypes.Mf2ed,
                                                                         _                   => RayDiskTypes.Mf2dd
                                                                     };

#endregion
}