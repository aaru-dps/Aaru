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
//     Reads bbc-fdc Raw Flux Images.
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
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Flux;
using Aaru.Helpers;
using Aaru.Logging;

namespace Aaru.Images;

public sealed partial class Rfi
{
#region IFluxImage Members

    /// <inheritdoc />
    public ErrorNumber Open(IFilter imageFilter)
    {
        Stream stream = imageFilter.GetDataForkStream();

        if(!ReadFileMetadata(stream, out Dictionary<string, string> header, out long position))
            return ErrorNumber.InvalidArgument;

        TryGetNumber(header, KEY_TRACKS, out ulong tracks);
        TryGetNumber(header, KEY_SIDES,  out ulong sides);
        DeclaredTracks = (int)Math.Min(tracks, int.MaxValue);
        DeclaredSides  = (int)Math.Min(sides,  int.MaxValue);

        if(!TryGetNumber(header, KEY_RATE, out ulong fileRate) || fileRate == 0) fileRate = DEFAULT_SAMPLE_RATE;

        Writable = TryGetNumber(header, KEY_WRITEABLE, out ulong writable) ? writable != 0 : null;

        AaruLogging.Debug(MODULE_NAME,
                          "tracks = {0}, sides = {1}, rate = {2}, writeable = {3}",
                          tracks,
                          sides,
                          fileRate,
                          Writable);

        _captures            = [];
        _imageInfo.Cylinders = 0;
        _imageInfo.Heads     = 0;

        while(position < stream.Length)
        {
            if(!TryReadMetadata(stream, position, out Dictionary<string, string> fields, out int length))
            {
                AaruLogging.Debug(MODULE_NAME, "No valid track metadata at {0}, stopping", position);

                break;
            }

            long dataOffset = position + length;

            if(!TryGetNumber(fields, KEY_TRACK,  out ulong track)      ||
               !TryGetNumber(fields, KEY_SIDE,   out ulong side)       ||
               !TryGetNumber(fields, KEY_LENGTH, out ulong dataLength) ||
               track > ushort.MaxValue                                 ||
               side  > byte.MaxValue)
            {
                AaruLogging.Debug(MODULE_NAME, "Track metadata at {0} lacks its track, side or length", position);

                break;
            }

            if(dataOffset + (long)dataLength > stream.Length)
            {
                AaruLogging.Debug(MODULE_NAME,
                                  "Track {0} side {1} at {2} is truncated, stopping",
                                  track,
                                  side,
                                  position);

                break;
            }

            fields.TryGetValue(KEY_ENCODING, out string encoding);

            if(!TryGetNumber(fields, KEY_RATE, out ulong rate) || rate == 0) rate = fileRate;

            double rpm = 0;

            if(fields.TryGetValue(KEY_RPM, out string rpmText) &&
               (!double.TryParse(rpmText, NumberStyles.Float, CultureInfo.InvariantCulture, out rpm) || rpm <= 0))
                rpm = 0;

            AaruLogging.Debug(MODULE_NAME,
                              "track@{0}: track = {1}, side = {2}, rpm = {3}, enc = {4}, len = {5}, rate = {6}",
                              position,
                              track,
                              side,
                              rpm,
                              encoding,
                              dataLength,
                              rate);

            position = dataOffset + (long)dataLength;

            // bbc-fdc writes an "unknown" encoding with no samples when it cannot encode a track
            if(dataLength == 0 || encoding != ENCODING_RAW && encoding != ENCODING_RLE) continue;

            bool  rle = encoding == ENCODING_RLE;
            ulong samples;

            if(rle)
            {
                byte[] data = new byte[dataLength];
                stream.Position = dataOffset;
                stream.EnsureRead(data, 0, data.Length);
                samples = DecodeSamples(data, true, null);
            }
            else
                samples = dataLength * 8;

            _captures.Add(new Capture
            {
                Track          = (ushort)track,
                Side           = (byte)side,
                CaptureIndex   = (uint)_captures.Count(c => c.Track == track && c.Side == side),
                DataOffset     = dataOffset,
                DataLength     = (uint)dataLength,
                Rle            = rle,
                Rpm            = rpm,
                Samples        = samples,
                Resolution     = (ulong)Math.Round((double)PICOSECONDS_PER_SECOND / rate),
                IndexPositions = IndexPositions(samples, rate, rpm > 0 ? rpm : DEFAULT_RPM)
            });

            if(track + 1 > _imageInfo.Cylinders) _imageInfo.Cylinders = (uint)track + 1;

            if(side + 1 > _imageInfo.Heads) _imageInfo.Heads = (uint)side + 1;
        }

        if(_captures.Count == 0) return ErrorNumber.NoData;

        _imageStream = stream;

        DateTime? captured = GetCaptureTime(header);

        _imageInfo.Application          = "bbc-fdc";
        _imageInfo.CreationTime         = captured ?? imageFilter.CreationTime;
        _imageInfo.LastModificationTime = captured ?? imageFilter.LastWriteTime;
        _imageInfo.MediaType            = MediaType.Unknown;
        _imageInfo.MetadataMediaType    = MetadataMediaType.BlockMedia;

        return ErrorNumber.NoError;
    }

    /// <summary>Finds a capture</summary>
    Capture FindCapture(uint head, ushort track, byte subTrack, uint captureIndex) => subTrack != 0
        ? null
        : _captures?.Find(c => c.Side == head && c.Track == track && c.CaptureIndex == captureIndex);

    /// <inheritdoc />
    public ErrorNumber CapturesLength(uint head, ushort track, byte subTrack, out uint length)
    {
        length = 0;

        if(_captures == null) return ErrorNumber.NotOpened;

        if(subTrack != 0) return ErrorNumber.OutOfRange;

        length = (uint)_captures.Count(c => c.Side == head && c.Track == track);

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadFluxIndexResolution(uint      head, ushort track, byte subTrack, uint captureIndex,
                                               out ulong resolution)
    {
        resolution = 0;

        if(_captures == null) return ErrorNumber.NotOpened;

        Capture capture = FindCapture(head, track, subTrack, captureIndex);

        if(capture is null) return ErrorNumber.OutOfRange;

        resolution = capture.Resolution;

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadFluxDataResolution(uint      head, ushort track, byte subTrack, uint captureIndex,
                                              out ulong resolution) =>
        ReadFluxIndexResolution(head, track, subTrack, captureIndex, out resolution);

    /// <inheritdoc />
    public ErrorNumber ReadFluxResolution(uint      head,            ushort    track, byte subTrack, uint captureIndex,
                                          out ulong indexResolution, out ulong dataResolution)
    {
        ErrorNumber errno = ReadFluxIndexResolution(head, track, subTrack, captureIndex, out indexResolution);
        dataResolution = indexResolution;

        return errno;
    }

    /// <inheritdoc />
    public ErrorNumber ReadFluxCapture(uint       head,            ushort    track, byte subTrack, uint captureIndex,
                                       out ulong  indexResolution, out ulong dataResolution, out byte[] indexBuffer,
                                       out byte[] dataBuffer)
    {
        indexBuffer = dataBuffer = null;

        ErrorNumber errno =
            ReadFluxResolution(head, track, subTrack, captureIndex, out indexResolution, out dataResolution);

        if(errno != ErrorNumber.NoError) return errno;

        errno = ReadFluxDataCapture(head, track, subTrack, captureIndex, out dataBuffer);

        return errno != ErrorNumber.NoError
                   ? errno
                   : ReadFluxIndexCapture(head, track, subTrack, captureIndex, out indexBuffer);
    }

    /// <inheritdoc />
    public ErrorNumber ReadFluxIndexCapture(uint       head, ushort track, byte subTrack, uint captureIndex,
                                            out byte[] buffer)
    {
        buffer = null;

        if(_captures == null) return ErrorNumber.NotOpened;

        Capture capture = FindCapture(head, track, subTrack, captureIndex);

        if(capture is null) return ErrorNumber.OutOfRange;

        List<uint> deltas   = new(capture.IndexPositions.Length);
        ulong      previous = 0;

        foreach(ulong position in capture.IndexPositions)
        {
            deltas.Add((uint)(position - previous));
            previous = position;
        }

        buffer = FluxCodec.Encode(deltas);

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadFluxDataCapture(uint head, ushort track, byte subTrack, uint captureIndex, out byte[] buffer)
    {
        buffer = null;

        if(_captures == null) return ErrorNumber.NotOpened;

        Capture capture = FindCapture(head, track, subTrack, captureIndex);

        if(capture is null) return ErrorNumber.OutOfRange;

        byte[] data = new byte[capture.DataLength];

        lock(_streamLock)
        {
            _imageStream.Position = capture.DataOffset;
            _imageStream.EnsureRead(data, 0, data.Length);
        }

        List<uint> flux = [];
        DecodeSamples(data, capture.Rle, flux);

        buffer = FluxCodec.Encode(flux);

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber SubTrackLength(uint head, ushort track, out byte length)
    {
        length = 0;

        if(_captures == null) return ErrorNumber.NotOpened;

        if(!_captures.Any(c => c.Side == head && c.Track == track)) return ErrorNumber.OutOfRange;

        length = 1;

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber GetAllFluxCaptures(out List<FluxCapture> captures)
    {
        captures = [];

        if(_captures == null) return ErrorNumber.NotOpened;

        captures.AddRange(_captures.Select(static c => new FluxCapture
        {
            Head            = c.Side,
            Track           = c.Track,
            SubTrack        = 0,
            CaptureIndex    = c.CaptureIndex,
            IndexResolution = c.Resolution,
            DataResolution  = c.Resolution
        }));

        return ErrorNumber.NoError;
    }

#endregion
}