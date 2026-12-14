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
//     Reads MAME floppy images (MFI).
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
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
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

[SuppressMessage("ReSharper", "UnusedType.Global")]
public sealed partial class MFI
{
#region IWritableFluxImage Members

    /// <inheritdoc />
    public ErrorNumber Open(IFilter imageFilter)
    {
        Stream stream = imageFilter.GetDataForkStream();

        if(stream.Length < HEADER_SIZE) return ErrorNumber.InvalidArgument;

        byte[] block = new byte[HEADER_SIZE];
        stream.Seek(0, SeekOrigin.Begin);
        stream.EnsureRead(block, 0, HEADER_SIZE);
        _header = Marshal.ByteArrayToStructureLittleEndian<Header>(block);

        if(!IsValid(_header, stream.Length, out bool old)) return ErrorNumber.InvalidArgument;

        uint cylinders  = _header.cylinders & CYLINDER_MASK;
        int  resolution = (int)(_header.cylinders >> RESOLUTION_SHIFT);
        uint sectors    = HardSectors(_header.variant);
        uint rpm        = Rpm(_header.formFactor, _header.variant);
        ulong tick      = (PICOSECONDS_PER_MINUTE / rpm + TURN / 2) / TURN;

        AaruLogging.Debug(MODULE_NAME,
                          "{0} signature, {1} cylinders, resolution {2}, {3} heads, form factor {4}, variant {5}",
                          old ? "MESS" : "MAME",
                          cylinders,
                          resolution,
                          _header.heads,
                          FourCc((uint)_header.formFactor),
                          FourCc(_header.variant));

        int    entries = (int)((cylinders << resolution) * _header.heads);
        byte[] table   = new byte[entries * ENTRY_SIZE];
        stream.EnsureRead(table, 0, table.Length);

        _tracks.Clear();
        int e = 0;

        // Cylinders in quarter steps, each step of the resolution, heads inside them
        for(uint quarter = 0; quarter < cylinders << 2; quarter += 4u >> resolution)
        {
            for(uint head = 0; head < _header.heads; head++, e++)
            {
                Entry entry = Marshal.ByteArrayToStructureLittleEndian<Entry>(table, e * ENTRY_SIZE, ENTRY_SIZE);

                // An unformatted track has no flux
                if(entry.uncompressedSize == 0) continue;

                if(entry.compressedSize == 0                                  ||
                   entry.uncompressedSize % 4 != 0                            ||
                   (long)entry.offset + entry.compressedSize > stream.Length)
                {
                    AaruLogging.Debug(MODULE_NAME, "Track {0} head {1} has a wrong entry", quarter / 4.0, head);

                    return ErrorNumber.InvalidArgument;
                }

                byte[] compressed = new byte[entry.compressedSize];
                stream.Seek(entry.offset, SeekOrigin.Begin);
                stream.EnsureRead(compressed, 0, compressed.Length);

                uint[] words = Decompress(compressed, (int)entry.uncompressedSize);

                if(words is null)
                {
                    AaruLogging.Debug(MODULE_NAME, "Track {0} head {1} does not decompress", quarter / 4.0, head);

                    return ErrorNumber.InvalidArgument;
                }

                bool   zones     = false;
                uint[] positions = old ? FromLevels(words) : FromReversals(words, out zones);

                if(zones)
                    AaruLogging.Debug(MODULE_NAME,
                                      "Track {0} head {1} has neutral or damaged zones, read as no flux",
                                      quarter / 4.0,
                                      head);

                if(positions.Length == 0) continue;

                _tracks[(head, (ushort)(quarter >> 2), (byte)(quarter & 3))] = new Track
                {
                    Positions  = positions,
                    Sectors    = sectors,
                    Resolution = tick
                };
            }
        }

        if(_tracks.Count == 0) return ErrorNumber.InvalidArgument;

        _imageInfo.Application          = old ? "MESS" : "MAME";
        _imageInfo.ImageSize            = (ulong)stream.Length;
        _imageInfo.CreationTime         = imageFilter.CreationTime;
        _imageInfo.LastModificationTime = imageFilter.LastWriteTime;
        _imageInfo.MediaTitle           = Path.GetFileNameWithoutExtension(imageFilter.Filename);
        _imageInfo.MediaType            = MediaType.Unknown;
        _imageInfo.MetadataMediaType    = MetadataMediaType.BlockMedia;
        _imageInfo.Cylinders            = cylinders;
        _imageInfo.Heads                = _header.heads;
        _imageInfo.Sectors              = 0;
        _imageInfo.SectorSize           = 0;

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber CapturesLength(uint head, ushort track, byte subTrack, out uint length)
    {
        length = _tracks.ContainsKey((head, track, subTrack)) ? 1u : 0u;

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

        if(captureIndex != 0 || !_tracks.TryGetValue((head, track, subTrack), out Track stored))
            return ErrorNumber.OutOfRange;

        resolution = stored.Resolution;

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadFluxResolution(uint      head, ushort track, byte subTrack, uint captureIndex,
                                          out ulong indexResolution, out ulong dataResolution)
    {
        ErrorNumber error = ReadFluxDataResolution(head, track, subTrack, captureIndex, out dataResolution);
        indexResolution = dataResolution;

        return error;
    }

    /// <inheritdoc />
    public ErrorNumber ReadFluxCapture(uint       head, ushort track, byte subTrack, uint captureIndex,
                                       out ulong  indexResolution, out ulong dataResolution, out byte[] indexBuffer,
                                       out byte[] dataBuffer)
    {
        indexBuffer = dataBuffer = null;

        ErrorNumber error = ReadFluxResolution(head, track, subTrack, captureIndex, out indexResolution,
                                               out dataResolution);

        if(error != ErrorNumber.NoError) return error;

        error = ReadFluxIndexCapture(head, track, subTrack, captureIndex, out indexBuffer);

        return error != ErrorNumber.NoError
                   ? error
                   : ReadFluxDataCapture(head, track, subTrack, captureIndex, out dataBuffer);
    }

    /// <inheritdoc />
    /// <remarks>
    ///     The index at the start of the turn and at its end, after the lead-in. Hard-sectored tracks start at the
    ///     first sector hole and have the others a sector apart, the index hole half a sector before the end.
    /// </remarks>
    public ErrorNumber ReadFluxIndexCapture(uint head, ushort track, byte subTrack, uint captureIndex,
                                            out byte[] buffer)
    {
        buffer = null;

        if(captureIndex != 0 || !_tracks.TryGetValue((head, track, subTrack), out Track stored))
            return ErrorNumber.OutOfRange;

        buffer = FluxCodec.Encode(Deltas(Holes(stored.Sectors).Select(static h => h + LEAD_IN).ToArray()));

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    /// <remarks>
    ///     The turn, as a drive reading on would see it: the end of the turn before it as a lead-in and the start of
    ///     the turn after it, so a decoder is locked at the index and a field written across the index is read whole.
    ///     The image holds one turn; the rest repeats it.
    /// </remarks>
    public ErrorNumber ReadFluxDataCapture(uint head, ushort track, byte subTrack, uint captureIndex,
                                           out byte[] buffer)
    {
        buffer = null;

        if(captureIndex != 0 || !_tracks.TryGetValue((head, track, subTrack), out Track stored))
            return ErrorNumber.OutOfRange;

        buffer = FluxCodec.Encode(Deltas(Around(stored.Positions)));

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber SubTrackLength(uint head, ushort track, out byte length)
    {
        length = 0;

        List<byte> subTracks = _tracks.Keys.Where(k => k.head == head && k.track == track)
                                      .Select(static k => k.subTrack)
                                      .ToList();

        if(subTracks.Count == 0) return ErrorNumber.OutOfRange;

        length = subTracks.Max();

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber GetAllFluxCaptures(out List<FluxCapture> captures)
    {
        captures = _tracks.Select(static t => new FluxCapture
                           {
                               Head            = t.Key.head,
                               Track           = t.Key.track,
                               SubTrack        = t.Key.subTrack,
                               CaptureIndex    = 0,
                               IndexResolution = t.Value.Resolution,
                               DataResolution  = t.Value.Resolution
                           })
                          .ToList();

        return ErrorNumber.NoError;
    }

#endregion

    /// <summary>
    ///     The positions of a turn's reversals from the start of a capture of it: the last <see cref="LEAD_IN" /> of
    ///     the turn, the turn, and the first <see cref="OVERRUN" /> of it again
    /// </summary>
    static uint[] Around(uint[] positions)
    {
        List<uint> around = new(positions.Length + positions.Length / 4);

        around.AddRange(positions.Where(static p => p >= TURN - LEAD_IN).Select(static p => p - (TURN - LEAD_IN)));
        around.AddRange(positions.Select(static p => p + LEAD_IN));
        around.AddRange(positions.Where(static p => p < OVERRUN).Select(static p => p + TURN + LEAD_IN));

        return around.ToArray();
    }

    /// <summary>The intervals between consecutive positions, the first from 0</summary>
    static uint[] Deltas(IReadOnlyList<uint> positions)
    {
        uint[] deltas   = new uint[positions.Count];
        uint   previous = 0;

        for(int i = 0; i < positions.Count; i++)
        {
            deltas[i] = positions[i] - previous;
            previous  = positions[i];
        }

        return deltas;
    }
}