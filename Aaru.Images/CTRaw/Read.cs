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
//     Manages SPS CT Raw flux images.
//
// --[ License ] --------------------------------------------------------------
//
//     Permission is hereby granted, free of charge, to any person obtaining a
//     copy of this software and associated documentation files (the
//     "Software"), to deal in the Software without restriction, including
//     without limitation the rights to use, copy, modify, merge, publish,
//     distribute, sublicense, and/or sell copies of the Software, and to
//     permit persons to whom the Software is furnished to do so, subject to
//     the following conditions:
//
//     The above copyright notice and this permission notice shall be included
//     in all copies or substantial portions of the Software.
//
//     THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS
//     OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF
//     MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT.
//     IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY
//     CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT,
//     TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE
//     SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Logging;

namespace Aaru.Images;

[SuppressMessage("ReSharper", "UnusedType.Global")]
public sealed partial class CTRaw
{
#region IFluxImage Members

    /// <inheritdoc />
    public ErrorNumber Open(IFilter imageFilter)
    {
        Stream stream = imageFilter.GetDataForkStream();

        if(SpsContainer.Identify(stream) != SpsProduct.CtRaw ||
           !SpsContainer.ReadChunks(stream, false, out List<SpsChunk> chunks))
            return ErrorNumber.InvalidArgument;

        _tracks.Clear();
        _cachedData = null;
        uint cylinders = 0;
        uint heads     = 0;

        foreach((SpsChunk trck, SpsChunk data) in SpsContainer.PairTracks(chunks, SpsContainer.TRCK_ID,
                                                                          TRCK_KEY_OFFSET))
        {
            if(trck.Record.Length < TRCK_RECORD_SIZE) continue;

            uint cylinder = SpsContainer.ReadUInt32(trck.Record, 4);
            uint head     = SpsContainer.ReadUInt32(trck.Record, 8);

            if(cylinder > ushort.MaxValue || data.DataLength < 8) continue;

            // A later record of the same track replaces an earlier one
            _tracks[(head, (ushort)cylinder)] = data;
            cylinders                         = Math.Max(cylinders, cylinder + 1);
            heads                             = Math.Max(heads,     head     + 1);
        }

        AaruLogging.Debug(MODULE_NAME, "{0} tracks", _tracks.Count);

        if(_tracks.Count == 0) return ErrorNumber.InvalidArgument;

        _stream = stream;

        _imageInfo.Application          = "CAPS";
        _imageInfo.ImageSize            = (ulong)stream.Length;
        _imageInfo.CreationTime         = imageFilter.CreationTime;
        _imageInfo.LastModificationTime = imageFilter.LastWriteTime;
        _imageInfo.MediaTitle           = Path.GetFileNameWithoutExtension(imageFilter.Filename);
        _imageInfo.MediaType            = MediaType.Unknown;
        _imageInfo.MetadataMediaType    = MetadataMediaType.BlockMedia;
        _imageInfo.Cylinders            = cylinders;
        _imageInfo.Heads                = heads;
        _imageInfo.Sectors              = 0;
        _imageInfo.SectorSize           = 0;

        return ErrorNumber.NoError;
    }

    /// <summary>Unpacks a track and turns its cells into flux, keeping the last one read</summary>
    ErrorNumber LoadTrack(uint head, ushort track, byte subTrack, uint captureIndex)
    {
        if(subTrack != 0 || captureIndex != 0 || !_tracks.TryGetValue((head, track), out SpsChunk chunk))
            return ErrorNumber.OutOfRange;

        if(_cachedData != null && _cachedKey == (head, track)) return ErrorNumber.NoError;

        byte[] area = SpsContainer.ReadDataArea(_stream, chunk);

        if(area is null)
        {
            AaruLogging.Debug(MODULE_NAME, "Data area of track {0}.{1} has a wrong CRC", track, head);

            return ErrorNumber.InvalidArgument;
        }

        uint densityLength = BinaryPrimitives.ReadUInt32BigEndian(area);
        uint cellsLength   = BinaryPrimitives.ReadUInt32BigEndian(area.AsSpan(4));

        if(8L + densityLength + cellsLength > area.Length) return ErrorNumber.InvalidArgument;

        uint[]       density     = UnpackDensity(area.AsSpan(8, (int)densityLength));
        List<byte[]> revolutions = UnpackRevolutions(area.AsSpan(8 + (int)densityLength, (int)cellsLength));

        if(density is null || revolutions is null || density.Length == 0)
        {
            AaruLogging.Debug(MODULE_NAME, "Track {0}.{1} cannot be unpacked", track, head);

            return ErrorNumber.InvalidArgument;
        }

        // Bytes past the end of the table, or with no time, take the table's mean
        uint mean = (uint)Math.Max(1, Math.Round(density.Select(static d => (double)d).Average()));

        List<byte> data  = [];
        List<byte> index = [0];
        ulong      since = 0;

        foreach(byte[] revolution in revolutions)
        {
            ulong revolutionTicks = 0;

            for(int i = 0; i < revolution.Length; i++)
            {
                uint cell = i < density.Length && density[i] != 0 ? density[i] : mean;

                for(int b = 7; b >= 0; b--)
                {
                    since           += cell;
                    revolutionTicks += cell;

                    if((revolution[i] >> b & 1) == 0) continue;

                    data.AddRange(UInt32ToFluxRepresentation((uint)Math.Min(since, uint.MaxValue)));
                    since = 0;
                }
            }

            index.AddRange(UInt32ToFluxRepresentation((uint)Math.Min(revolutionTicks, uint.MaxValue)));
        }

        _cachedKey   = (head, track);
        _cachedData  = data.ToArray();
        _cachedIndex = index.ToArray();

        return ErrorNumber.NoError;
    }

    /// <summary>Aaru's flux representation of an interval: 255 for each whole 255 ticks, then the remainder</summary>
    static byte[] UInt32ToFluxRepresentation(uint ticks)
    {
        uint over = ticks / 255;

        if(over == 0) return [(byte)ticks];

        byte[] expanded = new byte[over + 1];
        Array.Fill(expanded, (byte)255, 0, (int)over);
        expanded[^1] = (byte)(ticks % 255);

        return expanded;
    }

    /// <inheritdoc />
    public ErrorNumber CapturesLength(uint head, ushort track, byte subTrack, out uint length)
    {
        length = subTrack == 0 && _tracks.ContainsKey((head, track)) ? 1u : 0u;

        return length == 0 ? ErrorNumber.OutOfRange : ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadFluxIndexResolution(uint      head, ushort track, byte subTrack, uint captureIndex,
                                               out ulong resolution)
    {
        return ReadFluxResolution(head, track, subTrack, captureIndex, out resolution, out _);
    }

    /// <inheritdoc />
    public ErrorNumber ReadFluxDataResolution(uint      head, ushort track, byte subTrack, uint captureIndex,
                                              out ulong resolution)
    {
        return ReadFluxResolution(head, track, subTrack, captureIndex, out _, out resolution);
    }

    /// <inheritdoc />
    public ErrorNumber ReadFluxResolution(uint head, ushort track, byte subTrack, uint captureIndex,
                                          out ulong indexResolution, out ulong dataResolution)
    {
        indexResolution = dataResolution = 0;

        if(subTrack != 0 || captureIndex != 0 || !_tracks.ContainsKey((head, track))) return ErrorNumber.OutOfRange;

        indexResolution = dataResolution = RESOLUTION;

        return ErrorNumber.NoError;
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

        errno = LoadTrack(head, track, subTrack, captureIndex);

        if(errno != ErrorNumber.NoError) return errno;

        indexBuffer = (byte[])_cachedIndex.Clone();
        dataBuffer  = (byte[])_cachedData.Clone();

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadFluxIndexCapture(uint head, ushort track, byte subTrack, uint captureIndex,
                                            out byte[] buffer)
    {
        buffer = null;

        ErrorNumber errno = LoadTrack(head, track, subTrack, captureIndex);

        if(errno != ErrorNumber.NoError) return errno;

        buffer = (byte[])_cachedIndex.Clone();

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadFluxDataCapture(uint head, ushort track, byte subTrack, uint captureIndex, out byte[] buffer)
    {
        buffer = null;

        ErrorNumber errno = LoadTrack(head, track, subTrack, captureIndex);

        if(errno != ErrorNumber.NoError) return errno;

        buffer = (byte[])_cachedData.Clone();

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber SubTrackLength(uint head, ushort track, out byte length)
    {
        length = 0;

        if(!_tracks.ContainsKey((head, track))) return ErrorNumber.OutOfRange;

        length = 1;

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber GetAllFluxCaptures(out List<FluxCapture> captures)
    {
        captures = _tracks.Keys.OrderBy(static k => k.track)
                          .ThenBy(static k => k.head)
                          .Select(static k => new FluxCapture
                           {
                               Head            = k.head,
                               Track           = k.track,
                               SubTrack        = 0,
                               CaptureIndex    = 0,
                               IndexResolution = RESOLUTION,
                               DataResolution  = RESOLUTION
                           })
                          .ToList();

        return ErrorNumber.NoError;
    }

#endregion
}