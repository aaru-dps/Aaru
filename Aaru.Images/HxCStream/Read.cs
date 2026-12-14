// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Read.cs
// Author(s)      : Rebecca Wallander <sakcheen+github@gmail.com>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Reads HxC Stream flux images.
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
// Copyright © 2011-2026 Rebecca Wallander
// ****************************************************************************/

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Aaru.CommonTypes.AaruMetadata;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Compression;
using Aaru.Flux;
using Aaru.Helpers;
using Aaru.Logging;
using Directory = System.IO.Directory;
using File = System.IO.File;

namespace Aaru.Images;

public sealed partial class HxCStream
{
#region IFluxImage Members

    /// <inheritdoc />
    public ErrorNumber Open(IFilter imageFilter)
    {
        _trackCaptures       = [];
        _trackFilePaths      = [];
        _mediaTags           = [];
        _dumpHardware        = null;
        _imageInfo.Heads     = 0;
        _imageInfo.Cylinders = 0;

        // Every file of a set is named by its prefix, then the track and the side, as Pauline names them
        // (trackNN.S.hxcstream); further captures of a track, as Aaru writes reads of a dump read again, have their
        // number after the side, which HxC's software does not look for
        Match own = Regex.Match(imageFilter.Filename, "^(?<prefix>.*?)" + TRACK_FILE_PATTERN, RegexOptions.IgnoreCase);

        if(!own.Success) return ErrorNumber.InvalidArgument;

        string prefix = own.Groups["prefix"].Value;
        Regex  name   = new("^" + Regex.Escape(prefix) + TRACK_FILE_PATTERN, RegexOptions.IgnoreCase);

        AaruLogging.Debug(MODULE_NAME, "Opening HxCStream image from file: {0}", imageFilter.Filename);
        AaruLogging.Debug(MODULE_NAME, "Prefix of the set: {0}",                 prefix);

        List<(int track, int head, int capture, string path)> files = [];

        foreach(string file in Directory.EnumerateFiles(imageFilter.ParentFolder))
        {
            Match match = name.Match(Path.GetFileName(file));

            if(!match.Success) continue;

            int track   = int.Parse(match.Groups["track"].Value, CultureInfo.InvariantCulture);
            int head    = int.Parse(match.Groups["head"].Value,  CultureInfo.InvariantCulture);
            int capture = match.Groups["capture"].Success
                              ? int.Parse(match.Groups["capture"].Value, CultureInfo.InvariantCulture)
                              : 0;

            // The same file name in another case
            if(files.Any(f => f.track == track && f.head == head && f.capture == capture)) continue;

            files.Add((track, head, capture, file));
        }

        // Further captures are read only with the first one of their track
        files.RemoveAll(f => f.capture > 0 &&
                             !files.Any(g => g.track == f.track && g.head == f.head && g.capture == 0));

        if(files.Count == 0) return ErrorNumber.NoData;

        files.Sort(static (x, y) => x.track != y.track ? x.track.CompareTo(y.track) :
                                    x.head  != y.head  ? x.head.CompareTo(y.head) : x.capture.CompareTo(y.capture));

        AaruLogging.Debug(MODULE_NAME, "Found {0} track files", files.Count);

        foreach((int track, int head, int capture, string path) in files)
        {
            byte[] fileData;

            try
            {
                fileData = File.ReadAllBytes(path);
            }
            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException)
            {
                AaruLogging.Exception(ex, "Could not read {0}", path);

                return ErrorNumber.InOutError;
            }

            AaruLogging.Debug(MODULE_NAME,
                              "Processing track file: {0} (track {1}, head {2}, capture {3}, {4} bytes)",
                              path,
                              track,
                              head,
                              capture,
                              fileData.Length);

            ErrorNumber error = ReadTrackFile(fileData, out TrackCapture trackCapture);

            if(error != ErrorNumber.NoError) return error;

            // A set dumped stepping twice, a 40-track disk in an 80-track drive, is named by the tracks of the disk;
            // the head was on every other one
            int step = trackCapture.metadata.TryGetValue("double_step", out string doubleStep) && doubleStep != "0"
                           ? 2
                           : 1;

            trackCapture.head    = (uint)head;
            trackCapture.track   = (ushort)(track * step);
            trackCapture.capture = (uint)capture;
            trackCapture.path    = path;

            _trackCaptures.Add(trackCapture);
            _trackFilePaths.Add(path);
        }

        // The captures of each track are numbered from 0 in the order of their files
        foreach(IGrouping<(uint head, ushort track), TrackCapture> group in
                _trackCaptures.GroupBy(static c => (c.head, c.track)))
        {
            uint number = 0;

            foreach(TrackCapture capture in group.OrderBy(static c => c.capture)) capture.capture = number++;
        }

        _imageInfo.Cylinders         = (uint)files.Max(static f => f.track) + 1;
        _imageInfo.Heads             = (uint)files.Max(static f => f.head)  + 1;
        _imageInfo.MetadataMediaType = MetadataMediaType.BlockMedia;

        _mediaTags[MediaTagType.Floppy_WriteProtection] =
            _trackCaptures.Any(static c => c.writeProtected) ? [1] : [0];

        SetMetadata();

        AaruLogging.Debug(MODULE_NAME, "Successfully processed all {0} track files", files.Count);

        return ErrorNumber.NoError;
    }

    /// <summary>
    ///     Reads a track file: its chunks, each holding metadata, flux and I/O samples, and checked by its CRC32. The
    ///     flux and the I/O samples of the chunks follow each other; the index pulses are where the index signal goes
    ///     active, as HxC's software takes them: at the first flux transition from there on.
    /// </summary>
    /// <param name="fileData">The file</param>
    /// <param name="capture">The capture it holds, but for its track, head and number</param>
    /// <returns>Error number</returns>
    ErrorNumber ReadTrackFile(byte[] fileData, out TrackCapture capture)
    {
        capture = null;

        uint                       samplePeriod = DEFAULT_RESOLUTION;
        List<uint>                 fluxPulses   = [];
        List<ushort>               ioStream     = [];
        Dictionary<string, string> metadata     = null;
        long                       fileOffset   = 0;

        while(fileOffset < fileData.Length)
        {
            if(fileData.Length - fileOffset < CHUNK_HEADER_SIZE + 4) return ErrorNumber.InvalidArgument;

            HxCStreamChunkHeader chunkHeader =
                Marshal.ByteArrayToStructureLittleEndian<HxCStreamChunkHeader>(fileData,
                                                                               (int)fileOffset,
                                                                               CHUNK_HEADER_SIZE);

            AaruLogging.Debug(MODULE_NAME,
                              "Chunk at offset {0}: size = {1}, packetNumber = {2}",
                              fileOffset,
                              chunkHeader.size,
                              chunkHeader.packetNumber);

            if(!_hxcStreamSignature.SequenceEqual(chunkHeader.signature)) return ErrorNumber.InvalidArgument;

            // A chunk holds at least its header and its CRC, and fits in the file
            if(chunkHeader.size < CHUNK_HEADER_SIZE + 4 || chunkHeader.size > fileData.Length - fileOffset)
                return ErrorNumber.InvalidArgument;

            uint storedCrc = BitConverter.ToUInt32(fileData, (int)(fileOffset + chunkHeader.size - 4));

            if(ChunkCrc32(fileData, (int)fileOffset, (int)chunkHeader.size - 4) != storedCrc)
            {
                AaruLogging.Error(MODULE_NAME, "CRC32 mismatch in chunk at offset {0}", fileOffset);

                return ErrorNumber.InvalidArgument;
            }

            long packetOffset = fileOffset + CHUNK_HEADER_SIZE;
            long chunkEnd     = fileOffset + chunkHeader.size - 4;

            while(packetOffset < chunkEnd)
            {
                if(chunkEnd - packetOffset < PACKET_HEADER_SIZE) return ErrorNumber.InvalidArgument;

                uint type        = BitConverter.ToUInt32(fileData, (int)packetOffset);
                uint payloadSize = BitConverter.ToUInt32(fileData, (int)packetOffset + 4);

                switch(type)
                {
                    case METADATA_ID:
                    {
                        if(payloadSize > chunkEnd - packetOffset - PACKET_HEADER_SIZE)
                            return ErrorNumber.InvalidArgument;

                        // A text, ended by a NUL and padded with them
                        string text = Encoding.UTF8.GetString(fileData,
                                                              (int)packetOffset + PACKET_HEADER_SIZE,
                                                              (int)payloadSize);

                        int end = text.IndexOf('\0');

                        if(end >= 0) text = text[..end];

                        Dictionary<string, string> fields = ParseMetadataText(text);

                        // As HxC's software, the last sample rate given counts; the rest is the first chunk's
                        if(fields.TryGetValue("sample_rate_hz", out string rate)                          &&
                           ulong.TryParse(rate, NumberStyles.None, CultureInfo.InvariantCulture, out ulong hz) &&
                           hz is > 0 and <= 1_000_000_000_000)
                            samplePeriod = (uint)((1_000_000_000_000 + hz / 2) / hz);

                        metadata ??= fields;

                        packetOffset += PACKET_HEADER_SIZE + payloadSize;

                        break;
                    }
                    case IO_STREAM_ID:
                    {
                        if(chunkEnd - packetOffset < IO_HEADER_SIZE) return ErrorNumber.InvalidArgument;

                        HxCStreamPackedIoHeader ioHeader =
                            Marshal.ByteArrayToStructureLittleEndian<HxCStreamPackedIoHeader>(fileData,
                                (int)packetOffset,
                                IO_HEADER_SIZE);

                        if(ioHeader.packedSize > chunkEnd - packetOffset - IO_HEADER_SIZE ||
                           ioHeader.payloadSize < ioHeader.packedSize + 8                    ||
                           ioHeader.payloadSize > chunkEnd - packetOffset - PACKET_HEADER_SIZE)
                            return ErrorNumber.InvalidArgument;

                        byte[] unpackedData = Unpack(fileData,
                                                     (int)packetOffset + IO_HEADER_SIZE,
                                                     ioHeader.packedSize,
                                                     ioHeader.unpackedSize);

                        if(unpackedData is null) return ErrorNumber.InvalidArgument;

                        for(int i = 0; i + 1 < unpackedData.Length; i += 2)
                            ioStream.Add(BitConverter.ToUInt16(unpackedData, i));

                        // HxC's software skips an I/O packet by its payload size
                        packetOffset += PACKET_HEADER_SIZE + ioHeader.payloadSize;

                        break;
                    }
                    case STREAM_ID:
                    {
                        if(chunkEnd - packetOffset < STREAM_HEADER_SIZE) return ErrorNumber.InvalidArgument;

                        HxCStreamPackedStreamHeader streamHeader =
                            Marshal.ByteArrayToStructureLittleEndian<HxCStreamPackedStreamHeader>(fileData,
                                (int)packetOffset,
                                STREAM_HEADER_SIZE);

                        if(streamHeader.packedSize > chunkEnd - packetOffset - STREAM_HEADER_SIZE)
                            return ErrorNumber.InvalidArgument;

                        byte[] unpackedData = Unpack(fileData,
                                                     (int)packetOffset + STREAM_HEADER_SIZE,
                                                     streamHeader.packedSize,
                                                     streamHeader.unpackedSize);

                        if(unpackedData is null) return ErrorNumber.InvalidArgument;

                        fluxPulses.AddRange(DecodeVariableLengthPulses(unpackedData, streamHeader.numberOfPulses));

                        // and a flux packet by its packed size
                        packetOffset += STREAM_HEADER_SIZE + streamHeader.packedSize;

                        break;
                    }
                    default:
                        AaruLogging.Error(MODULE_NAME, "Unknown packet type: 0x{0:X8}", type);

                        return ErrorNumber.InvalidArgument;
                }

                // Packets start at multiples of 4 bytes
                if(packetOffset % 4 != 0) packetOffset += 4 - packetOffset % 4;
            }

            fileOffset += chunkHeader.size;
        }

        AaruLogging.Debug(MODULE_NAME,
                          "Finished processing chunks. Total flux pulses: {0}, IO stream values: {1}",
                          fluxPulses.Count,
                          ioStream.Count);

        // The index pulses, where the index signal goes active (from the start too), at the first transition ending
        // there or later, as HxC's software takes them. One after the last transition is left out.
        List<uint> indexPositions = [];
        bool       writeProtected = ioStream.Count > 0 && (ioStream[0] & WRITE_PROTECT_SIGNAL) != 0;
        bool       oldIndex       = false;
        ulong      totalTicks     = 0;
        int        pulseIndex     = 0;

        for(int i = 0; i < ioStream.Count; i++)
        {
            bool index = (ioStream[i] & INDEX_SIGNAL) != 0;

            if(index && !oldIndex)
            {
                ulong targetTicks = (ulong)i * TICKS_PER_IO_SAMPLE;

                while(pulseIndex < fluxPulses.Count && totalTicks < targetTicks)
                    totalTicks += fluxPulses[pulseIndex++];

                if(pulseIndex < fluxPulses.Count) indexPositions.Add((uint)pulseIndex);

                // HxC's software takes the disk as write protected when the signal is active at an index pulse
                if((ioStream[i] & WRITE_PROTECT_SIGNAL) != 0) writeProtected = true;
            }

            oldIndex = index;
        }

        AaruLogging.Debug(MODULE_NAME, "Extracted {0} index positions from IO stream", indexPositions.Count);

        capture = new TrackCapture
        {
            resolution     = samplePeriod,
            fluxPulses     = fluxPulses.ToArray(),
            indexPositions = indexPositions.ToArray(),
            metadata       = metadata ?? [],
            writeProtected = writeProtected
        };

        return ErrorNumber.NoError;
    }

    /// <summary>Decompresses an LZ4 block of a packet</summary>
    /// <returns>The data, or <c>null</c> if it does not decompress to its size</returns>
    static byte[] Unpack(byte[] fileData, int offset, uint packedSize, uint unpackedSize)
    {
        if(unpackedSize > int.MaxValue) return null;

        byte[] packedData = new byte[packedSize];
        Array.Copy(fileData, offset, packedData, 0, packedSize);

        byte[] unpackedData = new byte[unpackedSize];

        return LZ4.DecodeBuffer(packedData, unpackedData) == unpackedSize ? unpackedData : null;
    }

    /// <summary>Finds the capture of a track</summary>
    TrackCapture FindCapture(uint head, ushort track, byte subTrack, uint captureIndex) =>
        subTrack != 0
            ? null
            : _trackCaptures?.Find(c => c.head == head && c.track == track && c.capture == captureIndex);

    /// <inheritdoc />
    public ErrorNumber CapturesLength(uint head, ushort track, byte subTrack, out uint length)
    {
        length = 0;

        if(_trackCaptures == null) return ErrorNumber.NotOpened;

        // File names hold no sub-tracks
        if(subTrack != 0) return ErrorNumber.OutOfRange;

        length = (uint)_trackCaptures.Count(c => c.head == head && c.track == track);

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadFluxIndexResolution(uint      head, ushort track, byte subTrack, uint captureIndex,
                                               out ulong resolution)
    {
        resolution = 0;

        TrackCapture capture = FindCapture(head, track, subTrack, captureIndex);

        if(capture == null) return ErrorNumber.OutOfRange;

        resolution = capture.resolution;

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
        ErrorNumber error = ReadFluxIndexResolution(head, track, subTrack, captureIndex, out indexResolution);
        dataResolution = indexResolution;

        return error;
    }

    /// <inheritdoc />
    public ErrorNumber ReadFluxCapture(uint       head,            ushort    track, byte subTrack, uint captureIndex,
                                       out ulong  indexResolution, out ulong dataResolution, out byte[] indexBuffer,
                                       out byte[] dataBuffer)
    {
        indexBuffer     = dataBuffer     = null;
        indexResolution = dataResolution = 0;

        ErrorNumber error =
            ReadFluxResolution(head, track, subTrack, captureIndex, out indexResolution, out dataResolution);

        if(error != ErrorNumber.NoError) return error;

        error = ReadFluxDataCapture(head, track, subTrack, captureIndex, out dataBuffer);

        if(error != ErrorNumber.NoError) return error;

        return ReadFluxIndexCapture(head, track, subTrack, captureIndex, out indexBuffer);
    }

    /// <inheritdoc />
    public ErrorNumber ReadFluxIndexCapture(uint       head, ushort track, byte subTrack, uint captureIndex,
                                            out byte[] buffer)
    {
        buffer = null;

        TrackCapture capture = FindCapture(head, track, subTrack, captureIndex);

        if(capture == null) return ErrorNumber.OutOfRange;

        // Each index pulse at the end of the transition it was found at, counted from the one before
        List<uint> deltas        = [];
        ulong      ticks         = 0;
        ulong      previousTicks = 0;
        uint       pulse         = 0;

        foreach(uint indexPos in capture.indexPositions)
        {
            for(; pulse < indexPos && pulse < capture.fluxPulses.Length; pulse++) ticks += capture.fluxPulses[pulse];

            deltas.Add((uint)(ticks - previousTicks));
            previousTicks = ticks;
        }

        buffer = FluxCodec.Encode(deltas);

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadFluxDataCapture(uint head, ushort track, byte subTrack, uint captureIndex, out byte[] buffer)
    {
        buffer = null;

        TrackCapture capture = FindCapture(head, track, subTrack, captureIndex);

        if(capture == null) return ErrorNumber.OutOfRange;

        buffer = FluxCodec.Encode(capture.fluxPulses);

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber SubTrackLength(uint head, ushort track, out byte length)
    {
        length = 0;

        if(_trackCaptures == null) return ErrorNumber.NotOpened;

        // File names hold no sub-tracks
        if(!_trackCaptures.Any(c => c.head == head && c.track == track)) return ErrorNumber.OutOfRange;

        length = 1;

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber GetAllFluxCaptures(out List<FluxCapture> captures)
    {
        captures = [];

        if(_trackCaptures is null) return ErrorNumber.NoError;

        foreach(TrackCapture trackCapture in _trackCaptures.OrderBy(static c => c.track)
                                                           .ThenBy(static c => c.head)
                                                           .ThenBy(static c => c.capture))
        {
            captures.Add(new FluxCapture
            {
                Head            = trackCapture.head,
                Track           = trackCapture.track,
                SubTrack        = 0,
                CaptureIndex    = trackCapture.capture,
                IndexResolution = trackCapture.resolution,
                DataResolution  = trackCapture.resolution
            });
        }

        return ErrorNumber.NoError;
    }

#endregion

    /// <summary>
    ///     What the metadata of the set says: the dump's name, comments, operator and drive from the first file, when
    ///     the tracks were dumped from all of them, and the device that dumped them: Pauline, unless the metadata
    ///     names other software
    /// </summary>
    void SetMetadata()
    {
        Dictionary<string, string> first = _trackCaptures[0].metadata;

        ApplyMetadata(first, ref _imageInfo);

        _imageInfo.CreationTime         = DateTime.MinValue;
        _imageInfo.LastModificationTime = DateTime.MinValue;

        foreach(TrackCapture capture in _trackCaptures)
        {
            if(!capture.metadata.TryGetValue("current_time", out string time) ||
               !DateTime.TryParseExact(time,
                                       "yyyy-MM-dd HH:mm:ss",
                                       CultureInfo.InvariantCulture,
                                       DateTimeStyles.AssumeLocal,
                                       out DateTime dumped))
                continue;

            if(_imageInfo.CreationTime == DateTime.MinValue || dumped < _imageInfo.CreationTime)
                _imageInfo.CreationTime = dumped;

            if(dumped > _imageInfo.LastModificationTime) _imageInfo.LastModificationTime = dumped;
        }

        if(first.ContainsKey("software_name")) return;

        first.TryGetValue("sample_rate_hz", out string rate);

        _dumpHardware =
        [
            new DumpHardware
            {
                Model = "Pauline",
                Software = new Software
                {
                    Name    = "Pauline",
                    Version = _imageInfo.ApplicationVersion
                },
                SampleClock = ulong.TryParse(rate, NumberStyles.None, CultureInfo.InvariantCulture, out ulong hz)
                                  ? (ulong?)hz
                                  : null,
                Tracks = TrackExtent.FromTracks(_trackCaptures.Select(static c => (c.head, c.track, (byte)0)))
            }
        ];
    }
}