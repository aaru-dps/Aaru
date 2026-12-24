// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Write.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Writes FluxEngine flux files.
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
using Aaru.CommonTypes.AaruMetadata;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;
using Aaru.Flux;
using Aaru.Logging;

namespace Aaru.Images;

public sealed partial class FluxEngine
{
#region IWritableFluxImage Members

    /// <inheritdoc />
    public ErrorNumber WriteFluxCapture(ulong  indexResolution, ulong dataResolution, byte[] indexBuffer,
                                        byte[] dataBuffer, uint head, ushort track, byte subTrack, uint captureIndex)
    {
        if(!IsWriting)
        {
            ErrorMessage = Localization.Tried_to_write_on_a_non_writable_image;

            return ErrorNumber.WriteError;
        }

        if(dataResolution == 0 || indexResolution == 0 && indexBuffer is { Length: > 0 })
        {
            ErrorMessage = Localization.FluxEngine_flux_resolution_cannot_be_zero;

            return ErrorNumber.InvalidArgument;
        }

        // FL2 files locate reads by track and head only
        if(subTrack != 0)
        {
            ErrorMessage = string.Format(Localization.FluxEngine_cannot_store_sub_track_0_of_track_1_head_2, subTrack,
                                         track, head);

            return ErrorNumber.NotSupported;
        }

        ulong[] transitions = ToFluxEngineTimes(FluxCodec.Decode(dataBuffer),  dataResolution);
        ulong[] pulses      = ToFluxEngineTimes(FluxCodec.Decode(indexBuffer), indexResolution);

        for(int i = 1; i < pulses.Length; i++)
            _writingRevolutions.Add((pulses[i] - pulses[i - 1]) * 1000.0 / TICK_FREQUENCY);

        if(!_capturesToWrite.TryGetValue((track, head), out SortedDictionary<uint, byte[]> reads))
        {
            reads                            = [];
            _capturesToWrite[(track, head)] = reads;
        }

        reads[captureIndex] = EncodeSixBit(transitions, pulses);

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber WriteFluxIndexCapture(ulong resolution, byte[] index, uint head, ushort track, byte subTrack,
                                             uint  captureIndex)
    {
        return ErrorNumber.NotImplemented;
    }

    /// <inheritdoc />
    public ErrorNumber WriteFluxDataCapture(ulong resolution, byte[] data, uint head, ushort track, byte subTrack,
                                            uint  captureIndex)
    {
        return ErrorNumber.NotImplemented;
    }

    /// <inheritdoc />
    public bool Create(string path,            MediaType mediaType, Dictionary<string, string> options, ulong sectors,
                       uint   negativeSectors, uint      overflowSectors, uint sectorSize)
    {
        try
        {
            _writingStream = new FileStream(path, FileMode.Create, FileAccess.ReadWrite, FileShare.None);
        }
        catch(IOException ex)
        {
            ErrorMessage = string.Format(Localization.Could_not_create_new_image_file_exception_0, ex.Message);
            AaruLogging.Exception(ex, Localization.Could_not_create_new_image_file_exception_0, ex.Message);

            return false;
        }

        _capturesToWrite    = new SortedDictionary<(ushort track, uint head), SortedDictionary<uint, byte[]>>();
        _writingRevolutions = [];
        _writingMediaType   = mediaType;

        IsWriting    = true;
        ErrorMessage = null;

        return true;
    }

    /// <inheritdoc />
    public bool Close()
    {
        if(!IsWriting)
        {
            ErrorMessage = Localization.Image_is_not_opened_for_writing;

            return false;
        }

        // As FluxEngine writes it: magic, version, the tracks, the rotational period, drive and format types
        _writingStream.SetLength(0);
        WriteVarintField(_writingStream, FIELD_MAGIC,   FL2_MAGIC);
        WriteVarintField(_writingStream, FIELD_VERSION, FL2_VERSION);

        foreach(KeyValuePair<(ushort track, uint head), SortedDictionary<uint, byte[]>> location in _capturesToWrite)
        {
            using MemoryStream message = new();
            WriteVarintField(message, FIELD_TRACK_TRACK, location.Key.track);
            WriteVarintField(message, FIELD_TRACK_HEAD,  location.Key.head);

            foreach(byte[] read in location.Value.Values) WriteBytesField(message, FIELD_TRACK_FLUX, read);

            WriteBytesField(_writingStream, FIELD_TRACK, message.ToArray());
        }

        // The rotational period of the drive, from the revolutions captured: their median, that a missed index pulse
        // or a short first revolution do not move
        if(_writingRevolutions.Count > 0)
        {
            double[] sorted = _writingRevolutions.Order().ToArray();
            WriteDoubleField(_writingStream, FIELD_ROTATIONAL_PERIOD_MS, sorted[sorted.Length / 2]);
        }

        (DriveType driveType, FormatType formatType) = Types();
        WriteVarintField(_writingStream, FIELD_DRIVE_TYPE,  (long)driveType);
        WriteVarintField(_writingStream, FIELD_FORMAT_TYPE, (long)formatType);

        _writingStream.Flush();
        _writingStream.Close();

        IsWriting    = false;
        ErrorMessage = "";

        return true;
    }

    /// <inheritdoc />
    public bool SetImageInfo(ImageInfo imageInfo)
    {
        // FL2 files have no place for it
        return true;
    }

    /// <inheritdoc />
    public bool SetMetadata(Metadata metadata)
    {
        return false;
    }

    /// <inheritdoc />
    public bool SetDumpHardware(List<DumpHardware> dumpHardware)
    {
        return false;
    }

#endregion

    /// <summary>Gets the drive and format types of the image being written</summary>
    /// <remarks>
    ///     Tracks past 42 can only be reached by an 80-track drive. Otherwise the medium says it: a format of up to 42
    ///     tracks is a 40-track one, read in a 40-track drive unless tracks show otherwise.
    /// </remarks>
    (DriveType driveType, FormatType formatType) Types()
    {
        if(_writingMediaType is MediaType.Apple32SS or MediaType.Apple32DS or MediaType.Apple33SS
                                                   or MediaType.Apple33DS)
            return (DriveType.AppleII, FormatType.FortyTrack);

        ushort cylinders = Geometry.GetGeometry(_writingMediaType).cylinders;

        FormatType formatType = cylinders switch
                                {
                                    0     => FormatType.Unknown,
                                    <= 42 => FormatType.FortyTrack,
                                    _     => FormatType.EightyTrack
                                };

        bool farTracks = _capturesToWrite.Keys.Any(static l => l.track > 42);

        DriveType driveType = farTracks
                                  ? DriveType.EightyTrack
                                  : formatType switch
                                    {
                                        FormatType.FortyTrack  => DriveType.FortyTrack,
                                        FormatType.EightyTrack => DriveType.EightyTrack,
                                        _                      => DriveType.Unknown
                                    };

        return (driveType, formatType);
    }
}