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
//     Reads Famicom Disk System disk images (.fds).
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
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Helpers;
using Aaru.Logging;

namespace Aaru.Images;

public sealed partial class Fds
{
#region IMediaImage Members

    /// <inheritdoc />
    public ErrorNumber Open(IFilter imageFilter)
    {
        Stream stream = imageFilter.GetDataForkStream();

        if(stream.Length < SIDE_SIZE) return ErrorNumber.InvalidArgument;

        byte[] image = new byte[stream.Length];
        stream.Seek(0, SeekOrigin.Begin);
        stream.EnsureRead(image, 0, image.Length);

        int offset = SidesOffset(image, image.Length);

        if(offset < 0) return ErrorNumber.InvalidArgument;

        int sides = (image.Length - offset) / SIDE_SIZE;

        _layout = new FloppyLayout();

        for(int side = 0; side < sides; side++)
        {
            uint   head  = (uint)(side % 2);
            ushort track = (ushort)(side / 2);

            List<byte[]> blocks = Blocks(image.AsSpan(offset + side * SIDE_SIZE, SIDE_SIZE));

            AaruLogging.Debug(MODULE_NAME, Localization.Fds_side_0_has_1_blocks, side, blocks.Count);

            _layout.AddTrack(new FloppyTrackInfo
            {
                Head         = head,
                Track        = track,
                Encoding     = blocks.Count == 0 ? FloppyEncoding.Unknown : FloppyEncoding.Mfm,
                Flags        = blocks.Count == 0 ? FloppyTrackFlags.Unformatted : FloppyTrackFlags.Complete,
                DataRateKbps = (ushort)(blocks.Count == 0 ? 0 : 96)
            });

            for(int b = 0; b < blocks.Count; b++)
            {
                _layout.AddSector(head,
                                  track,
                                  0,
                                  new FloppySectorInfo
                                  {
                                      IdCylinder = track,
                                      IdHead     = (byte)head,
                                      IdSector   = (ushort)b,
                                      IdSizeCode = SizeCode(blocks[b].Length),
                                      Flags      = FloppySectorFlags.NoSizeCode,
                                      Encoding   = FloppyEncoding.Mfm,
                                      Status     = SectorStatus.Dumped
                                  },
                                  blocks[b]);
            }
        }

        _layout.Complete();

        _imageInfo.Sectors              = _layout.UserSectors;
        _imageInfo.OverflowSectors      = (uint)_layout.OverflowSectors;
        _imageInfo.SectorSize           = _layout.SectorSize;
        _imageInfo.ImageSize            = (ulong)image.Length;
        _imageInfo.CreationTime         = imageFilter.CreationTime;
        _imageInfo.LastModificationTime = imageFilter.LastWriteTime;
        _imageInfo.MediaTitle           = Path.GetFileNameWithoutExtension(imageFilter.Filename);
        _imageInfo.MediaType            = MediaType.QuickDisk;
        _imageInfo.MetadataMediaType    = MetadataMediaType.BlockMedia;
        _imageInfo.Heads                = (uint)(sides > 1 ? 2 : 1);
        _imageInfo.Cylinders            = (uint)(sides + 1) / 2;
        _imageInfo.SectorsPerTrack      = 0;

        return ErrorNumber.NoError;
    }

    /// <summary>The smallest size code of IBM's that holds a size</summary>
    static byte SizeCode(int size)
    {
        byte code = 0;

        while(128 << code < size && code < 7) code++;

        return code;
    }

    /// <inheritdoc />
    public ErrorNumber ReadSector(ulong            sectorAddress, bool negative, out byte[] buffer,
                                  out SectorStatus sectorStatus) =>
        _layout.ReadSector(sectorAddress, negative, out buffer, out sectorStatus);

    /// <inheritdoc />
    public ErrorNumber ReadSectors(ulong              sectorAddress, bool negative, uint length, out byte[] buffer,
                                   out SectorStatus[] sectorStatus) =>
        _layout.ReadSectors(sectorAddress, negative, length, out buffer, out sectorStatus);

    /// <inheritdoc />
    public ErrorNumber ReadSectorTag(ulong sectorAddress, bool negative, SectorTagType tag, out byte[] buffer) =>
        _layout.ReadSectorTag(sectorAddress, negative, tag, out buffer);

    /// <inheritdoc />
    public ErrorNumber ReadSectorsTag(ulong      sectorAddress, bool negative, uint length, SectorTagType tag,
                                      out byte[] buffer) =>
        _layout.ReadSectorsTag(sectorAddress, negative, length, tag, out buffer);

    /// <inheritdoc />
    public ErrorNumber ReadSectorLong(ulong            sectorAddress, bool negative, out byte[] buffer,
                                      out SectorStatus sectorStatus) =>
        _layout.ReadSectorLong(sectorAddress, negative, out buffer, out sectorStatus);

    /// <inheritdoc />
    public ErrorNumber ReadSectorsLong(ulong              sectorAddress, bool negative, uint length, out byte[] buffer,
                                       out SectorStatus[] sectorStatus) =>
        _layout.ReadSectorsLong(sectorAddress, negative, length, out buffer, out sectorStatus);

#endregion
}