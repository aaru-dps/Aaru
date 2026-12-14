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
//     Reads DiscFerret flux images.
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
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Flux;
using Aaru.Helpers;
using Aaru.Logging;

namespace Aaru.Images;

public sealed partial class DiscFerret
{
#region IFluxImage Members

    /// <inheritdoc />
    public ErrorNumber Open(IFilter imageFilter)
    {
        Stream stream = imageFilter.GetDataForkStream();

        if(stream.Length < 4) return ErrorNumber.InvalidArgument;

        stream.Position = 0;
        byte[] magicB = new byte[4];
        stream.EnsureRead(magicB, 0, 4);
        uint magic = BitConverter.ToUInt32(magicB, 0);

        if(magic != DFI_MAGIC && magic != DFI_MAGIC2) return ErrorNumber.InvalidArgument;

        _newStyle            = magic == DFI_MAGIC2;
        _captures            = [];
        _imageInfo.Cylinders = 0;
        _imageInfo.Heads     = 0;

        byte[] blk = new byte[BLOCK_HEADER_SIZE];

        while(stream.Position + BLOCK_HEADER_SIZE <= stream.Length)
        {
            long thisOffset = stream.Position;

            stream.EnsureRead(blk, 0, BLOCK_HEADER_SIZE);
            BlockHeader blockHeader = Marshal.ByteArrayToStructureBigEndian<BlockHeader>(blk);

            AaruLogging.Debug(MODULE_NAME,
                              "block@{0}: cylinder = {1}, head = {2}, sector = {3}, length = {4}",
                              thisOffset,
                              blockHeader.cylinder,
                              blockHeader.head,
                              blockHeader.sector,
                              blockHeader.length);

            if(stream.Position + blockHeader.length > stream.Length)
            {
                AaruLogging.Debug(MODULE_NAME, Localization.Invalid_track_block_found_at_0, thisOffset);

                break;
            }

            byte[] samples = new byte[blockHeader.length];
            stream.EnsureRead(samples, 0, samples.Length);

            List<ulong> indexPositions = [];
            ulong       ticks          = DecodeSamples(samples, _newStyle, null, indexPositions);

            _captures.Add(new Capture
            {
                Cylinder     = blockHeader.cylinder,
                Head         = blockHeader.head,
                Sector       = blockHeader.sector,
                CaptureIndex = (uint)_captures.Count(c => c.Cylinder == blockHeader.cylinder &&
                                                          c.Head     == blockHeader.head),
                DataOffset           = thisOffset + BLOCK_HEADER_SIZE,
                DataLength           = blockHeader.length,
                Ticks                = ticks,
                StoredIndexPositions = indexPositions.ToArray()
            });

            if(blockHeader.cylinder + 1u > _imageInfo.Cylinders) _imageInfo.Cylinders = blockHeader.cylinder + 1u;

            if(blockHeader.head + 1u > _imageInfo.Heads) _imageInfo.Heads = blockHeader.head + 1u;
        }

        if(_captures.Count == 0) return ErrorNumber.NoData;

        double period = RevolutionPeriod(_captures);

        SampleClock = ForcedSampleClock > 0 ? ForcedSampleClock : InferSampleClock(period);
        _resolution = PICOSECONDS_PER_SECOND / SampleClock;

        AaruLogging.Debug(MODULE_NAME,
                          "Revolution period = {0} ticks, sample clock = {1} Hz{2}, {3:F1} rpm",
                          period,
                          SampleClock,
                          ForcedSampleClock > 0 ? " (forced)" : " (inferred)",
                          period > 0 ? 60.0 * SampleClock / period : 0);

        foreach(Capture capture in _captures)
        {
            capture.IndexPositions = CaptureIndexPositions(capture, period);

            AaruLogging.Debug(MODULE_NAME,
                              "Capture {0} of cylinder {1}, head {2}: {3} ticks, {4} index pulses stored, {5} in all",
                              capture.CaptureIndex,
                              capture.Cylinder,
                              capture.Head,
                              capture.Ticks,
                              capture.StoredIndexPositions.Length,
                              capture.IndexPositions.Length);
        }

        _imageStream = stream;

        _imageInfo.Application          = "DiscFerret";
        _imageInfo.ApplicationVersion   = _newStyle ? "2.0" : "1.0";
        _imageInfo.Version              = _newStyle ? "2" : "1";
        _imageInfo.CreationTime         = imageFilter.CreationTime;
        _imageInfo.LastModificationTime = imageFilter.LastWriteTime;
        _imageInfo.MetadataMediaType    = MetadataMediaType.BlockMedia;

        return ErrorNumber.NoError;
    }

    /// <summary>Finds a capture</summary>
    Capture FindCapture(uint head, ushort track, byte subTrack, uint captureIndex) => subTrack != 0
        ? null
        : _captures?.Find(c => c.Head == head && c.Cylinder == track && c.CaptureIndex == captureIndex);

    /// <inheritdoc />
    public ErrorNumber CapturesLength(uint head, ushort track, byte subTrack, out uint length)
    {
        length = 0;

        if(_captures == null) return ErrorNumber.NotOpened;

        if(subTrack != 0) return ErrorNumber.OutOfRange;

        length = (uint)_captures.Count(c => c.Head == head && c.Cylinder == track);

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadFluxIndexResolution(uint      head, ushort track, byte subTrack, uint captureIndex,
                                               out ulong resolution)
    {
        resolution = 0;

        if(_captures == null) return ErrorNumber.NotOpened;

        if(FindCapture(head, track, subTrack, captureIndex) is null) return ErrorNumber.OutOfRange;

        resolution = _resolution;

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

        byte[] samples = new byte[capture.DataLength];

        lock(_streamLock)
        {
            _imageStream.Position = capture.DataOffset;
            _imageStream.EnsureRead(samples, 0, samples.Length);
        }

        List<uint> flux = new(samples.Length);
        DecodeSamples(samples, _newStyle, flux, null);

        buffer = FluxCodec.Encode(flux);

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber SubTrackLength(uint head, ushort track, out byte length)
    {
        length = 0;

        if(_captures == null) return ErrorNumber.NotOpened;

        if(!_captures.Any(c => c.Head == head && c.Cylinder == track)) return ErrorNumber.OutOfRange;

        length = 1;

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber GetAllFluxCaptures(out List<FluxCapture> captures)
    {
        captures = [];

        if(_captures == null) return ErrorNumber.NotOpened;

        captures.AddRange(_captures.Select(c => new FluxCapture
        {
            Head            = c.Head,
            Track           = c.Cylinder,
            SubTrack        = 0,
            CaptureIndex    = c.CaptureIndex,
            IndexResolution = _resolution,
            DataResolution  = _resolution
        }));

        return ErrorNumber.NoError;
    }

#endregion
}