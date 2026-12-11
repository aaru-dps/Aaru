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
//     Reads Apridisk disk images.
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
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Helpers;
using Aaru.Logging;

namespace Aaru.Images;

public sealed partial class Apridisk
{
#region IWritableImage Members

    /// <inheritdoc />
    public ErrorNumber Open(IFilter imageFilter)
    {
        Stream stream = imageFilter.GetDataForkStream();
        stream.Seek(0, SeekOrigin.Begin);

        // Skip signature
        stream.Seek(_signature.Length, SeekOrigin.Begin);

        int totalCylinders = -1;
        int totalHeads     = -1;
        int maxSector      = -1;
        int recordSize     = Marshal.SizeOf<Record>();

        // Count cylinders
        while(stream.Position < stream.Length)
        {
            var recB = new byte[recordSize];
            stream.EnsureRead(recB, 0, recordSize);

            Record record = Marshal.SpanToStructureLittleEndian<Record>(recB);

            if(record.headerSize < recordSize) return ErrorNumber.InvalidArgument;

            switch(record.type)
            {
                // Deleted record, just skip it
                case RecordType.Deleted:
                    AaruLogging.Debug(MODULE_NAME, Localization.Found_deleted_record_at_0, stream.Position);

                    stream.Seek(record.headerSize - recordSize + record.dataSize, SeekOrigin.Current);

                    break;
                case RecordType.Comment:
                    AaruLogging.Debug(MODULE_NAME, Localization.Found_comment_record_at_0, stream.Position);

                    stream.Seek(record.headerSize - recordSize, SeekOrigin.Current);
                    var commentB = new byte[record.dataSize];
                    stream.EnsureRead(commentB, 0, commentB.Length);
                    _imageInfo.Comments = StringHandlers.CToString(commentB);
                    AaruLogging.Debug(MODULE_NAME, Localization.Comment_0, _imageInfo.Comments);

                    break;
                case RecordType.Creator:
                    AaruLogging.Debug(MODULE_NAME, Localization.Found_creator_record_at_0, stream.Position);

                    stream.Seek(record.headerSize - recordSize, SeekOrigin.Current);
                    var creatorB = new byte[record.dataSize];
                    stream.EnsureRead(creatorB, 0, creatorB.Length);
                    _imageInfo.Creator = StringHandlers.CToString(creatorB);
                    AaruLogging.Debug(MODULE_NAME, Localization.Creator_0, _imageInfo.Creator);

                    break;
                case RecordType.Sector:
                    if(record.compression != CompressType.Compressed && record.compression != CompressType.Uncompresed)
                        return ErrorNumber.NotSupported;

                    AaruLogging.Debug(MODULE_NAME,
                                      record.compression == CompressType.Compressed
                                          ? Localization
                                             .Found_compressed_sector_record_at_0_for_cylinder_1_head_2_sector_3
                                          : Localization
                                             .Found_uncompressed_sector_record_at_0_for_cylinder_1_head_2_sector_3,
                                      stream.Position,
                                      record.cylinder,
                                      record.head,
                                      record.sector);

                    if(record.cylinder > totalCylinders) totalCylinders = record.cylinder;

                    if(record.head > totalHeads) totalHeads = record.head;

                    if(record.sector > maxSector) maxSector = record.sector;

                    stream.Seek(record.headerSize - recordSize + record.dataSize, SeekOrigin.Current);

                    break;
                default:
                    return ErrorNumber.NotSupported;
            }
        }

        totalCylinders++;
        totalHeads++;

        if(totalCylinders <= 0 || totalHeads <= 0) return ErrorNumber.NotSupported;

        // Total sectors per track
        var spts = new uint[totalCylinders][];

        _imageInfo.Cylinders = (ushort)totalCylinders;
        _imageInfo.Heads     = (byte)totalHeads;

        AaruLogging.Debug(MODULE_NAME,
                          Localization.Found_0_cylinders_and_1_heads_with_a_maximum_sector_number_of_2,
                          totalCylinders,
                          totalHeads,
                          maxSector);

        for(var i = 0; i < totalCylinders; i++) spts[i] = new uint[totalHeads];

        _imageInfo.SectorSize = uint.MaxValue;

        ulong headerSizes = 0;

        // Sector records in the order they are in the file
        List<(Record record, byte[] data)> sectors = [];

        // Read sectors
        stream.Seek(_signature.Length, SeekOrigin.Begin);

        while(stream.Position < stream.Length)
        {
            var recB = new byte[recordSize];
            stream.EnsureRead(recB, 0, recordSize);

            Record record = Marshal.SpanToStructureLittleEndian<Record>(recB);

            if(record.headerSize < recordSize) return ErrorNumber.InvalidArgument;

            switch(record.type)
            {
                // Not sector record, just skip it
                case RecordType.Deleted:
                case RecordType.Comment:
                case RecordType.Creator:
                    stream.Seek(record.headerSize - recordSize + record.dataSize, SeekOrigin.Current);
                    headerSizes += record.headerSize + record.dataSize;

                    break;
                case RecordType.Sector:
                    stream.Seek(record.headerSize - recordSize, SeekOrigin.Current);

                    var data = new byte[record.dataSize];
                    stream.EnsureRead(data, 0, data.Length);

                    spts[record.cylinder][record.head]++;
                    uint realLength = record.dataSize;

                    if(record.compression == CompressType.Compressed) realLength = Decompress(data, out data);

                    if(realLength < _imageInfo.SectorSize) _imageInfo.SectorSize = realLength;

                    sectors.Add((record, data));
                    headerSizes += record.headerSize;

                    break;
            }
        }

        AaruLogging.Debug(MODULE_NAME, Localization.Found_a_minimum_of_0_bytes_per_sector, _imageInfo.SectorSize);

        // Count sectors per track
        uint spt = uint.MaxValue;

        for(ushort cyl = 0; cyl < _imageInfo.Cylinders; cyl++)
        {
            for(ushort head = 0; head < _imageInfo.Heads; head++)
                if(spts[cyl][head] < spt)
                    spt = spts[cyl][head];
        }

        _imageInfo.SectorsPerTrack = spt;

        AaruLogging.Debug(MODULE_NAME, Localization.Found_a_minimum_of_0_sectors_per_track, _imageInfo.SectorsPerTrack);

        BuildLayout(sectors);

        _imageInfo.MediaType = Geometry.GetMediaType(((ushort)_imageInfo.Cylinders, (byte)_imageInfo.Heads,
                                                      (ushort)_imageInfo.SectorsPerTrack, 512, MediaEncoding.MFM,
                                                      false));

        _imageInfo.ImageSize            = (ulong)stream.Length - headerSizes;
        _imageInfo.CreationTime         = imageFilter.CreationTime;
        _imageInfo.LastModificationTime = imageFilter.LastWriteTime;
        _imageInfo.MediaTitle           = Path.GetFileNameWithoutExtension(imageFilter.Filename);
        _imageInfo.Sectors              = _layout.UserSectors;
        _imageInfo.OverflowSectors      = (uint)_layout.OverflowSectors;
        _imageInfo.MetadataMediaType    = MetadataMediaType.BlockMedia;

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadSector(ulong sectorAddress, bool negative, out byte[] buffer, out SectorStatus sectorStatus) =>
        Layout.ReadSector(sectorAddress, negative, out buffer, out sectorStatus);

    /// <inheritdoc />
    public ErrorNumber ReadSectors(ulong              sectorAddress, bool negative, uint length, out byte[] buffer,
                                   out SectorStatus[] sectorStatus) =>
        Layout.ReadSectors(sectorAddress, negative, length, out buffer, out sectorStatus);

#endregion

    /// <summary>
    ///     Builds the layout of the disk from its sector records, in the order they are in the file, which is not known
    ///     to be the physical one. Sectors 1 to the sectors per track of every track have their usual addresses, any
    ///     other sector an overflow address, and a sector stored more than once is a twin.
    /// </summary>
    /// <param name="sectors">Sector records and their data</param>
    void BuildLayout(List<(Record record, byte[] data)> sectors)
    {
        byte sizeCode = 0;

        while(sizeCode < 7 && 128u << sizeCode < _imageInfo.SectorSize) sizeCode++;

        _layout = new FloppyLayout();

        _layout.SetMappings([
            new FloppyMapping
            {
                FirstLba        = 0,
                Region          = FloppyMappingRegion.User,
                FirstCylinder   = 0,
                LastCylinder    = (ushort)(_imageInfo.Cylinders - 1),
                FirstHead       = 0,
                LastHead        = (byte)(_imageInfo.Heads - 1),
                SectorsPerTrack = (ushort)_imageInfo.SectorsPerTrack,
                FirstSectorId   = 1,
                SectorSize      = _imageInfo.SectorSize,
                SizeCode        = sizeCode,
                Order           = FloppyTrackOrder.Interleaved
            }
        ]);

        for(ushort cylinder = 0; cylinder < _imageInfo.Cylinders; cylinder++)
        {
            for(byte head = 0; head < _imageInfo.Heads; head++)
            {
                _layout.AddTrack(new FloppyTrackInfo
                {
                    Head     = head,
                    Track    = cylinder,
                    Encoding = FloppyEncoding.Mfm,
                    Flags    = FloppyTrackFlags.LogicalOrder
                });
            }
        }

        foreach((Record record, byte[] data) in sectors)
        {
            byte idSizeCode = 0;

            while(idSizeCode < 7 && 128 << idSizeCode < data.Length) idSizeCode++;

            _layout.AddSector(record.head,
                              record.cylinder,
                              0,
                              new FloppySectorInfo
                              {
                                  IdCylinder = record.cylinder,
                                  IdHead     = record.head,
                                  IdSector   = record.sector,
                                  IdSizeCode = idSizeCode,
                                  Status     = SectorStatus.Dumped
                              },
                              data);
        }

        _layout.Complete();
    }

}