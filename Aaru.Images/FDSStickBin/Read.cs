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
//     Reads FDSStick controller byte dumps of Famicom Disk System disks.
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
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Helpers;
using Aaru.Logging;

namespace Aaru.Images;

public sealed partial class FdsStickBin
{
#region IMediaImage Members

    /// <inheritdoc />
    public ErrorNumber Open(IFilter imageFilter)
    {
        _layout              = new FloppyLayout();
        _imageInfo.ImageSize = 0;

        int sides = 0;

        foreach((int side, string path) in FamicomDiskSide.SideFiles(imageFilter))
        {
            // Through the filter its compression needs
            IFilter sideFilter = path is null ? imageFilter : PluginRegister.Singleton.GetFilter(path);

            if(sideFilter is null) continue;

            Stream stream = sideFilter.GetDataForkStream();

            if(stream.Length > MAX_SIDE_SIZE) continue;

            byte[] bytes = new byte[stream.Length];
            stream.Seek(0, SeekOrigin.Begin);
            stream.EnsureRead(bytes, 0, bytes.Length);

            List<(int offset, byte[] bytes, bool valid)> blocks = FamicomDiskSide.Blocks(bytes);

            if(!IsSide(blocks)) continue;

            AaruLogging.Debug(MODULE_NAME, Localization.FdsStickBin_side_0_1_blocks_2_check, side, blocks.Count,
                              blocks.Count(static b => b.valid));

            uint   head  = (uint)(side % 2);
            ushort track = (ushort)(side / 2);

            _layout.AddTrack(new FloppyTrackInfo
            {
                Head         = head,
                Track        = track,
                Encoding     = FloppyEncoding.Mfm,
                Flags        = FloppyTrackFlags.Complete,
                DataRateKbps = 96
            });

            for(int b = 0; b < blocks.Count; b++)
            {
                byte[] block = blocks[b].bytes;
                int    size  = block.Length - 2;

                _layout.AddSector(head,
                                  track,
                                  0,
                                  new FloppySectorInfo
                                  {
                                      IdCylinder = track,
                                      IdHead     = (byte)head,
                                      IdSector   = (ushort)b,
                                      IdSizeCode = SizeCode(size),
                                      Flags = FloppySectorFlags.NoSizeCode |
                                              (blocks[b].valid
                                                   ? FloppySectorFlags.None
                                                   : FloppySectorFlags.DataCrcError),
                                      Encoding = FloppyEncoding.Mfm,
                                      Status   = blocks[b].valid ? SectorStatus.Dumped : SectorStatus.Errored
                                  },
                                  block[..size],
                                  null,
                                  new Dictionary<SectorTagType, byte[]>
                                  {
                                      [SectorTagType.FloppyDataMark]     = [FamicomDiskSide.GAP_END],
                                      [SectorTagType.FloppyDataChecksum] = block[size..]
                                  });
            }

            sides                =  Math.Max(sides, side + 1);
            _imageInfo.ImageSize += (ulong)bytes.Length;
        }

        if(sides == 0) return ErrorNumber.InvalidArgument;

        _layout.Complete();

        _imageInfo.Sectors         = _layout.UserSectors;
        _imageInfo.OverflowSectors = (uint)_layout.OverflowSectors;
        _imageInfo.SectorSize      = _layout.SectorSize;

        _sectorChecksums = new Dictionary<ulong, bool?>();

        foreach(FloppyTrackInfo track in _layout.FloppyTracks)
        {
            if(_layout.GetFloppyTrackLayout(track.Head, track.Track, track.SubTrack, out _,
                                            out FloppySectorInfo[] slots) !=
               ErrorNumber.NoError)
                continue;

            foreach(FloppySectorInfo slot in slots.Where(static s => s.AddressKind != FloppyAddressKind.None &&
                                                                     s.TwinIndex   == 0))
                _sectorChecksums[slot.SectorAddress] = (slot.Flags & FloppySectorFlags.DataCrcError) == 0;
        }

        _imageInfo.Application          = "FDSStick";
        _imageInfo.CreationTime         = imageFilter.CreationTime;
        _imageInfo.LastModificationTime = imageFilter.LastWriteTime;
        _imageInfo.MediaTitle           = Path.GetFileNameWithoutExtension(imageFilter.Filename);
        _imageInfo.MediaType            = MediaType.QuickDisk;
        _imageInfo.MetadataMediaType    = MetadataMediaType.BlockMedia;
        _imageInfo.ReadableSectorTags.Add(SectorTagType.FloppyDataMark);
        _imageInfo.ReadableSectorTags.Add(SectorTagType.FloppyDataChecksum);
        _imageInfo.Heads           = (uint)Math.Min(2, sides);
        _imageInfo.Cylinders       = (uint)(sides + 1) / 2;
        _imageInfo.SectorsPerTrack = 0;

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