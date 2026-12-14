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
//     Reads PCE flux images (PFI).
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
using System.IO;
using System.Linq;
using System.Text;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Flux;
using Aaru.Logging;

namespace Aaru.Images;

public sealed partial class Pfi
{
#region IFluxImage Members

    /// <inheritdoc />
    public ErrorNumber Open(IFilter imageFilter)
    {
        Stream stream = imageFilter.GetDataForkStream();

        if(!PceChunks.ReadHeader(stream, CHUNK_PFI, 4, out byte[] header) ||
           BinaryPrimitives.ReadUInt32BigEndian(header) != VERSION)
            return ErrorNumber.InvalidArgument;

        _captures.Clear();

        StringBuilder comments = new();
        Capture       current  = null;
        bool          ended    = false;

        while(!ended)
        {
            long position = stream.Position;

            if(!PceChunks.Read(stream, out uint id, out byte[] data, out bool crcOk))
            {
                AaruLogging.Debug(MODULE_NAME, "Image ends at {0} with no end chunk", position);

                break;
            }

            if(!crcOk) AaruLogging.Debug(MODULE_NAME, "Chunk 0x{0:X8} at {1} has a wrong CRC", id, position);

            switch(id)
            {
                case PceChunks.END:
                    ended = true;

                    break;
                case PceChunks.TEXT:
                    if(comments.Length > 0) comments.Append('\n');

                    comments.Append(PceChunks.Comment(data));

                    break;
                case PceChunks.TRAK:
                {
                    if(data.Length < 12) return ErrorNumber.InvalidArgument;

                    uint cylinder = BinaryPrimitives.ReadUInt32BigEndian(data);
                    uint head     = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(4));

                    if(cylinder > ushort.MaxValue) return ErrorNumber.InvalidArgument;

                    // A track given again starts over
                    current = new Capture
                    {
                        Clock = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(8))
                    };

                    _captures[(head, (ushort)cylinder)] = current;

                    break;
                }
                case CHUNK_INDX:
                    if(current is null) return ErrorNumber.InvalidArgument;

                    for(int i = 0; i + 4 <= data.Length; i += 4)
                        current.Index.Add(BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(i)));

                    break;
                case PceChunks.DATA:
                    if(current is null) return ErrorNumber.InvalidArgument;

                    // Read when the capture is
                    current.Chunks.Add((position + PceChunks.HEADER_SIZE, data.Length));

                    break;
                default:
                    AaruLogging.Debug(MODULE_NAME, "Skipping unknown chunk 0x{0:X8} at {1}", id, position);

                    break;
            }
        }

        // A track with no clock cannot be timed
        foreach((uint head, ushort track) key in _captures.Where(static c => c.Value.Clock == 0)
                                                          .Select(static c => c.Key)
                                                          .ToList())
            _captures.Remove(key);

        if(_captures.Count == 0) return ErrorNumber.InvalidArgument;

        _stream = stream;

        _imageInfo.Version              = VERSION.ToString();
        _imageInfo.ImageSize            = (ulong)stream.Length;
        _imageInfo.CreationTime         = imageFilter.CreationTime;
        _imageInfo.LastModificationTime = imageFilter.LastWriteTime;
        _imageInfo.MediaTitle           = Path.GetFileNameWithoutExtension(imageFilter.Filename);
        _imageInfo.Comments             = comments.Length > 0 ? comments.ToString() : null;
        _imageInfo.MediaType            = MediaType.Unknown;
        _imageInfo.MetadataMediaType    = MetadataMediaType.BlockMedia;
        _imageInfo.Cylinders            = (uint)_captures.Keys.Max(static k => k.track) + 1;
        _imageInfo.Heads                = _captures.Keys.Max(static k => k.head) + 1;

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber SubTrackLength(uint head, ushort track, out byte length)
    {
        length = 0;

        if(!_captures.ContainsKey((head, track))) return ErrorNumber.OutOfRange;

        length = 1;

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber CapturesLength(uint head, ushort track, byte subTrack, out uint length)
    {
        length = subTrack == 0 && _captures.ContainsKey((head, track)) ? 1u : 0;

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadFluxIndexResolution(uint      head, ushort track, byte subTrack, uint captureIndex,
                                               out ulong resolution) =>
        ReadFluxDataResolution(head, track, subTrack, captureIndex, out resolution);

    /// <inheritdoc />
    public ErrorNumber ReadFluxDataResolution(uint      head, ushort track, byte subTrack, uint captureIndex,
                                              out ulong resolution)
    {
        resolution = 0;

        if(!TryGetCapture(head, track, subTrack, captureIndex, out Capture capture)) return ErrorNumber.OutOfRange;

        resolution = Resolution(capture.Clock);

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadFluxResolution(uint      head,            ushort    track, byte subTrack, uint captureIndex,
                                          out ulong indexResolution, out ulong dataResolution)
    {
        ErrorNumber errno = ReadFluxDataResolution(head, track, subTrack, captureIndex, out dataResolution);
        indexResolution = dataResolution;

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

        if(!TryGetCapture(head, track, subTrack, captureIndex, out Capture capture)) return ErrorNumber.OutOfRange;

        // The image has the position of each pulse, the stream the ticks from the one before
        List<uint> ticks    = [];
        uint       previous = 0;

        foreach(uint position in capture.Index.Order())
        {
            ticks.Add(position - previous);
            previous = position;
        }

        buffer = FluxCodec.Encode(ticks);

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadFluxDataCapture(uint head, ushort track, byte subTrack, uint captureIndex, out byte[] buffer)
    {
        buffer = null;

        if(!TryGetCapture(head, track, subTrack, captureIndex, out Capture capture)) return ErrorNumber.OutOfRange;

        List<uint> ticks = [];

        foreach((long offset, int size) in capture.Chunks)
        {
            byte[] data = new byte[size];
            _stream.Seek(offset, SeekOrigin.Begin);
            _stream.ReadExactly(data);

            if(!DecodeFlux(data, ticks))
            {
                AaruLogging.Debug(MODULE_NAME, "Flux of track {0} head {1} ends inside a value", track, head);

                return ErrorNumber.InvalidArgument;
            }
        }

        buffer = FluxCodec.Encode(ticks);

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber GetAllFluxCaptures(out List<FluxCapture> captures)
    {
        captures = _captures.OrderBy(static c => c.Key.track)
                            .ThenBy(static c => c.Key.head)
                            .Select(static c => new FluxCapture
                             {
                                 Head            = c.Key.head,
                                 Track           = c.Key.track,
                                 SubTrack        = 0,
                                 CaptureIndex    = 0,
                                 IndexResolution = Resolution(c.Value.Clock),
                                 DataResolution  = Resolution(c.Value.Clock)
                             })
                            .ToList();

        return ErrorNumber.NoError;
    }

#endregion

    /// <summary>Gets a capture of the image being read; it has one per track</summary>
    bool TryGetCapture(uint head, ushort track, byte subTrack, uint captureIndex, out Capture capture)
    {
        capture = null;

        return subTrack == 0 && captureIndex == 0 && _captures.TryGetValue((head, track), out capture);
    }

    /// <summary>Duration of a tick of a clock, in picoseconds</summary>
    static ulong Resolution(uint clock) => (PICOSECONDS_PER_SECOND + clock / 2) / clock;

    /// <summary>
    ///     Decodes the flux of a DATA chunk: 1 to 3 are followed by 2 to 4 bytes of a value, 4 to 7 give the two high
    ///     bits of a value whose low byte follows, and any other byte is a value
    /// </summary>
    /// <param name="data">Chunk data</param>
    /// <param name="ticks">Values decoded are added to it</param>
    /// <returns><c>false</c> if the data ends inside a value</returns>
    static bool DecodeFlux(byte[] data, List<uint> ticks)
    {
        int position = 0;

        while(position < data.Length)
        {
            byte code = data[position++];
            uint value;

            if(code < 4)
            {
                // PCE reads 0 as a one byte prefix too, though it never writes it
                if(position + code + 1 > data.Length) return false;

                value = data[position++];

                for(int i = 0; i < code; i++) value = value << 8 | data[position++];
            }
            else if(code < 8)
            {
                if(position + 1 > data.Length) return false;

                value = (uint)(code & 3) << 8 | data[position++];
            }
            else
                value = code;

            ticks.Add(value);
        }

        return true;
    }
}