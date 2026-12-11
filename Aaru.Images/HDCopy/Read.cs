// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Read.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Reads HD-Copy disk images.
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
// Copyright © 2017-2026 Michael Drüing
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

public sealed partial class HdCopy
{
#region IMediaImage Members

    /// <inheritdoc />
    public ErrorNumber Open(IFilter imageFilter)
    {
        Stream stream = imageFilter.GetDataForkStream();

        var fheader = new FileHeader();

        // the start offset of the track data
        long currentOffset = 0;

        if(!TryReadHeader(stream, ref fheader, ref currentOffset)) return ErrorNumber.InvalidArgument;

        AaruLogging.Debug(MODULE_NAME,
                          Localization.Detected_HD_Copy_image_with_0_tracks_and_1_sectors_per_track,
                          fheader.lastCylinder + 1,
                          fheader.sectorsPerTrack);

        _imageInfo.Cylinders       = (uint)fheader.lastCylinder + 1;
        _imageInfo.SectorsPerTrack = fheader.sectorsPerTrack;
        _imageInfo.SectorSize      = 512; // only 512 bytes per sector supported
        _imageInfo.Heads           = 2;   // only 2-sided floppies are supported
        _imageInfo.Sectors         = 2                  * _imageInfo.Cylinders * _imageInfo.SectorsPerTrack;
        _imageInfo.ImageSize       = _imageInfo.Sectors * _imageInfo.SectorSize;

        _imageInfo.MetadataMediaType = MetadataMediaType.BlockMedia;

        _imageInfo.CreationTime         = imageFilter.CreationTime;
        _imageInfo.LastModificationTime = imageFilter.LastWriteTime;
        _imageInfo.MediaTitle           = Path.GetFileNameWithoutExtension(imageFilter.Filename);

        _imageInfo.MediaType = Geometry.GetMediaType(((ushort)_imageInfo.Cylinders, 2,
                                                      (ushort)_imageInfo.SectorsPerTrack, 512, MediaEncoding.MFM,
                                                      false));

        // build table of track offsets
        for(var i = 0; i < _imageInfo.Cylinders * 2 && i < fheader.trackMap.Length; i++)
        {
            if(fheader.trackMap[i] == 0)
                _trackOffset[i] = -1;
            else
            {
                // track is present, read the block header
                if(currentOffset + 3 >= stream.Length) return ErrorNumber.InvalidArgument;

                var blkHeader = new byte[2];
                stream.EnsureRead(blkHeader, 0, 2);
                var blkLength = BitConverter.ToInt16(blkHeader, 0);

                // a block must at least hold the escape byte
                if(blkLength < 1) return ErrorNumber.InvalidArgument;

                AaruLogging.Debug(MODULE_NAME,
                                  Localization.Track_0_offset_1_size_equals_2,
                                  i,
                                  currentOffset,
                                  blkLength);

                _trackOffset[i] = currentOffset;

                currentOffset += 2 + blkLength;

                // skip the block data
                stream.Seek(blkLength, SeekOrigin.Current);
            }
        }

        // ensure that the last track is present completely
        if(currentOffset > stream.Length) return ErrorNumber.InvalidArgument;

        // save some variables for later use
        _fileHeader      = fheader;
        _hdcpImageFilter = imageFilter;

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
    /// <returns>The sector, <c>null</c> if its track is not in the image</returns>
    byte[] ReadLinearSector(ulong sectorAddress)
    {
        var trackNum     = (int)(sectorAddress / _imageInfo.SectorsPerTrack);
        var sectorOffset = (int)(sectorAddress % _imageInfo.SectorsPerTrack);

        if(!_trackOffset.TryGetValue(trackNum, out long offset) || offset == -1) return null;

        // The track is in the file: make sure it has been loaded
        if(!_trackCache.ContainsKey(trackNum) &&
           ReadTrackIntoCache(_hdcpImageFilter.GetDataForkStream(), trackNum) != ErrorNumber.NoError)
            return null;

        var buffer = new byte[_imageInfo.SectorSize];
        Array.Copy(_trackCache[trackNum], sectorOffset * _imageInfo.SectorSize, buffer, 0, _imageInfo.SectorSize);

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