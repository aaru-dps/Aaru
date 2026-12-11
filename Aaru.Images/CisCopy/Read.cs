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
//     Reads CisCopy disk images.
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
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.Compression;
using Aaru.Helpers;
using Aaru.Logging;

namespace Aaru.Images;

public sealed partial class CisCopy
{
#region IWritableImage Members

    /// <inheritdoc />
    public ErrorNumber Open(IFilter imageFilter)
    {
        Stream stream = imageFilter.GetDataForkStream();
        stream.Seek(0, SeekOrigin.Begin);

        var  type = (DiskType)stream.ReadByte();
        byte tracks;

        switch(type)
        {
            case DiskType.MD1DD8:
            case DiskType.MD1DD:
            case DiskType.MD2DD8:
            case DiskType.MD2DD:
                tracks = 80;

                break;
            case DiskType.MF2DD:
            case DiskType.MD2HD:
            case DiskType.MF2HD:
                tracks = 160;

                break;
            default:
                AaruLogging.Error(string.Format(Localization.Incorrect_disk_type_0, (byte)type));

                return ErrorNumber.InvalidArgument;
        }

        var trackBytes = new byte[tracks];
        stream.EnsureRead(trackBytes, 0, tracks);

        var cmpr = (Compression)stream.ReadByte();

        if(cmpr != Compression.None && cmpr != Compression.Normal && cmpr != Compression.High)
        {
            AaruLogging.Error(string.Format(Localization.Unknown_CisCopy_compression_0, (byte)cmpr));

            return ErrorNumber.InvalidArgument;
        }

        // Compressed images have the compressed size of each track, 0 for omitted ones
        ushort[] compressedSizes = null;

        if(cmpr != Compression.None)
        {
            byte[] sizesBytes = new byte[tracks * 2];
            stream.EnsureRead(sizesBytes, 0, sizesBytes.Length);
            compressedSizes = new ushort[tracks];

            for(int i = 0; i < tracks; i++) compressedSizes[i] = BitConverter.ToUInt16(sizesBytes, i * 2);
        }

        int trackSize = type switch
                        {
                            DiskType.MD1DD8 or DiskType.MD2DD8                 => 8  * 512,
                            DiskType.MD1DD or DiskType.MD2DD or DiskType.MF2DD => 9  * 512,
                            DiskType.MD2HD                                     => 15 * 512,
                            DiskType.MF2HD                                     => 18 * 512,
                            _                                                  => throw new ArgumentOutOfRangeException(nameof(type))
                        };

        var headStep = 1;

        if(type is DiskType.MD1DD or DiskType.MD1DD8) headStep = 2;

        var decodedImage = new MemoryStream();
        _trackImaged = [];

        for(var i = 0; i < tracks; i += headStep)
        {
            var track = new byte[trackSize];

            _trackImaged.Add((TrackType)trackBytes[i] == TrackType.Copied);

            if((TrackType)trackBytes[i] != TrackType.Copied)
                ArrayHelpers.ArrayFill(track, (byte)0xF6);
            else if(compressedSizes is null)
                stream.EnsureRead(track, 0, trackSize);
            else
            {
                ErrorNumber errno = DecompressTrack(stream, compressedSizes[i], cmpr, track);

                if(errno != ErrorNumber.NoError)
                {
                    AaruLogging.Error(string.Format(Localization.CisCopy_track_0_could_not_be_decompressed, i));

                    return errno;
                }
            }

            decodedImage.Write(track, 0, trackSize);
        }

        _imageInfo.Application          = "CisCopy";
        _imageInfo.CreationTime         = imageFilter.CreationTime;
        _imageInfo.LastModificationTime = imageFilter.LastWriteTime;
        _imageInfo.MediaTitle           = imageFilter.Filename;
        _imageInfo.ImageSize = (ulong)(stream.Length - 2 - trackBytes.Length - (compressedSizes?.Length ?? 0) * 2);
        _imageInfo.SectorSize           = 512;

        switch(type)
        {
            case DiskType.MD1DD8:
                _imageInfo.MediaType       = MediaType.DOS_525_SS_DD_8;
                _imageInfo.Sectors         = 40 * 1 * 8;
                _imageInfo.Heads           = 1;
                _imageInfo.Cylinders       = 40;
                _imageInfo.SectorsPerTrack = 8;

                break;
            case DiskType.MD2DD8:
                _imageInfo.MediaType       = MediaType.DOS_525_DS_DD_8;
                _imageInfo.Sectors         = 40 * 2 * 8;
                _imageInfo.Heads           = 2;
                _imageInfo.Cylinders       = 40;
                _imageInfo.SectorsPerTrack = 8;

                break;
            case DiskType.MD1DD:
                _imageInfo.MediaType       = MediaType.DOS_525_SS_DD_9;
                _imageInfo.Sectors         = 40 * 1 * 9;
                _imageInfo.Heads           = 1;
                _imageInfo.Cylinders       = 40;
                _imageInfo.SectorsPerTrack = 9;

                break;
            case DiskType.MD2DD:
                _imageInfo.MediaType       = MediaType.DOS_525_DS_DD_9;
                _imageInfo.Sectors         = 40 * 2 * 9;
                _imageInfo.Heads           = 2;
                _imageInfo.Cylinders       = 40;
                _imageInfo.SectorsPerTrack = 9;

                break;
            case DiskType.MF2DD:
                _imageInfo.MediaType       = MediaType.DOS_35_DS_DD_9;
                _imageInfo.Sectors         = 80 * 2 * 9;
                _imageInfo.Heads           = 2;
                _imageInfo.Cylinders       = 80;
                _imageInfo.SectorsPerTrack = 9;

                break;
            case DiskType.MD2HD:
                _imageInfo.MediaType       = MediaType.DOS_525_HD;
                _imageInfo.Sectors         = 80 * 2 * 15;
                _imageInfo.Heads           = 2;
                _imageInfo.Cylinders       = 80;
                _imageInfo.SectorsPerTrack = 15;

                break;
            case DiskType.MF2HD:
                _imageInfo.MediaType       = MediaType.DOS_35_HD;
                _imageInfo.Sectors         = 80 * 2 * 18;
                _imageInfo.Heads           = 2;
                _imageInfo.Cylinders       = 80;
                _imageInfo.SectorsPerTrack = 18;

                break;
        }

        _imageInfo.MetadataMediaType = MetadataMediaType.BlockMedia;
        _decodedDisk                 = decodedImage.ToArray();

        decodedImage.Close();

        // Tracks the image omits were not imaged
        _layout = new FloppyLayout();

        _layout.AddLinearImage((ushort)_imageInfo.Cylinders,
                               (byte)_imageInfo.Heads,
                               (ushort)_imageInfo.SectorsPerTrack,
                               1,
                               _imageInfo.SectorSize,
                               FloppyEncoding.Mfm,
                               0,
                               ReadLinearSector);

        _layout.Complete();

        AaruLogging.Verbose(Localization.CisCopy_image_contains_a_disk_of_type_0, _imageInfo.MediaType);

        return ErrorNumber.NoError;
    }

    /// <summary>Decompresses one track</summary>
    /// <param name="stream">Image stream, positioned at the compressed track</param>
    /// <param name="compressedSize">Size of the compressed track</param>
    /// <param name="cmpr">Compression algorithm</param>
    /// <param name="track">Buffer for the decompressed track</param>
    /// <returns>Error number</returns>
    static ErrorNumber DecompressTrack(Stream stream, ushort compressedSize, Compression cmpr, byte[] track)
    {
        if(compressedSize == 0 || stream.Position + compressedSize > stream.Length) return ErrorNumber.InvalidArgument;

        byte[] compressed = new byte[compressedSize];
        stream.EnsureRead(compressed, 0, compressedSize);

        if(cmpr == Compression.Normal)
        {
            int decoded = CisCopyLzw.DecodeBuffer(compressed, compressedSize, track);

            return decoded == track.Length ? ErrorNumber.NoError : ErrorNumber.InvalidArgument;
        }

        // High compression is Okumura's LZHUF, the same as LHA -lh1-
        try
        {
            using LhaStream lzh = new LhaStream(new MemoryStream(compressed), track.Length, 1);

            return lzh.Read(track, 0, track.Length) == track.Length ? ErrorNumber.NoError : ErrorNumber.InvalidArgument;
        }
        catch(InvalidOperationException)
        {
            return ErrorNumber.InvalidArgument;
        }
    }

    /// <summary>Reads a sector as the image stores it</summary>
    /// <param name="sectorAddress">Sector address</param>
    /// <returns>The sector, <c>null</c> if its track was omitted</returns>
    byte[] ReadLinearSector(ulong sectorAddress)
    {
        var track = (int)(sectorAddress / _imageInfo.SectorsPerTrack);

        if(track >= _trackImaged.Count || !_trackImaged[track]) return null;

        long offset = (long)sectorAddress * _imageInfo.SectorSize;

        if(offset + _imageInfo.SectorSize > _decodedDisk.Length) return null;

        var buffer = new byte[_imageInfo.SectorSize];
        Array.Copy(_decodedDisk, offset, buffer, 0, _imageInfo.SectorSize);

        return buffer;
    }

    /// <inheritdoc />
    public ErrorNumber ReadSector(ulong sectorAddress, bool negative, out byte[] buffer, out SectorStatus sectorStatus) =>
        _layout.ReadSector(sectorAddress, negative, out buffer, out sectorStatus);

    /// <inheritdoc />
    public ErrorNumber ReadSectors(ulong              sectorAddress, bool negative, uint length, out byte[] buffer,
                                   out SectorStatus[] sectorStatus) =>
        _layout.ReadSectors(sectorAddress, negative, length, out buffer, out sectorStatus);

#endregion
}