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
//     Reads The Duplicator disk images.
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

/* Based on the work of Michal Necasek (www.os2museum.com). */

using System;
using System.IO;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.Helpers;
using Aaru.Logging;

namespace Aaru.Images;

public sealed partial class TheDuplicator
{
#region IMediaImage Members

    /// <inheritdoc />
    public ErrorNumber Open(IFilter imageFilter)
    {
        Stream stream = imageFilter.GetDataForkStream();

        TdupHeader    hdr    = new();
        TdupCylInfo[] cylMap = null;

        if(!TryReadImage(stream, ref hdr, ref cylMap)) return ErrorNumber.InvalidArgument;

        _header      = hdr;
        _cylMap      = cylMap;
        _imageFilter = imageFilter;

        _imageInfo.Cylinders       = hdr.numCyls;
        _imageInfo.Heads           = (byte)hdr.numHeads;
        _imageInfo.SectorsPerTrack = hdr.numSec;
        _imageInfo.SectorSize      = SECTOR_SIZE;
        _imageInfo.Sectors         = (ulong)hdr.numCyls * hdr.numHeads * hdr.numSec;
        _imageInfo.ImageSize       = _imageInfo.Sectors * _imageInfo.SectorSize;

        _imageInfo.MetadataMediaType = MetadataMediaType.BlockMedia;

        _imageInfo.CreationTime         = imageFilter.CreationTime;
        _imageInfo.LastModificationTime = imageFilter.LastWriteTime;
        _imageInfo.MediaTitle           = Path.GetFileNameWithoutExtension(imageFilter.Filename);

        _imageInfo.MediaType = Geometry.GetMediaType(((ushort)_imageInfo.Cylinders, (byte)_imageInfo.Heads,
                                                      (ushort)_imageInfo.SectorsPerTrack, SECTOR_SIZE,
                                                      MediaEncoding.MFM, false));

        // The image stores the sectors of every cylinder in order, or a filler byte for a whole cylinder
        _layout = new FloppyLayout();

        _layout.AddLinearImage((ushort)_imageInfo.Cylinders,
                               (byte)_imageInfo.Heads,
                               (ushort)_imageInfo.SectorsPerTrack,
                               1,
                               SECTOR_SIZE,
                               FloppyEncoding.Mfm,
                               0,
                               ReadLinearSector);

        _layout.Complete();

        AaruLogging.Debug(MODULE_NAME,
                          Localization.Detected_TheDuplicator_image_with_CHS_equals_0_1_2,
                          _imageInfo.Cylinders,
                          _imageInfo.Heads,
                          _imageInfo.SectorsPerTrack);

        return ErrorNumber.NoError;
    }

    /// <summary>Reads a sector as the image stores it: from its cylinder's data, or the cylinder's filler byte</summary>
    /// <param name="sectorAddress">Sector address</param>
    /// <returns>The sector, <c>null</c> if the image does not have it</returns>
    byte[] ReadLinearSector(ulong sectorAddress)
    {
        uint spc         = _imageInfo.SectorsPerTrack * _imageInfo.Heads;
        var  cylNum      = (uint)(sectorAddress / spc);
        var  sectorInCyl = (uint)(sectorAddress % spc);

        if(cylNum >= _cylMap.Length) return null;

        var buffer = new byte[SECTOR_SIZE];

        switch(_cylMap[cylNum].flags)
        {
            case CYLFLG_IMGDATA:
                Stream stream = _imageFilter.GetDataForkStream();
                long   cylOfs = (long)_cylMap[cylNum].start * SECTOR_SIZE;
                stream.Seek(cylOfs + sectorInCyl * SECTOR_SIZE, SeekOrigin.Begin);
                stream.EnsureRead(buffer, 0, SECTOR_SIZE);

                return buffer;
            case CYLFLG_FILLER:
                Array.Fill(buffer, _cylMap[cylNum].filler);

                return buffer;
            default:
                return null;
        }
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