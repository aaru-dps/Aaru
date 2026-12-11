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
//     Reads Spectrum FDI disk images.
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
using System.Diagnostics.CodeAnalysis;
using System.IO;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Helpers;
using Aaru.Logging;

namespace Aaru.Images;

[SuppressMessage("ReSharper", "UnusedType.Global")]
public sealed partial class UkvFdi
{
#region IMediaImage Members

    /// <inheritdoc />
    public ErrorNumber Open(IFilter imageFilter)
    {
        Stream stream = imageFilter.GetDataForkStream();
        stream.Seek(0, SeekOrigin.Begin);

        if(stream.Length < Marshal.SizeOf<Header>()) return ErrorNumber.InvalidArgument;

        var hdrB = new byte[Marshal.SizeOf<Header>()];
        stream.EnsureRead(hdrB, 0, hdrB.Length);

        Header hdr = Marshal.ByteArrayToStructureLittleEndian<Header>(hdrB);

        AaruLogging.Debug(MODULE_NAME, "hdr.addInfoLen = {0}", hdr.addInfoLen);
        AaruLogging.Debug(MODULE_NAME, "hdr.cylinders = {0}",  hdr.cylinders);
        AaruLogging.Debug(MODULE_NAME, "hdr.dataOff = {0}",    hdr.dataOff);
        AaruLogging.Debug(MODULE_NAME, "hdr.descOff = {0}",    hdr.descOff);
        AaruLogging.Debug(MODULE_NAME, "hdr.flags = {0}",      hdr.flags);
        AaruLogging.Debug(MODULE_NAME, "hdr.heads = {0}",      hdr.heads);

        if(hdr.dataOff < hdr.descOff || hdr.dataOff > stream.Length) return ErrorNumber.InvalidArgument;

        // Sanity limit, no supported floppy has more
        if(hdr.cylinders > 256 || hdr.heads > 2) return ErrorNumber.InvalidArgument;

        stream.Seek(hdr.descOff, SeekOrigin.Begin);
        var description = new byte[hdr.dataOff - hdr.descOff];
        stream.EnsureRead(description, 0, description.Length);
        _imageInfo.Comments = StringHandlers.CToString(description);

        AaruLogging.Debug(MODULE_NAME, "hdr.description = \"{0}\"", _imageInfo.Comments);

        stream.Seek(0xE + hdr.addInfoLen, SeekOrigin.Begin);

        long spt     = long.MaxValue;
        int  lastCyl = -1;

        // Sectors of every track in the order they are stored, which is the order they were found in
        var tracks = new List<(ushort cylinder, ushort head, (byte c, byte h, byte r, byte n, SectorFlags f, uint off)[]
            sectors)>();

        _imageInfo.Heads = hdr.heads;

        // Read track descriptors
        for(ushort cyl = 0; cyl < hdr.cylinders; cyl++)
        {
            for(ushort head = 0; head < hdr.heads; head++)
            {
                var sctB = new byte[4];
                stream.EnsureRead(sctB, 0, 4);
                stream.Seek(2, SeekOrigin.Current);
                var sectors = (byte)stream.ReadByte();
                var trkOff  = BitConverter.ToUInt32(sctB, 0);

                AaruLogging.Debug(MODULE_NAME, "trkhdr.c = {0}",       cyl);
                AaruLogging.Debug(MODULE_NAME, "trkhdr.h = {0}",       head);
                AaruLogging.Debug(MODULE_NAME, "trkhdr.sectors = {0}", sectors);
                AaruLogging.Debug(MODULE_NAME, "trkhdr.off = {0}",     trkOff);

                var trackSectors = new (byte c, byte h, byte r, byte n, SectorFlags f, uint off)[sectors];

                if(sectors < spt && sectors > 0) spt = sectors;

                if(sectors > 0) lastCyl = cyl;

                for(ushort sec = 0; sec < sectors; sec++)
                {
                    var c    = (byte)stream.ReadByte();
                    var h    = (byte)stream.ReadByte();
                    var r    = (byte)stream.ReadByte();
                    var n    = (byte)stream.ReadByte();
                    var f    = (SectorFlags)stream.ReadByte();
                    var offB = new byte[2];
                    stream.EnsureRead(offB, 0, 2);
                    var secOff = BitConverter.ToUInt16(offB, 0);

                    AaruLogging.Debug(MODULE_NAME, "sechdr.c = {0}",       c);
                    AaruLogging.Debug(MODULE_NAME, "sechdr.h = {0}",       h);
                    AaruLogging.Debug(MODULE_NAME, "sechdr.r = {0}",       r);
                    AaruLogging.Debug(MODULE_NAME, "sechdr.n = {0} ({1})", n, 128 << n);
                    AaruLogging.Debug(MODULE_NAME, "sechdr.f = {0}",       f);

                    AaruLogging.Debug(MODULE_NAME, "sechdr.off = {0} ({1})", secOff, secOff + trkOff + hdr.dataOff);

                    trackSectors[sec] = (c, h, r, n, f, secOff + trkOff + hdr.dataOff);

                    if(n <= 7 && 128 << n > _imageInfo.SectorSize) _imageInfo.SectorSize = (uint)(128 << n);
                }

                tracks.Add((cyl, head, trackSectors));
            }
        }

        // Cylinders after the last one with sectors are not part of the disk
        _imageInfo.Cylinders       = (uint)(lastCyl + 1);
        _imageInfo.SectorsPerTrack = spt == long.MaxValue ? 0 : (uint)spt;

        BuildLayout(stream, tracks);

        // TODO: What about double sided, half track pitch compact floppies?
        _imageInfo.MediaType            = MediaType.CompactFloppy;
        _imageInfo.ImageSize            = (ulong)stream.Length - hdr.dataOff;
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
        _layout.ReadSector(sectorAddress, negative, out buffer, out sectorStatus);

    /// <inheritdoc />
    public ErrorNumber ReadSectors(ulong              sectorAddress, bool negative, uint length, out byte[] buffer,
                                   out SectorStatus[] sectorStatus) =>
        _layout.ReadSectors(sectorAddress, negative, length, out buffer, out sectorStatus);

#endregion

    /// <summary>
    ///     Builds the layout of the disk: every track with its sectors in the order they are stored, with their IDs, their
    ///     deleted marks and their CRC errors. Sectors 1 to the sectors per track have their usual addresses, any other
    ///     sector an overflow address, and a repeated sector ID is a twin.
    /// </summary>
    /// <param name="stream">Image</param>
    /// <param name="tracks">Tracks and their sector descriptors</param>
    void BuildLayout(Stream stream,
                     List<(ushort cylinder, ushort head, (byte c, byte h, byte r, byte n, SectorFlags f, uint off)[]
                         sectors)> tracks)
    {
        _layout = new FloppyLayout();

        if(_imageInfo.SectorsPerTrack > 0)
        {
            byte sizeCode = 0;

            while(sizeCode < 7 && 128u << sizeCode < _imageInfo.SectorSize) sizeCode++;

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
        }

        foreach((ushort cylinder, ushort head, (byte c, byte h, byte r, byte n, SectorFlags f, uint off)[] sectors) in
                tracks)
        {
            _layout.AddTrack(new FloppyTrackInfo
            {
                Head     = head,
                Track    = cylinder,
                Encoding = FloppyEncoding.Mfm
            });

            foreach((byte c, byte h, byte r, byte n, SectorFlags f, uint off) in sectors)
            {
                FloppySectorFlags flags = FloppySectorFlags.None;

                if(f.HasFlag(SectorFlags.Deleted)) flags |= FloppySectorFlags.DeletedMark;

                // A bit for each sector size tells if the data matched its CRC read as that size
                bool crcOk = n <= 5 && ((byte)f & 1 << n) != 0;

                if(!crcOk) flags |= FloppySectorFlags.DataCrcError;

                byte[] data = null;

                if(n <= 7 && off + (128 << n) <= stream.Length)
                {
                    data = new byte[128 << n];
                    stream.Seek(off, SeekOrigin.Begin);
                    stream.EnsureRead(data, 0, data.Length);
                }

                _layout.AddSector(head,
                                  cylinder,
                                  0,
                                  new FloppySectorInfo
                                  {
                                      IdCylinder = c,
                                      IdHead     = h,
                                      IdSector   = r,
                                      IdSizeCode = n,
                                      Flags      = flags,
                                      Status     = crcOk ? SectorStatus.Dumped : SectorStatus.Errored
                                  },
                                  data);
            }
        }

        _layout.Complete();
    }

}