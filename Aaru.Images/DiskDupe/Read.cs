// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Read.cs
// Author(s)      : Michael Drüing <michael@drueing.de>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Reads DiskDupe DDI disk images.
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
// Copyright © 2021-2026 Michael Drüing
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/

using System;
using System.IO;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.Helpers;
using Aaru.Logging;

namespace Aaru.Images;

public sealed partial class DiskDupe
{
#region IMediaImage Members

    public ErrorNumber Open(IFilter imageFilter)
    {
        Stream stream = imageFilter.GetDataForkStream();

        var         fHeader      = new FileHeader();
        TrackInfo[] trackMap     = null;
        long[]      trackOffsets = null;

        if(!TryReadHeader(stream, ref fHeader, ref trackMap, ref trackOffsets)) return ErrorNumber.InvalidArgument;

        AaruLogging.Debug(MODULE_NAME,
                          Localization.Detected_DiskDupe_DDI_image_with_0_tracks_and_1_sectors_per_track,
                          _diskTypes[fHeader.diskType].cyl,
                          _diskTypes[fHeader.diskType].spt);

        _imageInfo.Cylinders       = _diskTypes[fHeader.diskType].cyl;
        _imageInfo.Heads           = _diskTypes[fHeader.diskType].hd;
        _imageInfo.SectorsPerTrack = _diskTypes[fHeader.diskType].spt;
        _imageInfo.SectorSize      = 512; // only 512 bytes per sector supported
        _imageInfo.Sectors         = _imageInfo.Heads   * _imageInfo.Cylinders * _imageInfo.SectorsPerTrack;
        _imageInfo.ImageSize       = _imageInfo.Sectors * _imageInfo.SectorSize;

        _imageInfo.MetadataMediaType = MetadataMediaType.BlockMedia;

        _imageInfo.CreationTime         = imageFilter.CreationTime;
        _imageInfo.LastModificationTime = imageFilter.LastWriteTime;
        _imageInfo.MediaTitle           = Path.GetFileNameWithoutExtension(imageFilter.Filename);

        _imageInfo.MediaType = Geometry.GetMediaType(((ushort)_imageInfo.Cylinders, (byte)_imageInfo.Heads,
                                                      (ushort)_imageInfo.SectorsPerTrack, 512, MediaEncoding.MFM,
                                                      false));

        // save some variables for later use
        _fileHeader     = fHeader;
        _ddiImageFilter = imageFilter;
        _trackMap       = trackMap;
        _trackOffsets   = trackOffsets;

        // Tracks the image omits were not imaged
        _layout = new FloppyLayout();

        _layout.AddLinearImage((ushort)_imageInfo.Cylinders,
                               (byte)_imageInfo.Heads,
                               (ushort)_imageInfo.SectorsPerTrack,
                               1,
                               _imageInfo.SectorSize,
                               FloppyEncoding.Mfm,
                               0,
                               ReadLinearSector);

        _layout.Complete();

        return ErrorNumber.NoError;
    }

    /// <summary>Reads a sector as the image stores it</summary>
    /// <param name="sectorAddress">Sector address</param>
    /// <returns>The sector, <c>null</c> if its track was not imaged</returns>
    byte[] ReadLinearSector(ulong sectorAddress)
    {
        var trackNum     = (int)(sectorAddress / _imageInfo.SectorsPerTrack);
        var sectorOffset = (int)(sectorAddress % _imageInfo.SectorsPerTrack);

        if(trackNum >= _trackMap.Length || _trackMap[trackNum].present != 1) return null;

        var    buffer = new byte[_imageInfo.SectorSize];
        Stream strm   = _ddiImageFilter.GetDataForkStream();

        strm.Seek(_trackOffsets[trackNum] + sectorOffset * _imageInfo.SectorSize, SeekOrigin.Begin);
        strm.EnsureRead(buffer, 0, (int)_imageInfo.SectorSize);

        return buffer;
    }

    /// <inheritdoc />
    public ErrorNumber ReadSector(ulong sectorAddress, bool negative, out byte[] buffer, out SectorStatus sectorStatus) =>
        _layout.ReadSector(sectorAddress, negative, out buffer, out sectorStatus);

    /// <inheritdoc />
    public ErrorNumber ReadSectors(ulong              sectorAddress, bool negative, uint length, out byte[] buffer,
                                   out SectorStatus[] sectorStatus) =>
        _layout.ReadSectors(sectorAddress, negative, length, out buffer, out sectorStatus);

#endregion
}