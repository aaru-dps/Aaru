// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Read.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disc image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Reads Xbox 360 Secure Virtual Optical Disc (SVOD) images.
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
using System.Security.Cryptography;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Helpers;
using Aaru.Logging;
using Humanizer;
using Track = Aaru.CommonTypes.Structs.Track;
using TrackType = Aaru.CommonTypes.Enums.TrackType;
using Session = Aaru.CommonTypes.Structs.Session;

namespace Aaru.Images;

public sealed partial class Svod
{
#region IOpticalMediaImage Members

    /// <inheritdoc />
    public ErrorNumber Open(IFilter imageFilter)
    {
        if(!ReadHeader(imageFilter, out Package header, out VolumeDescriptor descriptor))
            return ErrorNumber.InvalidArgument;

        AaruLogging.Debug(MODULE_NAME, "Content type: 0x{0:X8}",       header.Metadata.ContentType);
        AaruLogging.Debug(MODULE_NAME, "Title ID: 0x{0:X8}",           header.Metadata.TitleId);
        AaruLogging.Debug(MODULE_NAME, "Data file count: {0}",         header.Metadata.DataFileCount);
        AaruLogging.Debug(MODULE_NAME, "Data files combined size: {0}", header.Metadata.DataFileCombinedSize);
        AaruLogging.Debug(MODULE_NAME, "Device features: 0x{0:X2}",    descriptor.DeviceFeatures);
        AaruLogging.Debug(MODULE_NAME, "Data block count: {0}",        descriptor.DataBlockCount);
        AaruLogging.Debug(MODULE_NAME, "Data block offset: {0}",       descriptor.DataBlockOffset);

        _enhancedLayout  = (descriptor.DeviceFeatures & ENHANCED_GDF_LAYOUT) != 0;
        _dataBlockCount  = descriptor.DataBlockCount;
        _dataBlockOffset = descriptor.DataBlockOffset;
        _topHash         = descriptor.TopHash;

        // Data blocks stored in the files, the enhanced layout adds the volume descriptor one
        ulong storedBlocks = _dataBlockCount + (_enhancedLayout ? 1UL : 0UL);

        if(_dataBlockCount == 0 || storedBlocks > (ulong)header.Metadata.DataFileCount * BLOCKS_PER_FILE)
            return ErrorNumber.InvalidArgument;

        _dataStreams = new Stream[header.Metadata.DataFileCount];

        for(var i = 0; i < _dataStreams.Length; i++)
        {
            string path = GetDataFilePath(imageFilter, i);

            if(!File.Exists(path))
            {
                AaruLogging.Error(Localization.Cannot_find_data_file_0, path);

                return ErrorNumber.NoSuchFile;
            }

            IFilter dataFilter = PluginRegister.Singleton.GetFilter(path);

            if(dataFilter is null)
            {
                AaruLogging.Error(Localization.Cannot_find_data_file_0, path);

                return ErrorNumber.NoSuchFile;
            }

            _dataStreams[i] = dataFilter.GetDataForkStream();
        }

        // The last data block must be in the files
        GetDataBlockPosition((uint)(storedBlocks - 1), out int lastFile, out long lastPosition, out _);

        if(lastFile >= _dataStreams.Length || lastPosition + BLOCK_SIZE > _dataStreams[lastFile].Length)
        {
            AaruLogging.Error(Localization.Data_files_are_shorter_than_the_header_says);

            return ErrorNumber.InvalidArgument;
        }

        if(_dataStreams[0].Length >= BLOCK_SIZE)
        {
            var masterHashBlock = new byte[BLOCK_SIZE];
            _dataStreams[0].Seek(0, SeekOrigin.Begin);
            _dataStreams[0].EnsureRead(masterHashBlock, 0, BLOCK_SIZE);

            if(!SHA1.HashData(masterHashBlock).SequenceEqual(_topHash))
                AaruLogging.Debug(MODULE_NAME, "Top hash does not match the first master hash block");
        }

        _imageInfo.MediaType            = MediaType.XGD2;
        _imageInfo.MetadataMediaType    = MetadataMediaType.OpticalDisc;
        _imageInfo.SectorSize           = SECTOR_SIZE;
        _imageInfo.Sectors              = ((ulong)_dataBlockOffset + _dataBlockCount) * SECTORS_PER_BLOCK;
        _imageInfo.ImageSize            = storedBlocks * BLOCK_SIZE;
        _imageInfo.CreationTime         = imageFilter.CreationTime;
        _imageInfo.LastModificationTime = imageFilter.LastWriteTime;
        _imageInfo.MediaSequence        = header.Metadata.DiscNumber;
        _imageInfo.LastMediaSequence    = header.Metadata.DiscInSet;
        _imageInfo.HasPartitions        = true;
        _imageInfo.HasSessions          = true;

        string displayName = header.Metadata.DisplayName?.Select(static n => DecodeString(n.Name))
                                   .FirstOrDefault(static n => !string.IsNullOrWhiteSpace(n));

        string description = header.Metadata.DisplayDescription?.Select(static n => DecodeString(n.Name))
                                   .FirstOrDefault(static n => !string.IsNullOrWhiteSpace(n));

        string titleName     = DecodeString(header.Metadata.TitleName);
        string publisherName = DecodeString(header.Metadata.PublisherName);

        _imageInfo.MediaTitle = !string.IsNullOrWhiteSpace(titleName)
                                    ? titleName
                                    : displayName ?? Path.GetFileName(imageFilter.Filename);

        if(!string.IsNullOrWhiteSpace(publisherName)) _imageInfo.Creator = publisherName;

        if(!string.IsNullOrWhiteSpace(description)) _imageInfo.Comments = description;

        Tracks =
        [
            new Track
            {
                Sequence          = 1,
                Session           = 1,
                Type              = TrackType.Data,
                StartSector       = 0,
                EndSector         = _imageInfo.Sectors - 1,
                Pregap            = 0,
                BytesPerSector    = (int)SECTOR_SIZE,
                RawBytesPerSector = (int)SECTOR_SIZE,
                FileType          = "BINARY",
                Filter            = imageFilter,
                File              = imageFilter.Filename
            }
        ];

        Sessions =
        [
            new Session
            {
                Sequence    = 1,
                StartSector = 0,
                EndSector   = _imageInfo.Sectors - 1,
                StartTrack  = 1,
                EndTrack    = 1
            }
        ];

        Partitions =
        [
            new Partition
            {
                Sequence = 0,
                Start    = 0,
                Length   = _imageInfo.Sectors,
                Size     = _imageInfo.Sectors * _imageInfo.SectorSize,
                Offset   = 0,
                Name     = string.Format(Localization.Track_0, 1),
                Type     = Tracks[0].Type.Humanize(),
                Scheme   = Localization.Optical_disc_track
            }
        ];

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadMediaTag(MediaTagType tag, out byte[] buffer)
    {
        buffer = null;

        return ErrorNumber.NotSupported;
    }

    /// <inheritdoc />
    public ErrorNumber ReadDpm(out DataPositionMeasurement dpm)
    {
        dpm = default(DataPositionMeasurement);

        return ErrorNumber.NotSupported;
    }

    /// <inheritdoc />
    public ErrorNumber ReadSector(ulong sectorAddress, bool negative, out byte[] buffer, out SectorStatus sectorStatus)
    {
        buffer       = null;
        sectorStatus = SectorStatus.NotDumped;

        if(negative) return ErrorNumber.InvalidArgument;

        if(sectorAddress >= _imageInfo.Sectors) return ErrorNumber.OutOfRange;

        buffer = new byte[SECTOR_SIZE];

        // Sectors left out of the package, such as the ones before the volume descriptor
        if(!SectorToDataBlock(sectorAddress, out uint dataBlock)) return ErrorNumber.NoError;

        GetDataBlockPosition(dataBlock, out int fileIndex, out long blockPosition, out _);

        long position = blockPosition + (long)(sectorAddress % SECTORS_PER_BLOCK) * SECTOR_SIZE;

        if(fileIndex >= _dataStreams.Length) return ErrorNumber.InOutError;

        Stream stream = _dataStreams[fileIndex];

        if(position + SECTOR_SIZE > stream.Length) return ErrorNumber.InOutError;

        stream.Seek(position, SeekOrigin.Begin);
        stream.EnsureRead(buffer, 0, (int)SECTOR_SIZE);

        sectorStatus = SectorStatus.Dumped;

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadSectorLong(ulong            sectorAddress, bool negative, out byte[] buffer,
                                      out SectorStatus sectorStatus) =>
        ReadSector(sectorAddress, negative, out buffer, out sectorStatus);

    /// <inheritdoc />
    public ErrorNumber ReadSectors(ulong              sectorAddress, bool negative, uint length, out byte[] buffer,
                                   out SectorStatus[] sectorStatus)
    {
        buffer       = null;
        sectorStatus = null;

        if(negative) return ErrorNumber.InvalidArgument;

        if(sectorAddress + length > _imageInfo.Sectors) return ErrorNumber.OutOfRange;

        buffer       = new byte[length * SECTOR_SIZE];
        sectorStatus = new SectorStatus[length];

        for(uint i = 0; i < length; i++)
        {
            ErrorNumber errno = ReadSector(sectorAddress + i, false, out byte[] sector, out SectorStatus status);

            if(errno != ErrorNumber.NoError) return errno;

            Array.Copy(sector, 0, buffer, i * SECTOR_SIZE, SECTOR_SIZE);
            sectorStatus[i] = status;
        }

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadSectorsLong(ulong              sectorAddress, bool negative, uint length, out byte[] buffer,
                                       out SectorStatus[] sectorStatus) =>
        ReadSectors(sectorAddress, negative, length, out buffer, out sectorStatus);

    /// <inheritdoc />
    public ErrorNumber ReadSectorTag(ulong sectorAddress, bool negative, SectorTagType tag, out byte[] buffer)
    {
        buffer = null;

        return ErrorNumber.NotSupported;
    }

    /// <inheritdoc />
    public ErrorNumber ReadSectorsTag(ulong      sectorAddress, bool negative, uint length, SectorTagType tag,
                                      out byte[] buffer)
    {
        buffer = null;

        return ErrorNumber.NotSupported;
    }

    /// <inheritdoc />
    public ErrorNumber ReadSector(ulong sectorAddress, uint track, out byte[] buffer, out SectorStatus sectorStatus) =>
        ReadSector(sectorAddress, false, out buffer, out sectorStatus);

    /// <inheritdoc />
    public ErrorNumber ReadSectorLong(ulong            sectorAddress, uint track, out byte[] buffer,
                                      out SectorStatus sectorStatus) =>
        ReadSector(sectorAddress, false, out buffer, out sectorStatus);

    /// <inheritdoc />
    public ErrorNumber ReadSectors(ulong              sectorAddress, uint length, uint track, out byte[] buffer,
                                   out SectorStatus[] sectorStatus) =>
        ReadSectors(sectorAddress, false, length, out buffer, out sectorStatus);

    /// <inheritdoc />
    public ErrorNumber ReadSectorsLong(ulong              sectorAddress, uint length, uint track, out byte[] buffer,
                                       out SectorStatus[] sectorStatus) =>
        ReadSectors(sectorAddress, false, length, out buffer, out sectorStatus);

    /// <inheritdoc />
    public ErrorNumber ReadSectorTag(ulong sectorAddress, uint track, SectorTagType tag, out byte[] buffer)
    {
        buffer = null;

        return ErrorNumber.NotSupported;
    }

    /// <inheritdoc />
    public ErrorNumber ReadSectorsTag(ulong      sectorAddress, uint length, uint track, SectorTagType tag,
                                      out byte[] buffer)
    {
        buffer = null;

        return ErrorNumber.NotSupported;
    }

    /// <inheritdoc />
    public List<Track> GetSessionTracks(Session session) => Tracks;

    /// <inheritdoc />
    public List<Track> GetSessionTracks(ushort session) => Tracks;

#endregion
}