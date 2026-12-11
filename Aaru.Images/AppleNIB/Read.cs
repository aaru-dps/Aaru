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
//     Reads Apple nibbelized disk images.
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

using System.Collections.Generic;
using System.IO;
using System.Linq;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Decoders.Floppy;
using Aaru.Helpers;
using Aaru.Logging;

namespace Aaru.Images;

public sealed partial class AppleNib
{
#region IMediaImage Members

    /// <inheritdoc />
    public ErrorNumber Open(IFilter imageFilter)
    {
        Stream stream = imageFilter.GetDataForkStream();
        stream.Seek(0, SeekOrigin.Begin);

        if(stream.Length < 512) return ErrorNumber.InvalidArgument;

        var buffer = new byte[stream.Length];
        stream.EnsureRead(buffer, 0, buffer.Length);

        AaruLogging.Debug(MODULE_NAME, Localization.Decoding_whole_image);
        List<Apple2.RawTrack> tracks = Apple2.MarshalDisk(buffer);
        AaruLogging.Debug(MODULE_NAME, Localization.Got_0_tracks, tracks.Count);

        if(tracks.Count == 0) return ErrorNumber.InvalidArgument;

        // 6-and-2 disks have 16 sectors per track, 5-and-3 disks have 13
        int  gcr53Sectors = tracks.Sum(static t => t.sectors.Count(static s => s.addressField.prologue[2] == 0xB5));
        int  allSectors   = tracks.Sum(static t => t.sectors.Length);
        bool gcr53        = gcr53Sectors * 2 > allSectors;
        var  spt          = (ushort)(gcr53 ? 13 : 16);

        ulong[] skewing = _proDosSkewing;

        // Detect DOS 3.3 disks, whose sectors are skewed differently from ProDOS ones
        if(!gcr53 && tracks.Count > 17)
        {
            foreach(bool isDos in from sector in tracks[17].sectors
                                  where sector.addressField.sector.SequenceEqual(new byte[]
                                  {
                                      170, 170
                                  })
                                  select Apple2.DecodeSector(sector)
                                  into sector0
                                  where sector0 != null
                                  select sector0[0x01] == 17  &&
                                         sector0[0x02] < 16   &&
                                         sector0[0x27] <= 122 &&
                                         sector0[0x34] == 35  &&
                                         sector0[0x35] == 16  &&
                                         sector0[0x36] == 0   &&
                                         sector0[0x37] == 1)
            {
                if(isDos) skewing = _dosSkewing;

                AaruLogging.Debug(MODULE_NAME,
                                  skewing.SequenceEqual(_dosSkewing)
                                      ? Localization.Using_DOS_skewing
                                      : Localization.Using_ProDOS_skewing);
            }
        }

        _layout = new FloppyLayout();

        // Logical sectors of 16-sector disks follow the skewing of their operating system
        if(!gcr53) _layout.SetSkewTable(1, skewing.Select(static s => (ushort)s).ToArray());

        _layout.SetMappings([
            new FloppyMapping
            {
                FirstLba        = 0,
                Region          = FloppyMappingRegion.User,
                FirstCylinder   = 0,
                LastCylinder    = (ushort)(tracks.Count - 1),
                FirstHead       = 0,
                LastHead        = 0,
                SectorsPerTrack = spt,
                FirstSectorId   = 0,
                SectorSize      = 256,
                SizeCode        = 1,
                Order           = FloppyTrackOrder.Interleaved,
                SkewTable       = gcr53 ? (byte)0 : (byte)1
            }
        ]);

        for(var i = 0; i < tracks.Count; i++)
        {
            Apple2.RawSector[] sectors = tracks[i].sectors;

            _layout.AddTrack(new FloppyTrackInfo
            {
                Head         = 0,
                Track        = (ushort)i,
                Encoding     = gcr53 ? FloppyEncoding.AppleGcr53 : FloppyEncoding.AppleGcr62,
                Flags        = sectors.Length == 0 ? FloppyTrackFlags.Unformatted : FloppyTrackFlags.Complete,
                DataRateKbps = 250,
                Rpm          = 300
            });

            // In the order their nibbles are in the track
            foreach(Apple2.RawSector sector in sectors)
            {
                Apple2.RawAddressField field    = sector.addressField;
                byte                   volume   = Decode4And4(field.volume);
                byte                   idTrack  = Decode4And4(field.track);
                byte                   idSector = Decode4And4(field.sector);
                byte[]                 cooked   = Apple2.DecodeSector(sector);
                bool?                  verified = Apple2.VerifySector(sector);
                FloppySectorFlags      flags    = FloppySectorFlags.NoSizeCode;

                if(!Apple2.VerifyAddressField(field))
                    flags |= FloppySectorFlags.IdCrcError;
                else if(verified == false) flags |= FloppySectorFlags.DataCrcError;

                if(idTrack != i) flags |= FloppySectorFlags.IdMismatch;

                AaruLogging.Debug(MODULE_NAME,
                                  Localization.Hardware_sector_0_of_track_1_goes_to_logical_sector_2,
                                  idSector,
                                  i,
                                  idSector < spt && idTrack == i
                                      ? (gcr53 ? idSector : skewing[idSector]) + (ulong)(i * spt)
                                      : ulong.MaxValue);

                _layout.AddSector(0,
                                  (ushort)i,
                                  0,
                                  new FloppySectorInfo
                                  {
                                      IdCylinder = idTrack,
                                      IdHead     = 0,
                                      IdSector   = idSector,
                                      IdSizeCode = 1,
                                      Flags      = flags,
                                      Encoding = field.prologue[2] == 0xB5
                                                     ? FloppyEncoding.AppleGcr53
                                                     : FloppyEncoding.AppleGcr62,
                                      Status = cooked == null
                                                   ? SectorStatus.NotDumped
                                                   : verified == false
                                                       ? SectorStatus.Errored
                                                       : SectorStatus.Dumped
                                  },
                                  cooked,
                                  Apple2.MarshalSector(sector),
                                  new Dictionary<SectorTagType, byte[]>
                                  {
                                      [SectorTagType.FloppyAddressMark] = Apple2.MarshalAddressField(field),
                                      [SectorTagType.AppleIIVolume]     = [volume]
                                  });
            }
        }

        _layout.Complete();
        _imageInfo.Sectors         = _layout.UserSectors;
        _imageInfo.OverflowSectors = (uint)_layout.OverflowSectors;

        AaruLogging.Debug(MODULE_NAME, Localization.Got_0_sectors, _imageInfo.Sectors);

        // Result of the checksums of the first instance of every address
        _sectorChecksums = new Dictionary<ulong, bool?>();

        foreach(FloppyTrackInfo track in _layout.FloppyTracks)
        {
            if(_layout.GetFloppyTrackLayout(track.Head, track.Track, track.SubTrack, out _,
                                            out FloppySectorInfo[] slots) !=
               ErrorNumber.NoError)
                continue;

            foreach(FloppySectorInfo slot in slots.Where(static s => s.AddressKind != FloppyAddressKind.None &&
                                                                     s.TwinIndex   == 0))
            {
                _sectorChecksums[slot.SectorAddress] = slot.Status == SectorStatus.NotDumped
                                                           ? null
                                                           : (slot.Flags & (FloppySectorFlags.IdCrcError |
                                                                            FloppySectorFlags.DataCrcError)) ==
                                                             0;
            }
        }

        _imageInfo.ImageSize            = (ulong)imageFilter.DataForkLength;
        _imageInfo.CreationTime         = imageFilter.CreationTime;
        _imageInfo.LastModificationTime = imageFilter.LastWriteTime;
        _imageInfo.MediaTitle           = Path.GetFileNameWithoutExtension(imageFilter.Filename);

        _imageInfo.MediaType = _imageInfo.Sectors switch
                               {
                                   455 => MediaType.Apple32SS,
                                   560 => MediaType.Apple33SS,
                                   _   => MediaType.Unknown
                               };

        _imageInfo.SectorSize        = 256;
        _imageInfo.MetadataMediaType = MetadataMediaType.BlockMedia;
        _imageInfo.ReadableSectorTags.Add(SectorTagType.FloppyAddressMark);
        _imageInfo.ReadableSectorTags.Add(SectorTagType.AppleIIVolume);

        switch(_imageInfo.MediaType)
        {
            case MediaType.Apple32SS:
                _imageInfo.Cylinders       = 35;
                _imageInfo.Heads           = 1;
                _imageInfo.SectorsPerTrack = 13;

                break;
            case MediaType.Apple33SS:
                _imageInfo.Cylinders       = 35;
                _imageInfo.Heads           = 1;
                _imageInfo.SectorsPerTrack = 16;

                break;
        }

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadSector(ulong sectorAddress, bool negative, out byte[] buffer, out SectorStatus sectorStatus) =>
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

    /// <summary>Decodes a 4-and-4 encoded byte of an address field</summary>
    /// <param name="data">Two nibbles, odd bits first then even bits</param>
    static byte Decode4And4(byte[] data)
    {
        return (byte)(((data[0] & 0x55) << 1 | data[1] & 0x55) & 0xFF);
    }
}