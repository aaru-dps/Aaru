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
//     Reads CPCEMU disk images.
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
using Aaru.Checksums;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Decoders.Floppy;
using Aaru.Helpers;
using Aaru.Logging;

namespace Aaru.Images;

public sealed partial class Cpcdsk
{
#region IMediaImage Members

    /// <inheritdoc />
    public ErrorNumber Open(IFilter imageFilter)
    {
        Stream stream = imageFilter.GetDataForkStream();
        stream.Seek(0, SeekOrigin.Begin);

        if(stream.Length < 512) return ErrorNumber.InvalidArgument;

        var headerB = new byte[256];
        stream.EnsureRead(headerB, 0, 256);

        int pos;

        for(pos = 0; pos < 254; pos++)
            if(headerB[pos] == 0x0D && headerB[pos + 1] == 0x0A)
                break;

        if(pos >= 254) return ErrorNumber.InvalidArgument;

        string magic = Encoding.ASCII.GetString(headerB, 0, pos);

        stream.Position = pos + 2;
        stream.EnsureRead(headerB, 0, 256);

        DiskInfo header = Marshal.ByteArrayToStructureLittleEndian<DiskInfo>(headerB);

        if(!string.Equals(CPCDSK_ID, magic, StringComparison.InvariantCultureIgnoreCase) &&
           !string.Equals(EDSK_ID,   magic, StringComparison.InvariantCultureIgnoreCase) &&
           !string.Equals(DU54_ID,   magic, StringComparison.InvariantCultureIgnoreCase))
            return ErrorNumber.InvalidArgument;

        _extended = string.Equals(EDSK_ID, magic, StringComparison.InvariantCultureIgnoreCase);
        AaruLogging.Debug(MODULE_NAME, Localization.Extended_equals_0, _extended);

        AaruLogging.Debug(MODULE_NAME, Localization.magic_equals_0_quoted, magic);

        AaruLogging.Debug(MODULE_NAME, "header.magic = \"{0}\"", StringHandlers.CToString(header.magic));

        AaruLogging.Debug(MODULE_NAME, "header.creator = \"{0}\"", StringHandlers.CToString(header.creator));

        AaruLogging.Debug(MODULE_NAME, "header.tracks = {0}", header.tracks);
        AaruLogging.Debug(MODULE_NAME, "header.sides = {0}",  header.sides);

        if(header.tracks == 0 || header.sides == 0 || header.tracks * header.sides > header.tracksizeTable.Length)
        {
            AaruLogging.Error(Localization.Not_the_expected_track_info);

            return ErrorNumber.InvalidArgument;
        }

        if(!_extended)
            AaruLogging.Debug(MODULE_NAME, "header.tracksize = {0}", header.tracksize);
        else
        {
            for(var i = 0; i < header.tracks; i++)
            {
                for(var j = 0; j < header.sides; j++)
                {
                    AaruLogging.Debug(MODULE_NAME,
                                      Localization.Track_0_Side_1_size_equals_2,
                                      i,
                                      j,
                                      header.tracksizeTable[i * header.sides + j] * 256);
                }
            }
        }

        ulong sectorCount = 0;
        _layout = new FloppyLayout();
        ulong readtracks        = 0;
        var   allTracksSameSize = true;
        ulong sectorsPerTrack   = 0;

        // Seek to first track descriptor
        stream.Seek(256, SeekOrigin.Begin);

        for(var i = 0; i < header.tracks; i++)
        {
            for(var j = 0; j < header.sides; j++)
            {
                // Track not stored in image
                if(_extended && header.tracksizeTable[i * header.sides + j] == 0) continue;

                long trackPos = stream.Position;

                var trackB = new byte[256];
                stream.EnsureRead(trackB, 0, 256);
                TrackInfo trackInfo = Marshal.ByteArrayToStructureLittleEndian<TrackInfo>(trackB);

                if(!string.Equals(TRACK_ID,
                                  Encoding.ASCII.GetString(trackInfo.magic),
                                  StringComparison.InvariantCultureIgnoreCase))
                {
                    AaruLogging.Error(Localization.Not_the_expected_track_info);

                    return ErrorNumber.InvalidArgument;
                }

                AaruLogging.Debug(MODULE_NAME,
                                  "trackInfo[{1}:{2}].magic = \"{0}\"",
                                  StringHandlers.CToString(trackInfo.magic),
                                  i,
                                  j);

                AaruLogging.Debug(MODULE_NAME, "trackInfo[{1}:{2}].bps = {0}", SizeCodeToBytes(trackInfo.bps), i, j);

                AaruLogging.Debug(MODULE_NAME, "trackInfo[{1}:{2}].dataRate = {0}", trackInfo.dataRate, i, j);

                AaruLogging.Debug(MODULE_NAME, "trackInfo[{1}:{2}].filler = 0x{0:X2}", trackInfo.filler, i, j);

                AaruLogging.Debug(MODULE_NAME, "trackInfo[{1}:{2}].gap3 = 0x{0:X2}", trackInfo.gap3, i, j);

                AaruLogging.Debug(MODULE_NAME, "trackInfo[{1}:{2}].padding = {0}", trackInfo.padding, i, j);

                AaruLogging.Debug(MODULE_NAME, "trackInfo[{1}:{2}].recordingMode = {0}", trackInfo.recordingMode, i, j);

                AaruLogging.Debug(MODULE_NAME, "trackInfo[{1}:{2}].sectors = {0}", trackInfo.sectors, i, j);

                AaruLogging.Debug(MODULE_NAME, "trackInfo[{1}:{2}].side = {0}", trackInfo.side, i, j);

                AaruLogging.Debug(MODULE_NAME, "trackInfo[{1}:{2}].track = {0}", trackInfo.track, i, j);

                if(trackInfo.sectors > trackInfo.sectorsInfo.Length)
                {
                    AaruLogging.Error(Localization.Not_the_expected_track_info);

                    return ErrorNumber.InvalidArgument;
                }

                if(trackInfo.sectors != sectorsPerTrack)
                {
                    if(sectorsPerTrack == 0)
                        sectorsPerTrack = trackInfo.sectors;
                    else
                        allTracksSameSize = false;
                }

                _layout.AddTrack(new FloppyTrackInfo
                {
                    Head     = (uint)j,
                    Track    = (ushort)i,
                    Encoding = trackInfo.recordingMode == 1 ? FloppyEncoding.Fm : FloppyEncoding.Mfm,
                    DataRateKbps = trackInfo.dataRate switch
                                   {
                                       1 => 250,
                                       2 => 500,
                                       3 => 1000,
                                       _ => 0
                                   }
                });

                // In the order they are stored, which is the order they were found in the track
                for(var k = 1; k <= trackInfo.sectors; k++)
                {
                    SectorInfo sectorInfo = trackInfo.sectorsInfo[k - 1];

                    AaruLogging.Debug(MODULE_NAME,
                                      "trackInfo[{1}:{2}].sector[{3}].id = 0x{0:X2}",
                                      sectorInfo.id,
                                      i,
                                      j,
                                      k);

                    AaruLogging.Debug(MODULE_NAME,
                                      "trackInfo[{1}:{2}].sector[{3}].len = {0}",
                                      sectorInfo.len,
                                      i,
                                      j,
                                      k);

                    AaruLogging.Debug(MODULE_NAME,
                                      "trackInfo[{1}:{2}].sector[{3}].side = {0}",
                                      sectorInfo.side,
                                      i,
                                      j,
                                      k);

                    AaruLogging.Debug(MODULE_NAME,
                                      "trackInfo[{1}:{2}].sector[{3}].size = {0}",
                                      SizeCodeToBytes(sectorInfo.size),
                                      i,
                                      j,
                                      k);

                    AaruLogging.Debug(MODULE_NAME,
                                      "trackInfo[{1}:{2}].sector[{3}].st1 = 0x{0:X2}",
                                      sectorInfo.st1,
                                      i,
                                      j,
                                      k);

                    AaruLogging.Debug(MODULE_NAME,
                                      "trackInfo[{1}:{2}].sector[{3}].st2 = 0x{0:X2}",
                                      sectorInfo.st2,
                                      i,
                                      j,
                                      k);

                    AaruLogging.Debug(MODULE_NAME,
                                      "trackInfo[{1}:{2}].sector[{3}].track = {0}",
                                      sectorInfo.track,
                                      i,
                                      j,
                                      k);

                    int sizeBytes = SizeCodeToBytes(sectorInfo.size);
                    int sectLen   = _extended ? sectorInfo.len : sizeBytes;

                    var stored = new byte[sectLen];
                    stream.EnsureRead(stored, 0, sectLen);

                    // Extended images store every copy read of a weak sector, one after the other
                    int copies = sizeBytes > 0 && sectLen > sizeBytes && sectLen % sizeBytes == 0
                                     ? sectLen / sizeBytes
                                     : 1;

                    FloppySectorFlags flags  = FloppySectorFlags.None;
                    SectorStatus      status = SectorStatus.Dumped;

                    // ST1 DE (CRC error) with ST2 DD is a data field CRC error, without it an ID field CRC error
                    if((sectorInfo.st1 & ST1_DATA_ERROR) != 0)
                    {
                        flags |= (sectorInfo.st2 & ST2_DATA_ERROR_IN_DATA_FIELD) != 0
                                     ? FloppySectorFlags.DataCrcError
                                     : FloppySectorFlags.IdCrcError;

                        status = SectorStatus.Errored;
                    }

                    if((sectorInfo.st2 & ST2_MISSING_DATA_ADDRESS_MARK) != 0) flags |= FloppySectorFlags.NoDataField;

                    if((sectorInfo.st2 & ST2_CONTROL_MARK) != 0) flags |= FloppySectorFlags.DeletedMark;

                    if(copies > 1) flags |= FloppySectorFlags.Weak;

                    var amForCrc = new byte[8];
                    amForCrc[0] = 0xA1;
                    amForCrc[1] = 0xA1;
                    amForCrc[2] = 0xA1;
                    amForCrc[3] = (byte)IBMIdType.AddressMark;
                    amForCrc[4] = sectorInfo.track;
                    amForCrc[5] = sectorInfo.side;
                    amForCrc[6] = sectorInfo.id;
                    amForCrc[7] = (byte)sectorInfo.size;

                    CRC16IbmContext.Data(amForCrc, 8, out byte[] amCrc);

                    var addressMark = new byte[22];
                    Array.Copy(amForCrc, 0, addressMark, 12, 8);
                    Array.Copy(amCrc,    0, addressMark, 20, 2);

                    for(var copy = 0; copy < copies; copy++)
                    {
                        byte[] sector = null;

                        // Stored data shorter than the sector is padded, longer is cut to the sector size
                        if(sectLen > 0 && sizeBytes > 0)
                        {
                            sector = new byte[sizeBytes];
                            Array.Copy(stored, copy * sizeBytes, sector, 0, Math.Min(sizeBytes, sectLen));
                        }

                        _layout.AddSector((uint)j,
                                          (ushort)i,
                                          0,
                                          new FloppySectorInfo
                                          {
                                              IdCylinder = sectorInfo.track,
                                              IdHead     = sectorInfo.side,
                                              IdSector   = sectorInfo.id,
                                              IdSizeCode = (byte)sectorInfo.size,
                                              Flags      = flags,
                                              Status     = status
                                          },
                                          sector,
                                          null,
                                          new Dictionary<SectorTagType, byte[]>
                                          {
                                              [SectorTagType.FloppyAddressMark] = addressMark
                                          });

                        if(sector?.Length > _imageInfo.SectorSize) _imageInfo.SectorSize = (uint)sector.Length;
                    }

                    sectorCount++;
                }

                stream.Seek(trackPos, SeekOrigin.Begin);

                if(_extended)
                {
                    stream.Seek(header.tracksizeTable[i * header.sides + j] * 256, SeekOrigin.Current);
                    _imageInfo.ImageSize += (ulong)(header.tracksizeTable[i * header.sides + j] * 256) - 256;
                }
                else
                {
                    stream.Seek(header.tracksize, SeekOrigin.Current);
                    _imageInfo.ImageSize += (ulong)header.tracksize - 256;
                }

                readtracks++;
            }
        }

        // Sectors whose IDs fit the geometry the tracks have get its addresses, any other an overflow address
        _layout.Complete();

        AaruLogging.Debug(MODULE_NAME, Localization.Read_0_sectors,             sectorCount);
        AaruLogging.Debug(MODULE_NAME, Localization.Read_0_tracks,              readtracks);
        AaruLogging.Debug(MODULE_NAME, Localization.All_tracks_are_same_size_0, allTracksSameSize);

        _imageInfo.Application          = StringHandlers.CToString(header.creator);
        _imageInfo.CreationTime         = imageFilter.CreationTime;
        _imageInfo.LastModificationTime = imageFilter.LastWriteTime;
        _imageInfo.MediaTitle           = Path.GetFileNameWithoutExtension(imageFilter.Filename);
        _imageInfo.Sectors              = _layout.UserSectors;
        _imageInfo.OverflowSectors      = (uint)_layout.OverflowSectors;
        _imageInfo.MetadataMediaType    = MetadataMediaType.BlockMedia;
        _imageInfo.MediaType            = MediaType.CompactFloppy;
        _imageInfo.ReadableSectorTags.Add(SectorTagType.FloppyAddressMark);

        // The geometry is that of the user sectors, not every track of the image
        (_imageInfo.Cylinders, _imageInfo.Heads, _imageInfo.SectorsPerTrack) = _layout.Geometry;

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

#endregion
}