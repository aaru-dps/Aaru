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
//     Reads Advanced Forensic Format (AFF) images.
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
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.Helpers;
using Aaru.Logging;

namespace Aaru.Images;

public sealed partial class Aff
{
#region IMediaImage Members

    /// <inheritdoc />
    public ErrorNumber Open(IFilter imageFilter)
    {
        if(!Identify(imageFilter)) return ErrorNumber.InvalidArgument;

        _segments  = new Dictionary<string, Segment>(StringComparer.Ordinal);
        _pages     = [];
        _pageCache = [];
        _streams   = [imageFilter.GetDataForkStream()];
        _imageSize = 0;

        bool encrypted = false;

        ScanSegments(_streams[0], 0, ref encrypted);

        // AFD images are a directory of AFF files, each holding some of the pages
        if(Path.GetExtension(imageFilter.ParentFolder ?? "").Equals(".afd", StringComparison.OrdinalIgnoreCase))
        {
            string[] siblings = Directory.GetFiles(imageFilter.ParentFolder, "*.aff")
                                         .Where(f => !Path.GetFileName(f)
                                                          .Equals(imageFilter.Filename,
                                                                  StringComparison.OrdinalIgnoreCase))
                                         .Order(StringComparer.OrdinalIgnoreCase)
                                         .ToArray();

            foreach(string sibling in siblings)
            {
                IFilter siblingFilter = PluginRegister.Singleton.GetFilter(sibling);

                if(siblingFilter is null || !Identify(siblingFilter)) continue;

                _streams.Add(siblingFilter.GetDataForkStream());
                ScanSegments(_streams[^1], _streams.Count - 1, ref encrypted);
            }

            AaruLogging.Debug(MODULE_NAME, "AFD with {0} files", _streams.Count);
        }

        if(encrypted)
        {
            AaruLogging.Error(Localization.Encrypted_images_are_not_yet_supported);

            return ErrorNumber.NotSupported;
        }

        if(_segments.TryGetValue(SEGMENT_PAGE_SIZE, out Segment pageSizeSegment) ||
           _segments.TryGetValue(SEGMENT_PAGE_SIZE_OLD, out pageSizeSegment))
            _pageSize = pageSizeSegment.Argument;

        if(_pageSize == 0)
        {
            AaruLogging.Error(Localization.Aff_Image_does_not_declare_a_page_size);

            return ErrorNumber.InvalidArgument;
        }

        uint sectorSize = _segments.TryGetValue(SEGMENT_SECTOR_SIZE, out Segment sectorSizeSegment) &&
                          sectorSizeSegment.Argument > 0
                              ? sectorSizeSegment.Argument
                              : 512;

        _maxCachedPages = (int)Math.Max(1, MAX_CACHE_SIZE / _pageSize);
        _badFlag        = ReadSegmentData(SEGMENT_BAD_FLAG);

        if(_badFlag is not null && _badFlag.Length != sectorSize) _badFlag = null;

        _isAfm = string.Equals(ReadStringSegment(SEGMENT_FILE_TYPE), FILE_TYPE_AFM, StringComparison.Ordinal) ||
                 Path.GetExtension(imageFilter.Filename ?? "").Equals(".afm", StringComparison.OrdinalIgnoreCase);

        ulong? imageSize = _imageSize > 0 ? _imageSize : null;

        if(_isAfm)
        {
            ErrorNumber errno = OpenRawFiles(imageFilter);

            if(errno != ErrorNumber.NoError) return errno;

            imageSize ??= (ulong)((_rawStreams.Length - 1) * _rawPartSize + _rawStreams[^1].Length);
        }
        else if(imageSize is null && _pages.Count > 0)
        {
            // Without an image size, it ends where the last page ends
            ulong       lastPage = _pages.Keys.Max();
            ErrorNumber errno    = ReadPage(lastPage, out byte[] page);

            if(errno != ErrorNumber.NoError) return errno;

            imageSize = lastPage * _pageSize + (ulong)page.Length;
        }

        _imageSize = imageSize ?? 0;

        if(_imageSize == 0) return ErrorNumber.InvalidArgument;

        _imageInfo.SectorSize           = sectorSize;
        _imageInfo.Sectors              = (_imageSize + sectorSize - 1) / sectorSize;
        _imageInfo.ImageSize            = _imageSize;
        _imageInfo.MediaType            = MediaType.GENERIC_HDD;
        _imageInfo.MetadataMediaType    = MetadataMediaType.BlockMedia;
        _imageInfo.CreationTime         = imageFilter.CreationTime;
        _imageInfo.LastModificationTime = imageFilter.LastWriteTime;
        _imageInfo.Application          = ReadStringSegment(SEGMENT_CREATOR) ?? "AFFLIB";
        _imageInfo.ApplicationVersion   = ReadStringSegment(SEGMENT_AFFLIB_VERSION)?.Trim('"');
        _imageInfo.DriveManufacturer    = ReadStringSegment(SEGMENT_DEVICE_MANUFACTURER);
        _imageInfo.DriveModel           = ReadStringSegment(SEGMENT_DEVICE_MODEL);
        _imageInfo.DriveSerialNumber    = ReadStringSegment(SEGMENT_DEVICE_SERIAL);
        _imageInfo.DriveFirmwareRevision = ReadStringSegment(SEGMENT_DEVICE_FIRMWARE);

        // AFFLIB stores the acquisition date in local time
        if(DateTime.TryParseExact(ReadStringSegment(SEGMENT_ACQUISITION_DATE),
                                  ["yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd HH:mm:ss."],
                                  CultureInfo.InvariantCulture,
                                  DateTimeStyles.AssumeLocal,
                                  out DateTime acquisitionDate))
            _imageInfo.CreationTime = acquisitionDate;

        StringBuilder comments   = new();
        string        caseNumber = ReadStringSegment(SEGMENT_CASE_NUMBER);
        string        notes      = ReadStringSegment(SEGMENT_ACQUISITION_NOTES);

        if(caseNumber is not null) comments.AppendLine(string.Format(Localization.Forensic_case_number_0, caseNumber));

        if(notes is not null) comments.AppendLine(notes);

        if(comments.Length > 0) _imageInfo.Comments = comments.ToString().TrimEnd();

        ulong? cylinders       = ReadQuadSegment(SEGMENT_CYLINDERS);
        ulong? heads           = ReadQuadSegment(SEGMENT_HEADS);
        ulong? sectorsPerTrack = ReadQuadSegment(SEGMENT_SECTORS_PER_TRACK);

        if(cylinders is > 0 and <= uint.MaxValue && heads is > 0 and <= uint.MaxValue &&
           sectorsPerTrack is > 0 and <= uint.MaxValue)
        {
            _imageInfo.Cylinders       = (uint)cylinders;
            _imageInfo.Heads           = (uint)heads;
            _imageInfo.SectorsPerTrack = (uint)sectorsPerTrack;
        }

        AaruLogging.Debug(MODULE_NAME,
                          "Page size {0}, sector size {1}, image size {2}, {3} pages, AFM {4}",
                          _pageSize,
                          sectorSize,
                          _imageSize,
                          _pages.Count,
                          _isAfm);

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadSector(ulong sectorAddress, bool negative, out byte[] buffer, out SectorStatus sectorStatus)
    {
        sectorStatus = SectorStatus.NotDumped;

        ErrorNumber errno = ReadSectors(sectorAddress, negative, 1, out buffer, out SectorStatus[] statuses);

        if(errno == ErrorNumber.NoError) sectorStatus = statuses[0];

        return errno;
    }

    /// <inheritdoc />
    public ErrorNumber ReadSectors(ulong              sectorAddress, bool negative, uint length, out byte[] buffer,
                                   out SectorStatus[] sectorStatus)
    {
        buffer       = null;
        sectorStatus = null;

        if(negative) return ErrorNumber.NotSupported;

        if(sectorAddress >= _imageInfo.Sectors || length > _imageInfo.Sectors - sectorAddress)
            return ErrorNumber.OutOfRange;

        uint sectorSize = _imageInfo.SectorSize;
        buffer       = new byte[length * sectorSize];
        sectorStatus = new SectorStatus[length];

        if(_isAfm) return ReadRaw(sectorAddress, length, buffer, sectorStatus);

        for(uint i = 0; i < length; i++)
        {
            ulong position     = (sectorAddress + i) * sectorSize;
            ulong pageNumber   = position / _pageSize;
            int   offsetInPage = (int)(position % _pageSize);

            ErrorNumber errno = ReadPage(pageNumber, out byte[] page);

            if(errno != ErrorNumber.NoError) return errno;

            // Pages missing from the image were never acquired
            if(page is null)
            {
                sectorStatus[i] = SectorStatus.NotDumped;

                continue;
            }

            int available = Math.Min((int)sectorSize, page.Length - offsetInPage);

            if(available > 0) Array.Copy(page, offsetInPage, buffer, i * sectorSize, available);

            sectorStatus[i] = SectorStatus.Dumped;

            // AFFLIB fills sectors it could not read with the bad sector flag
            if(_badFlag is not null &&
               available == sectorSize &&
               buffer.AsSpan((int)(i * sectorSize), (int)sectorSize).SequenceEqual(_badFlag))
                sectorStatus[i] = SectorStatus.Errored;
        }

        return ErrorNumber.NoError;
    }

#endregion

    /// <summary>Opens the raw files holding the data described by an .afm file</summary>
    ErrorNumber OpenRawFiles(IFilter imageFilter)
    {
        string extension = ReadStringSegment(SEGMENT_RAW_EXTENSION) ?? DEFAULT_RAW_EXTENSION;
        string path = Path.Combine(imageFilter.ParentFolder, Path.GetFileNameWithoutExtension(imageFilter.Filename)) +
                      "." + extension;

        List<Stream> streams = [];

        while(path is not null && File.Exists(path))
        {
            IFilter rawFilter = PluginRegister.Singleton.GetFilter(path);

            if(rawFilter is null) break;

            streams.Add(rawFilter.GetDataForkStream());
            path = NextRawFileName(path);
        }

        if(streams.Count == 0)
        {
            AaruLogging.Error(Localization.Aff_Cannot_find_raw_data_file_0,
                              Path.GetFileNameWithoutExtension(imageFilter.Filename) + "." + extension);

            return ErrorNumber.NoSuchFile;
        }

        ulong pagesPerFile = ReadQuadSegment(SEGMENT_PAGES_PER_RAW_FILE) ?? 0;

        _rawStreams  = streams.ToArray();
        _rawPartSize = pagesPerFile > 0 ? (long)(pagesPerFile * _pageSize) : _rawStreams[0].Length;

        AaruLogging.Debug(MODULE_NAME, "{0} raw files of {1} bytes", _rawStreams.Length, _rawPartSize);

        return ErrorNumber.NoError;
    }

    /// <summary>Reads sectors from the raw files described by an .afm file</summary>
    ErrorNumber ReadRaw(ulong sectorAddress, uint length, byte[] buffer, SectorStatus[] sectorStatus)
    {
        long position = (long)(sectorAddress * _imageInfo.SectorSize);
        long end      = Math.Min(position + buffer.Length, (long)_imageSize);
        int  done     = 0;

        while(position < end)
        {
            int  part         = _rawPartSize > 0 ? (int)(position / _rawPartSize) : 0;
            long offsetInPart = _rawPartSize > 0 ? position % _rawPartSize : position;

            if(part >= _rawStreams.Length) break;

            Stream stream = _rawStreams[part];
            int    toRead = (int)Math.Min(end - position, Math.Min(_rawPartSize - offsetInPart, int.MaxValue));

            if(offsetInPart >= stream.Length) break;

            toRead = (int)Math.Min(toRead, stream.Length - offsetInPart);

            stream.Seek(offsetInPart, SeekOrigin.Begin);
            stream.EnsureRead(buffer, done, toRead);

            done     += toRead;
            position += toRead;
        }

        uint dumpedSectors = (uint)((done + _imageInfo.SectorSize - 1) / _imageInfo.SectorSize);

        for(uint i = 0; i < length; i++)
            sectorStatus[i] = i < dumpedSectors ? SectorStatus.Dumped : SectorStatus.NotDumped;

        return ErrorNumber.NoError;
    }
}