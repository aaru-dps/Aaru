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
//     Reads Sydex TeleDisk disk images.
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
using System.Text;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Compression;
using Aaru.Helpers;
using Aaru.Logging;

namespace Aaru.Images;

public sealed partial class TeleDisk
{
#region IMediaImage Members

    /// <inheritdoc />
    public ErrorNumber Open(IFilter imageFilter)
    {
        _header = new Header();
        var headerBytes = new byte[12];
        _inStream = imageFilter.GetDataForkStream();
        var stream = new MemoryStream();
        _inStream.Seek(0, SeekOrigin.Begin);

        _inStream.EnsureRead(headerBytes, 0, 12);
        stream.Write(headerBytes, 0, 12);

        _header.Signature = BitConverter.ToUInt16(headerBytes, 0);

        if(_header.Signature != TD_MAGIC && _header.Signature != TD_ADV_COMP_MAGIC) return ErrorNumber.InvalidArgument;

        _header.Sequence      = headerBytes[2];
        _header.DiskSet       = headerBytes[3];
        _header.Version       = headerBytes[4];
        _header.DataRate      = headerBytes[5];
        _header.DriveType     = headerBytes[6];
        _header.Stepping      = headerBytes[7];
        _header.DosAllocation = headerBytes[8];
        _header.Sides         = headerBytes[9];
        _header.Crc           = BitConverter.ToUInt16(headerBytes, 10);

        _imageInfo.MediaTitle  = Path.GetFileNameWithoutExtension(imageFilter.Filename);
        // The version is in decimal digits: 11 is 1.1, 21 is 2.1
        _imageInfo.Version     = $"{_header.Version / 10}.{_header.Version % 10}";
        _imageInfo.Application = _imageInfo.Version;

        var headerBytesForCrc = new byte[10];
        Array.Copy(headerBytes, headerBytesForCrc, 10);
        ushort calculatedHeaderCrc = TeleDiskCrc(0x0000, headerBytesForCrc);

        AaruLogging.Debug(MODULE_NAME, "header.signature = 0x{0:X4}",     _header.Signature);
        AaruLogging.Debug(MODULE_NAME, "header.sequence = 0x{0:X2}",      _header.Sequence);
        AaruLogging.Debug(MODULE_NAME, "header.diskSet = 0x{0:X2}",       _header.DiskSet);
        AaruLogging.Debug(MODULE_NAME, "header.version = 0x{0:X2}",       _header.Version);
        AaruLogging.Debug(MODULE_NAME, "header.dataRate = 0x{0:X2}",      _header.DataRate);
        AaruLogging.Debug(MODULE_NAME, "header.driveType = 0x{0:X2}",     _header.DriveType);
        AaruLogging.Debug(MODULE_NAME, "header.stepping = 0x{0:X2}",      _header.Stepping);
        AaruLogging.Debug(MODULE_NAME, "header.dosAllocation = 0x{0:X2}", _header.DosAllocation);
        AaruLogging.Debug(MODULE_NAME, "header.sides = 0x{0:X2}",         _header.Sides);
        AaruLogging.Debug(MODULE_NAME, "header.crc = 0x{0:X4}",           _header.Crc);

        AaruLogging.Debug(MODULE_NAME, Localization.calculated_header_crc_equals_0_X4, calculatedHeaderCrc);

        // We need more checks as the magic is too simply.
        // This may deny legal images

        // That would be much of a coincidence
        if(_header.Crc != calculatedHeaderCrc)
        {
            _aDiskCrcHasFailed = true;

            AaruLogging.Debug(MODULE_NAME, Localization.Calculated_CRC_does_not_coincide_with_stored_one);
        }

        if(_header.Sequence != 0x00) return ErrorNumber.InvalidArgument;

        // Bit 7 of the data rate marks a single density (FM) disk
        if((_header.DataRate & 0x7F) != DATA_RATE_250_KBPS &&
           (_header.DataRate & 0x7F) != DATA_RATE_300_KBPS &&
           (_header.DataRate & 0x7F) != DATA_RATE_500_KBPS)
            return ErrorNumber.NotSupported;

        if(_header.DriveType != DRIVE_TYPE_35_DD          &&
           _header.DriveType != DRIVE_TYPE_35_ED          &&
           _header.DriveType != DRIVE_TYPE_35_HD          &&
           _header.DriveType != DRIVE_TYPE_525_DD         &&
           _header.DriveType != DRIVE_TYPE_525_HD         &&
           _header.DriveType != DRIVE_TYPE_525_HD_DD_DISK &&
           _header.DriveType != DRIVE_TYPE_8_INCH)
            return ErrorNumber.NotSupported;

        // TeleDisk 1.x compressed with LZW, 2.x with LZHUF
        if(_header.Signature == TD_ADV_COMP_MAGIC && _header.Version < 20)
        {
            var compressed = new byte[_inStream.Length - 12];
            _inStream.Seek(12, SeekOrigin.Begin);
            _inStream.EnsureRead(compressed, 0, compressed.Length);

            byte[] decompressed = TeleDiskLzw.Decompress(compressed);

            if(decompressed is null) return ErrorNumber.InvalidArgument;

            stream.Seek(0, SeekOrigin.Begin);
            stream.Write(headerBytes, 0, 12);
            stream.Write(decompressed, 0, decompressed.Length);
        }
        else if(_header.Signature == TD_ADV_COMP_MAGIC)
        {
            int rd;
            _inStream.Seek(12, SeekOrigin.Begin);
            stream.Seek(12, SeekOrigin.Begin);
            var lzh = new TeleDiskLzh(_inStream);

            do
            {
                rd = lzh.Decode(out byte[] obuf, BUFSZ);

                if(rd > 0) stream.Write(obuf, 0, rd);
            } while(rd == BUFSZ);
        }
        else
        {
            // Not using Stream.CopyTo() because it's failing with LZIP
            var copybuf = new byte[_inStream.Length];
            _inStream.Seek(0, SeekOrigin.Begin);
            _inStream.EnsureRead(copybuf, 0, copybuf.Length);
            stream.Seek(0, SeekOrigin.Begin);
            stream.Write(copybuf, 0, copybuf.Length);
        }

        stream.Seek(12, SeekOrigin.Begin);

        _imageInfo.CreationTime = DateTime.MinValue;

        if((_header.Stepping & COMMENT_BLOCK_PRESENT) == COMMENT_BLOCK_PRESENT)
        {
            _commentHeader = new CommentBlockHeader();

            var commentHeaderBytes = new byte[10];

            stream.EnsureRead(commentHeaderBytes, 0, 10);
            _commentHeader.Crc    = BitConverter.ToUInt16(commentHeaderBytes, 0);
            _commentHeader.Length = BitConverter.ToUInt16(commentHeaderBytes, 2);
            _commentHeader.Year   = commentHeaderBytes[4];
            _commentHeader.Month  = commentHeaderBytes[5];
            _commentHeader.Day    = commentHeaderBytes[6];
            _commentHeader.Hour   = commentHeaderBytes[7];
            _commentHeader.Minute = commentHeaderBytes[8];
            _commentHeader.Second = commentHeaderBytes[9];

            _commentBlock = new byte[_commentHeader.Length];
            stream.EnsureRead(_commentBlock, 0, _commentHeader.Length);

            var commentBlockForCrc = new byte[_commentHeader.Length + 8];
            Array.Copy(commentHeaderBytes, 2, commentBlockForCrc, 0, 8);
            Array.Copy(_commentBlock,      0, commentBlockForCrc, 8, _commentHeader.Length);

            ushort cmtcrc = TeleDiskCrc(0, commentBlockForCrc);

            AaruLogging.Debug(MODULE_NAME, Localization.Comment_header);
            AaruLogging.Debug(MODULE_NAME, "\tcommentheader.crc = 0x{0:X4}",               _commentHeader.Crc);
            AaruLogging.Debug(MODULE_NAME, "\t" + Localization.Calculated_CRC_equals_0_X4, cmtcrc);

            AaruLogging.Debug(MODULE_NAME, "\tcommentheader.length = {0} bytes", _commentHeader.Length);

            AaruLogging.Debug(MODULE_NAME, "\tcommentheader.year = {0}",   _commentHeader.Year);
            AaruLogging.Debug(MODULE_NAME, "\tcommentheader.month = {0}",  _commentHeader.Month);
            AaruLogging.Debug(MODULE_NAME, "\tcommentheader.day = {0}",    _commentHeader.Day);
            AaruLogging.Debug(MODULE_NAME, "\tcommentheader.hour = {0}",   _commentHeader.Hour);
            AaruLogging.Debug(MODULE_NAME, "\tcommentheader.minute = {0}", _commentHeader.Minute);
            AaruLogging.Debug(MODULE_NAME, "\tcommentheader.second = {0}", _commentHeader.Second);

            _aDiskCrcHasFailed |= cmtcrc != _commentHeader.Crc;

            for(var i = 0; i < _commentBlock.Length; i++)

                // Replace NULLs, used by TeleDisk as newline markers, with UNIX newline marker
                if(_commentBlock[i] == 0x00)
                    _commentBlock[i] = 0x0A;

            _imageInfo.Comments = Encoding.ASCII.GetString(_commentBlock);

            AaruLogging.Debug(MODULE_NAME, Localization.Comment);
#pragma warning disable PH2069 // Text may contain braces, so it must not be the format string
            AaruLogging.Debug(MODULE_NAME, "{0}", _imageInfo.Comments);
#pragma warning restore PH2069

            _imageInfo.CreationTime = new DateTime(_commentHeader.Year  + 1900,
                                                   _commentHeader.Month + 1,
                                                   _commentHeader.Day,
                                                   _commentHeader.Hour,
                                                   _commentHeader.Minute,
                                                   _commentHeader.Second,
                                                   DateTimeKind.Unspecified);
        }

        if(_imageInfo.CreationTime == DateTime.MinValue) _imageInfo.CreationTime = imageFilter.CreationTime;

        _imageInfo.LastModificationTime = imageFilter.LastWriteTime;

        AaruLogging.Debug(MODULE_NAME, Localization.Image_created_on_0, _imageInfo.CreationTime);

        AaruLogging.Debug(MODULE_NAME, Localization.Image_modified_on_0, _imageInfo.LastModificationTime);

        AaruLogging.Debug(MODULE_NAME, Localization.Parsing_image);

        _imageInfo.ImageSize = 0;

        // Bit 7 of the data rate says the image has single density (FM) tracks; bit 7 of each track's head says
        // which ones they are
        bool diskFm = (_header.DataRate & 0x80) != 0;

        ushort rate = (_header.DataRate & 0x7F) switch
                      {
                          DATA_RATE_250_KBPS => 250,
                          DATA_RATE_300_KBPS => 300,
                          _                  => 500
                      };

        _layout       = new FloppyLayout();
        _corruptSlots = [];

        // Bytes of every sector ID of every track, once, the way the size of a disk is guessed when its geometry is not
        // a known one
        var  storedIds   = new HashSet<(byte cylinder, byte head, byte sector)>();
        uint storedBytes = 0;

        // Tracks, and their sectors, in the order the controller found them
        while(true)
        {
            var teleDiskTrack = new TrackHeader();
            var tdTrackForCrc = new byte[3];

            teleDiskTrack.Sectors  = (byte)stream.ReadByte();
            teleDiskTrack.Cylinder = (byte)stream.ReadByte();
            teleDiskTrack.Head     = (byte)stream.ReadByte();
            teleDiskTrack.Crc      = (byte)stream.ReadByte();

            tdTrackForCrc[0] = teleDiskTrack.Sectors;
            tdTrackForCrc[1] = teleDiskTrack.Cylinder;
            tdTrackForCrc[2] = teleDiskTrack.Head;

            var tdTrackCalculatedCrc = (byte)(TeleDiskCrc(0, tdTrackForCrc) & 0xFF);

            AaruLogging.Debug(MODULE_NAME, Localization.Track_follows);
            AaruLogging.Debug(MODULE_NAME, "\t" + Localization.Track_cylinder_0, teleDiskTrack.Cylinder);
            AaruLogging.Debug(MODULE_NAME, "\t" + Localization.Track_head_0,     teleDiskTrack.Head);

            AaruLogging.Debug(MODULE_NAME, "\t" + Localization.Sectors_in_track_0, teleDiskTrack.Sectors);

            AaruLogging.Debug(MODULE_NAME,
                              "\t" + Localization.Track_header_CRC_0_X2_calculated_1_X2,
                              teleDiskTrack.Crc,
                              tdTrackCalculatedCrc);

            _aDiskCrcHasFailed |= tdTrackCalculatedCrc != teleDiskTrack.Crc;

            // End of disk image
            if(teleDiskTrack.Sectors == 0xFF)
            {
                AaruLogging.Debug(MODULE_NAME, Localization.End_of_disk_image_arrived);

                break;
            }

            // Bit 7 of the head marks a single density (FM) track
            bool fm   = diskFm && (teleDiskTrack.Head & 0x80) != 0;
            var  head = (byte)(teleDiskTrack.Head & 0x7F);

            _layout.AddTrack(new FloppyTrackInfo
            {
                Head         = head,
                Track        = teleDiskTrack.Cylinder,
                Encoding     = fm ? FloppyEncoding.Fm : FloppyEncoding.Mfm,
                Flags        = FloppyTrackFlags.Complete,
                DataRateKbps = (ushort)(fm ? rate / 2 : rate),
                Rpm          = Rpm(rate)
            });

            for(byte processedSectors = 0; processedSectors < teleDiskTrack.Sectors; processedSectors++)
            {
                var    teleDiskSector = new SectorHeader();
                var    teleDiskData   = new DataHeader();
                var    dataSizeBytes  = new byte[2];
                byte[] decodedData    = null;

                teleDiskSector.Cylinder     = (byte)stream.ReadByte();
                teleDiskSector.Head         = (byte)stream.ReadByte();
                teleDiskSector.SectorNumber = (byte)stream.ReadByte();
                teleDiskSector.SectorSize   = (byte)stream.ReadByte();
                teleDiskSector.Flags        = (byte)stream.ReadByte();
                teleDiskSector.Crc          = (byte)stream.ReadByte();

                AaruLogging.Debug(MODULE_NAME, "\t" + Localization.Sector_follows);

                AaruLogging.Debug(MODULE_NAME, "\t\t" + Localization.AddressMark_cylinder_0, teleDiskSector.Cylinder);

                AaruLogging.Debug(MODULE_NAME, "\t\t" + Localization.AddressMark_head_0, teleDiskSector.Head);

                AaruLogging.Debug(MODULE_NAME,
                                  "\t\t" + Localization.AddressMark_sector_number_0,
                                  teleDiskSector.SectorNumber);

                AaruLogging.Debug(MODULE_NAME, "\t\t" + Localization.Sector_size_0, teleDiskSector.SectorSize);

                AaruLogging.Debug(MODULE_NAME, "\t\t" + Localization.Sector_flags_0_X2, teleDiskSector.Flags);

                AaruLogging.Debug(MODULE_NAME, "\t\t" + Localization.Sector_CRC_plus_headers_0_X2, teleDiskSector.Crc);

                var info = new FloppySectorInfo
                {
                    IdCylinder = teleDiskSector.Cylinder,
                    IdHead     = teleDiskSector.Head,
                    IdSector   = teleDiskSector.SectorNumber,
                    IdSizeCode = teleDiskSector.SectorSize,
                    Status     = SectorStatus.Dumped
                };

                if((teleDiskSector.Flags & FLAGS_SECTOR_DELETED) != 0) info.Flags |= FloppySectorFlags.DeletedMark;

                if((teleDiskSector.Flags & FLAGS_SECTOR_NO_ID) != 0) info.Flags |= FloppySectorFlags.NoIdField;

                if(teleDiskSector.Cylinder != teleDiskTrack.Cylinder || teleDiskSector.Head != head)
                    info.Flags |= FloppySectorFlags.IdMismatch;

                if((teleDiskSector.Flags & FLAGS_SECTOR_DATALESS) != 0)
                {
                    // An ID with no data field
                    info.Flags  |= FloppySectorFlags.NoDataField;
                    info.Status =  SectorStatus.NotDumped;
                }
                else if((teleDiskSector.Flags & FLAGS_SECTOR_SKIPPED) != 0)

                    // A sector of the disk the DOS allocation left out of the image
                    info.Status = SectorStatus.NotDumped;
                else
                {
                    stream.EnsureRead(dataSizeBytes, 0, 2);
                    teleDiskData.DataSize = BitConverter.ToUInt16(dataSizeBytes, 0);
                    teleDiskData.DataSize--; // Sydex decided to including dataEncoding byte as part of it
                    _imageInfo.ImageSize      += teleDiskData.DataSize;
                    teleDiskData.DataEncoding =  (byte)stream.ReadByte();
                    var data = new byte[teleDiskData.DataSize];
                    stream.EnsureRead(data, 0, teleDiskData.DataSize);

                    AaruLogging.Debug(MODULE_NAME, "\t\t" + Localization.Data_size_in_image_0, teleDiskData.DataSize);

                    AaruLogging.Debug(MODULE_NAME, "\t\t" + Localization.Data_encoding_0_X2, teleDiskData.DataEncoding);

                    ErrorNumber errno = DecodeTeleDiskData(teleDiskSector.SectorSize,
                                                           teleDiskData.DataEncoding,
                                                           data,
                                                           out decodedData);

                    if(errno != ErrorNumber.NoError) return errno;

                    if((teleDiskSector.Flags & FLAGS_SECTOR_NO_ID) == 0 &&
                       storedIds.Add((teleDiskTrack.Cylinder, head, teleDiskSector.SectorNumber)))
                        storedBytes += (uint)decodedData.Length;

                    if((teleDiskSector.Flags & FLAGS_SECTOR_CRC_ERROR) != 0)
                    {
                        info.Flags  |= FloppySectorFlags.DataCrcError;
                        info.Status =  SectorStatus.Errored;
                    }

                    // The CRC of the stored data: a mismatch is a damaged image, not a property of the disk
                    var tdSectorCalculatedCrc = (byte)(TeleDiskCrc(0, decodedData) & 0xFF);

                    if(tdSectorCalculatedCrc != teleDiskSector.Crc)
                    {
                        AaruLogging.Debug(MODULE_NAME,
                                          Localization.Sector_0_3_4_calculated_CRC_1_X2_differs_from_stored_CRC_2_X2,
                                          teleDiskTrack.Cylinder,
                                          tdSectorCalculatedCrc,
                                          teleDiskSector.Crc,
                                          teleDiskTrack.Cylinder,
                                          teleDiskSector.SectorNumber);

                        _corruptSlots.Add((head, teleDiskTrack.Cylinder, processedSectors));
                    }
                }

                _layout.AddSector(head, teleDiskTrack.Cylinder, 0, info, decodedData);
            }
        }

        // Mappings are inferred from the tracks: standard disks keep their sectors where they were
        _layout.Complete();

        (ushort cylinders, byte heads, ushort sectorsPerTrack) = _layout.Geometry;

        _imageInfo.Sectors         = _layout.UserSectors;
        _imageInfo.OverflowSectors = (uint)_layout.OverflowSectors;
        _imageInfo.SectorSize      = _layout.SectorSize;
        _imageInfo.Cylinders       = cylinders;
        _imageInfo.Heads           = heads;
        _imageInfo.SectorsPerTrack = sectorsPerTrack;
        _totalDiskSize             = (uint)(_layout.UserSectors * _layout.SectorSize);

        // The drive type tells apart disks of the same size: that of their user sectors, or, for disks whose
        // geometry is not a known one as XDF, that of all their sectors
        _imageInfo.MediaType = DecodeTeleDiskDiskType();

        if(_imageInfo.MediaType == MediaType.Unknown)
        {
            _totalDiskSize       = storedBytes;
            _imageInfo.MediaType = DecodeTeleDiskDiskType();
        }


        _imageInfo.MetadataMediaType = MetadataMediaType.BlockMedia;

        AaruLogging.Verbose(Localization.TeleDisk_image_contains_a_disk_of_type_0, _imageInfo.MediaType);

        if(!string.IsNullOrEmpty(_imageInfo.Comments))
            AaruLogging.Verbose(Localization.TeleDisk_comments_0, _imageInfo.Comments);

        _inStream.Dispose();
        stream.Dispose();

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
    public ErrorNumber ReadSectorLong(ulong            sectorAddress, bool negative, out byte[] buffer,
                                      out SectorStatus sectorStatus) =>
        _layout.ReadSectorLong(sectorAddress, negative, out buffer, out sectorStatus);

    /// <inheritdoc />
    public ErrorNumber ReadSectorsLong(ulong              sectorAddress, bool negative, uint length, out byte[] buffer,
                                       out SectorStatus[] sectorStatus) =>
        _layout.ReadSectorsLong(sectorAddress, negative, length, out buffer, out sectorStatus);

    /// <inheritdoc />
    public ErrorNumber ReadMediaTag(MediaTagType tag, out byte[] buffer)
    {
        buffer = null;

        return ErrorNumber.NotSupported;
    }

#endregion
}