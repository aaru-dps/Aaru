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
//     Writes Basic Lisa Utility disk images.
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
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Text;
using Aaru.CommonTypes;
using Aaru.CommonTypes.AaruMetadata;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;
using Aaru.Decoders;
using Aaru.Helpers;
using Aaru.Logging;
using Version = Aaru.CommonTypes.Interop.Version;

namespace Aaru.Images;

[SuppressMessage("ReSharper", "UnusedType.Global")]
public sealed partial class Blu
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

        if(sectors > 0xFFFFFF)
        {
            ErrorMessage = Localization.Too_many_sectors;

            return false;
        }

        if(!SupportedMediaTypes.Contains(mediaType))
        {
            ErrorMessage = string.Format(Localization.Unsupported_media_format_0, mediaType);

            return false;
        }

        _imageInfo = new ImageInfo
        {
            MediaType  = mediaType,
            SectorSize = sectorSize,
            Sectors    = sectors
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
        int longSectorSize = _imageInfo.MediaType == MediaType.PriamDataTower ? 536 : 532;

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

        _writingStream.Seek(longSectorSize + (long)sectorAddress * longSectorSize, SeekOrigin.Begin);
        _writingStream.Write(data, 0, data.Length);

        ErrorMessage = "";

        return true;
    }

    /// <inheritdoc />
    public bool WriteSectors(byte[] data, ulong sectorAddress, bool negative, uint length, SectorStatus[] sectorStatus)
    {
        int longSectorSize = _imageInfo.MediaType == MediaType.PriamDataTower ? 536 : 532;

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

        // Every block keeps its tag after its data
        for(uint i = 0; i < length; i++)
        {
            _writingStream.Seek(longSectorSize + (long)(sectorAddress + i) * longSectorSize, SeekOrigin.Begin);
            _writingStream.Write(data, (int)(i * 512), 512);
        }

        ErrorMessage = "";

        return true;
    }

    /// <inheritdoc />
    public bool WriteSectorLong(byte[] data, ulong sectorAddress, bool negative, SectorStatus sectorStatus)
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

        if(sectorAddress >= _imageInfo.Sectors)
        {
            ErrorMessage = Localization.Tried_to_write_past_image_size;

            return false;
        }

        int longSectorSize = _imageInfo.MediaType == MediaType.PriamDataTower ? 536 : 532;

        if(!ConvertTag(data, 512, data.Length - 512, longSectorSize, out byte[] newTag))
        {
            ErrorMessage = Localization.Incorrect_data_size;

            return false;
        }

        newTag ??= new byte[longSectorSize - 512];

        _writingStream.Seek(longSectorSize + (long)sectorAddress * longSectorSize, SeekOrigin.Begin);
        _writingStream.Write(data,   0, 512);
        _writingStream.Write(newTag, 0, newTag.Length);

        ErrorMessage = "";

        return true;
    }

    /// <summary>Converts the tag of a long sector to the format of the media</summary>
    /// <param name="data">Long sectors</param>
    /// <param name="offset">Offset of the tag in <paramref name="data" /></param>
    /// <param name="size">Size of the tag: 0, 12 (Sony), 20 (Profile, or Widget on a Widget) or 24 (Priam)</param>
    /// <param name="longSectorSize">Size of a block in the image</param>
    /// <param name="newTag">Tag in the format of the media, <c>null</c> if there is none</param>
    /// <returns><c>false</c> if the tag has an unknown size</returns>
    bool ConvertTag(byte[] data, int offset, int size, int longSectorSize, out byte[] newTag)
    {
        newTag = null;

        if(size is not (0 or 12 or 20 or 24)) return false;

        if(size == 0) return true;

        var oldTag = new byte[size];
        Array.Copy(data, offset, oldTag, 0, size);

        // A Widget keeps the header the Lisa OS writes after the data of its blocks, any other tag is converted to it
        if(_imageInfo.MediaType == MediaType.AppleWidget && longSectorSize == 532)
        {
            newTag = size switch
                     {
                         12 => LisaTag.DecodeSonyTag(oldTag)?.ToWidget().GetBytes(),
                         24 => LisaTag.DecodePriamTag(oldTag)?.ToWidget().GetBytes(),
                         _  => oldTag
                     };

            return true;
        }

        newTag = size switch
                 {
                     12 when longSectorSize == 532 => LisaTag.DecodeSonyTag(oldTag)?.ToProfile().GetBytes(),
                     12                            => LisaTag.DecodeSonyTag(oldTag)?.ToPriam().GetBytes(),
                     20 when longSectorSize == 532 => oldTag,
                     20                            => LisaTag.DecodeProfileTag(oldTag)?.ToPriam().GetBytes(),
                     24 when longSectorSize == 532 => LisaTag.DecodePriamTag(oldTag)?.ToProfile().GetBytes(),
                     _                             => oldTag
                 };

        return true;
    }

    /// <inheritdoc />
    public bool WriteSectorsLong(byte[]         data, ulong sectorAddress, bool negative, uint length,
                                 SectorStatus[] sectorStatus)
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

        if(sectorAddress + length > _imageInfo.Sectors)
        {
            ErrorMessage = Localization.Tried_to_write_past_image_size;

            return false;
        }

        int  longSectorSize  = _imageInfo.MediaType == MediaType.PriamDataTower ? 536 : 532;
        long givenSectorSize = data.Length / length;

        switch(givenSectorSize)
        {
            case 536:
            case 532:
            case 524:
            case 512:
                break;
            default:
                ErrorMessage = Localization.Incorrect_data_size;

                return false;
        }

        for(uint i = 0; i < length; i++)
        {
            if(!ConvertTag(data,
                           (int)(givenSectorSize * i + 512),
                           (int)(givenSectorSize - 512),
                           longSectorSize,
                           out byte[] newTag))
            {
                ErrorMessage = Localization.Incorrect_data_size;

                return false;
            }

            newTag ??= new byte[longSectorSize - 512];

            _writingStream.Seek(longSectorSize + (long)(sectorAddress + i) * longSectorSize, SeekOrigin.Begin);
            _writingStream.Write(data,   (int)(givenSectorSize * i), 512);
            _writingStream.Write(newTag, 0,                          newTag.Length);
        }

        ErrorMessage = "";

        return true;
    }

    /// <inheritdoc />
    public bool Close()
    {
        if(!IsWriting)
        {
            ErrorMessage = Localization.Image_is_not_opened_for_writing;

            return false;
        }

        byte[] markerTag = Encoding.UTF8.GetBytes("Aaru " + Version.GetVersion());
        byte[] driveName;
        var    driveType      = new byte[3];
        byte[] driveBlocks    = BigEndianBitConverter.GetBytes((uint)_imageInfo.Sectors);
        int    longSectorSize = _imageInfo.MediaType == MediaType.PriamDataTower ? 536 : 532;
        byte[] blockSize      = BigEndianBitConverter.GetBytes((ushort)longSectorSize);

        switch(_imageInfo.MediaType)
        {
            case MediaType.AppleProfile when _imageInfo.Sectors == 0x4C00:
                driveName = Encoding.ASCII.GetBytes(PROFILE10_NAME);

                break;
            case MediaType.AppleWidget when _imageInfo.Sectors == 0x4C00:
                driveType[1] = 0x01;
                driveName    = Encoding.ASCII.GetBytes(WIDGET_NAME);

                break;
            case MediaType.PriamDataTower when _imageInfo.Sectors == 0x22C7C:
                driveType[1] = 0xFF;
                driveName    = Encoding.ASCII.GetBytes(PRIAM_NAME);

                break;
            default:
                driveName = Encoding.ASCII.GetBytes(PROFILE_NAME);

                break;
        }

        _writingStream.Seek(0, SeekOrigin.Begin);
        _writingStream.Write(driveName, 0, driveName.Length >= 0xD ? 0xD : driveName.Length);
        _writingStream.Seek(0xD, SeekOrigin.Begin);
        _writingStream.Write(driveType, 0, 3);
        _writingStream.Seek(0x12, SeekOrigin.Begin);
        _writingStream.Write(driveBlocks, 1, 3);
        _writingStream.Seek(0x15, SeekOrigin.Begin);
        _writingStream.Write(blockSize, 0, 2);
        _writingStream.Seek(512, SeekOrigin.Begin);

        _writingStream.Write(markerTag,
                             0,
                             markerTag.Length >= longSectorSize - 512 ? longSectorSize - 512 : markerTag.Length);

        _writingStream.Flush();
        _writingStream.Close();

        IsWriting    = false;
        ErrorMessage = "";

        return true;
    }

    /// <inheritdoc />
    public bool SetImageInfo(ImageInfo imageInfo) => true;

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

#endregion
}