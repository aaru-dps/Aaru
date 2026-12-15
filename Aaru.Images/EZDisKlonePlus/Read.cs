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
//     Reads EZ-DisKlone Plus floppy disk files.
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
using Aaru.Checksums;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.Helpers;
using Aaru.Logging;

namespace Aaru.Images;

public sealed partial class EzDisKlonePlus
{
#region IMediaImage Members

    /// <inheritdoc />
    public ErrorNumber Open(IFilter imageFilter)
    {
        Stream stream = imageFilter.GetDataForkStream();

        if(stream.Length < HEADER_SIZE) return ErrorNumber.InvalidArgument;

        stream.Seek(0, SeekOrigin.Begin);

        byte[] buffer = new byte[HEADER_SIZE];
        stream.EnsureRead(buffer, 0, HEADER_SIZE);

        if(!IsValidHeader(buffer, out Header header)) return ErrorNumber.InvalidArgument;

        DiskType diskType  = _diskTypes[header.diskType];
        int      trackSize = diskType.SectorsPerTrack * SECTOR_SIZE;
        int      tracks    = header.cylinders * diskType.Heads;

        AaruLogging.Debug(MODULE_NAME, "header.diskType = {0}",  header.diskType);
        AaruLogging.Debug(MODULE_NAME, "header.version = {0}",   header.version);
        AaruLogging.Debug(MODULE_NAME, "header.cylinders = {0}", header.cylinders);

        // Cylinders the file does not store are left formatted when EZ-DisKlone Plus writes the diskette back
        byte[] disk = new byte[diskType.Cylinders * diskType.Heads * trackSize];
        ArrayHelpers.ArrayFill(disk, FORMAT_FILLER);

        byte[] trackHeaderBuffer = new byte[TRACK_HEADER_SIZE];

        for(int track = 0; track < tracks; track++)
        {
            if(stream.Position + TRACK_HEADER_SIZE > stream.Length)
            {
                AaruLogging.Error(Localization.EzDisKlonePlus_track_0_goes_beyond_end_of_file, track);

                return ErrorNumber.InvalidArgument;
            }

            stream.EnsureRead(trackHeaderBuffer, 0, TRACK_HEADER_SIZE);
            TrackHeader trackHeader = Marshal.ByteArrayToStructureLittleEndian<TrackHeader>(trackHeaderBuffer);

            AaruLogging.Debug(MODULE_NAME,
                              Localization.EzDisKlonePlus_track_0_storage_1_length_2_crc_3,
                              track,
                              trackHeader.storage,
                              trackHeader.length,
                              trackHeader.crc);

            if(stream.Position + trackHeader.length > stream.Length)
            {
                AaruLogging.Error(Localization.EzDisKlonePlus_track_0_goes_beyond_end_of_file, track);

                return ErrorNumber.InvalidArgument;
            }

            byte[] stored = new byte[trackHeader.length];
            stream.EnsureRead(stored, 0, stored.Length);

            CRC16IbmContext.Data(stored, (uint)stored.Length, out byte[] crc);

            if((crc[0] << 8 | crc[1]) != trackHeader.crc)
            {
                AaruLogging.Error(Localization.EzDisKlonePlus_track_0_fails_its_CRC, track);

                return ErrorNumber.InvalidArgument;
            }

            switch(trackHeader.storage)
            {
                case TrackStorage.Stored:
                    if(stored.Length != trackSize)
                    {
                        AaruLogging.Error(Localization.EzDisKlonePlus_track_0_is_not_a_whole_track, track);

                        return ErrorNumber.InvalidArgument;
                    }

                    Array.Copy(stored, 0, disk, track * trackSize, trackSize);

                    break;
                case TrackStorage.Compressed:
                    int decoded = Decompress(stored, disk, track * trackSize, trackSize);

                    // EZ-DisKlone Plus refuses a track that does not decompress to exactly a whole track. Keep the
                    // track when it decompresses to more, as other tools do, as the track is whole.
                    if(decoded < trackSize)
                    {
                        AaruLogging.Error(Localization.EzDisKlonePlus_track_0_is_not_a_whole_track, track);

                        return ErrorNumber.InvalidArgument;
                    }

                    if(decoded > trackSize)
                    {
                        AaruLogging.Debug(MODULE_NAME,
                                          Localization.EzDisKlonePlus_track_0_decompresses_to_1_bytes,
                                          track,
                                          decoded);
                    }

                    break;
                default:
                    AaruLogging.Error(Localization.EzDisKlonePlus_track_0_has_unknown_storage_1,
                                      track,
                                      (byte)trackHeader.storage);

                    return ErrorNumber.InvalidArgument;
            }
        }

        if(stream.Position < stream.Length)
        {
            AaruLogging.Debug(MODULE_NAME,
                              Localization.EzDisKlonePlus_0_bytes_after_last_track,
                              stream.Length - stream.Position);
        }

        _decodedDisk = disk;

        _imageInfo.Application          = "EZ-DisKlone Plus";
        _imageInfo.Comments             = StringHandlers.CToString(header.description, Encoding.GetEncoding("ibm437"));
        _imageInfo.CreationTime         = imageFilter.CreationTime;
        _imageInfo.LastModificationTime = imageFilter.LastWriteTime;
        _imageInfo.MediaTitle           = Path.GetFileNameWithoutExtension(imageFilter.Filename);
        _imageInfo.ImageSize            = (ulong)(stream.Length - HEADER_SIZE);
        _imageInfo.Cylinders            = diskType.Cylinders;
        _imageInfo.Heads                = diskType.Heads;
        _imageInfo.SectorsPerTrack      = diskType.SectorsPerTrack;
        _imageInfo.SectorSize           = SECTOR_SIZE;
        _imageInfo.Sectors              = (ulong)(disk.Length / SECTOR_SIZE);
        _imageInfo.MetadataMediaType    = MetadataMediaType.BlockMedia;

        _imageInfo.MediaType = Geometry.GetMediaType((diskType.Cylinders, diskType.Heads, diskType.SectorsPerTrack,
                                                      SECTOR_SIZE, MediaEncoding.MFM, false));

        AaruLogging.Verbose(Localization.EzDisKlonePlus_image_contains_a_disk_of_type_0, _imageInfo.MediaType);

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadSector(ulong sectorAddress, bool negative, out byte[] buffer, out SectorStatus sectorStatus)
    {
        sectorStatus = SectorStatus.Dumped;

        return ReadSectors(sectorAddress, negative, 1, out buffer, out _);
    }

    /// <inheritdoc />
    public ErrorNumber ReadSectors(ulong              sectorAddress, bool negative, uint length, out byte[] buffer,
                                   out SectorStatus[] sectorStatus)
    {
        buffer       = null;
        sectorStatus = null;

        if(negative) return ErrorNumber.NotSupported;

        if(sectorAddress > _imageInfo.Sectors - 1) return ErrorNumber.OutOfRange;

        if(sectorAddress + length > _imageInfo.Sectors) return ErrorNumber.OutOfRange;

        buffer       = new byte[length * _imageInfo.SectorSize];
        sectorStatus = new SectorStatus[length];

        for(uint i = 0; i < length; i++) sectorStatus[i] = SectorStatus.Dumped;

        Array.Copy(_decodedDisk, (int)sectorAddress * _imageInfo.SectorSize, buffer, 0, length * _imageInfo.SectorSize);

        return ErrorNumber.NoError;
    }

#endregion

    /// <summary>Checks the header of a file, as EZ-DisKlone Plus does before loading it</summary>
    /// <param name="buffer">The first <see cref="HEADER_SIZE" /> bytes of the file</param>
    /// <param name="header">The header</param>
    /// <returns><c>true</c> if it is the header of an EZ-DisKlone Plus floppy disk file</returns>
    static bool IsValidHeader(byte[] buffer, out Header header)
    {
        header = Marshal.ByteArrayToStructureLittleEndian<Header>(buffer);

        if(header.magic    != MAGIC                 ||
           header.reserved != 0                     ||
           header.diskType >= _diskTypes.Length     ||
           header.version  != FORMAT_VERSION        ||
           header.cylinders > _diskTypes[header.diskType].Cylinders)
            return false;

        // Only the high byte and the low 3 bits of the CRC are stored
        CRC16IbmContext.Data(buffer, HEADER_CHECKSUMMED, out byte[] crc);

        return header.checksumHigh == crc[0] && header.checksumLow == (crc[1] & 7);
    }

    /// <summary>Decompresses a track</summary>
    /// <param name="source">The track as stored in the file</param>
    /// <param name="destination">Where to put the decompressed track</param>
    /// <param name="offset">Offset of the track in <paramref name="destination" /></param>
    /// <param name="trackSize">Bytes in a track, nothing is written past them</param>
    /// <returns>Bytes the track decompresses to, -1 if the compressed data ends in the middle of a code</returns>
    static int Decompress(byte[] source, byte[] destination, int offset, int trackSize)
    {
        int decoded = 0;
        int pos     = 0;

        // Each code is a count in its low 7 bits, followed either by a byte to repeat count times, if the high bit
        // is set, or by count literal bytes
        while(pos < source.Length)
        {
            byte code  = source[pos++];
            int  count = code & RUN_COUNT_MASK;

            if((code & RUN_FLAG) != 0)
            {
                if(pos >= source.Length) return -1;

                byte value = source[pos++];

                for(int i = 0; i < count; i++)
                {
                    if(decoded < trackSize) destination[offset + decoded] = value;

                    decoded++;
                }

                continue;
            }

            if(pos + count > source.Length) return -1;

            for(int i = 0; i < count; i++)
            {
                if(decoded < trackSize) destination[offset + decoded] = source[pos + i];

                decoded++;
            }

            pos += count;
        }

        return decoded;
    }
}