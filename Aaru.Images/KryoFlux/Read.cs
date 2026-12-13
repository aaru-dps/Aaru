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
//     Reads KryoFlux STREAM images.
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
using System.Text.RegularExpressions;
using Aaru.CommonTypes.AaruMetadata;
using Directory = System.IO.Directory;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Helpers;
using Aaru.Logging;
using Aaru.CommonTypes;

namespace Aaru.Images;

public sealed partial class KryoFlux
{
    /// <inheritdoc />
    public ErrorNumber Open(IFilter imageFilter)
    {
        Stream stream = imageFilter.GetDataForkStream();
        stream.Seek(0, SeekOrigin.Begin);

        if(stream.Length < Marshal.SizeOf<OobBlock>()) return ErrorNumber.InvalidArgument;

        var hdr = new byte[Marshal.SizeOf<OobBlock>()];
        stream.EnsureRead(hdr, 0, Marshal.SizeOf<OobBlock>());

        OobBlock header = Marshal.ByteArrayToStructureLittleEndian<OobBlock>(hdr);

        stream.Seek(-Marshal.SizeOf<OobBlock>(), SeekOrigin.End);

        hdr = new byte[Marshal.SizeOf<OobBlock>()];
        stream.EnsureRead(hdr, 0, Marshal.SizeOf<OobBlock>());

        OobBlock footer = Marshal.ByteArrayToStructureLittleEndian<OobBlock>(hdr);

        if(header.blockId   != BlockIds.Oob    ||
           header.blockType != OobTypes.KFInfo ||
           footer.blockId   != BlockIds.Oob    ||
           footer.blockType != OobTypes.EOF    ||
           footer.length    != 0x0D0D)
            return ErrorNumber.InvalidArgument;

        _tracks        = new SortedDictionary<byte, IFilter>();
        _trackCaptures = [];
        _kfInfo        = [];
        _damaged       = [];

        // Every track file of the set: the name ends in two digits of the track the head was on and one of the head.
        // Which tracks were dumped (every one, or every other one of a 40-track disk in an 80-track drive) is what the
        // files say, not a guess. A set may be compressed file by file: each goes through the filter it needs.
        string prefix = imageFilter.Filename[..^8];
        string folder = Directory.Exists(Path.Combine(imageFilter.ParentFolder, prefix))
                            ? Path.Combine(imageFilter.ParentFolder, prefix)
                            : imageFilter.ParentFolder;

        Regex name = new($"^{(folder == imageFilter.ParentFolder ? Regex.Escape(prefix) : "")}" +
                         "(?<track>\\d{2})\\.(?<head>[01])\\.raw(\\.(gz|lz|xz|bz2|zst|zstd))?$",
                         RegexOptions.IgnoreCase);

        List<(int track, int head, string path)> files = [];

        foreach(string file in Directory.EnumerateFiles(folder))
        {
            Match match = name.Match(Path.GetFileName(file));

            if(!match.Success) continue;

            int track = int.Parse(match.Groups["track"].Value);
            int head  = int.Parse(match.Groups["head"].Value);

            // The same track, compressed and not: the first found is taken
            if(files.Any(f => f.track == track && f.head == head)) continue;

            files.Add((track, head, file));
        }

        files.Sort(static (x, y) => x.track != y.track ? x.track.CompareTo(y.track) : x.head.CompareTo(y.head));

        _imageInfo.CreationTime         = DateTime.MaxValue;
        _imageInfo.LastModificationTime = DateTime.MinValue;

        foreach((int track, int head, string path) in files)
        {
            // Through the filter its compression needs
            IFilter trackFilter = PluginRegister.Singleton.GetFilter(path);

            if(trackFilter is null) return ErrorNumber.InvalidArgument;

            ErrorNumber processError = ProcessTrackFile(path, (uint)head, (ushort)track, trackFilter);

            if(processError != ErrorNumber.NoError) return processError;

            _tracks[(byte)(track * 2 + head)] = trackFilter;
        }

        if(files.Count == 0) return ErrorNumber.InvalidArgument;

        StreamFiles = files.Select(static f => f.path).ToList();

        SetName = folder == imageFilter.ParentFolder
                      ? prefix + "*.raw"
                      : Path.Combine(Path.GetFileName(folder), "*.raw");

        // The tracks of the medium: every position dumped, but for a 40-track disk read in an 80-track drive, where
        // only every other one is
        int[] positions = files.Select(static f => f.track).Distinct().Order().ToArray();
        bool  doubled   = positions.Length > 1 && positions.All(static t => t % 2 == 0);

        _imageInfo.Heads             = (uint)files.Max(static f => f.head) + 1;
        _imageInfo.MetadataMediaType = MetadataMediaType.BlockMedia;

        SetGeometry(positions, doubled);

        SetMetadata();

        // The device read every track it captured
        if(DumpHardware is { Count: > 0 } && GetAllFluxCaptures(out List<FluxCapture> captures) == ErrorNumber.NoError)
        {
            List<TrackExtent> read = TrackExtent.FromTracks(captures.Select(static c => (c.Head, c.Track, c.SubTrack)));

            foreach(DumpHardware hardware in DumpHardware) hardware.Tracks = read;
        }

        return ErrorNumber.NoError;
    }

    ErrorNumber ProcessTrackFile(string trackfile, uint head, ushort track, IFilter trackFilter)
    {
        AaruLogging.Debug(MODULE_NAME, "Processing track file: {0} (head {1}, track {2})", trackfile, head, track);

        Stream trackStream = trackFilter.GetDataForkStream();
        trackStream.Seek(0, SeekOrigin.Begin);

        byte[] fileData = new byte[trackStream.Length];
        trackStream.EnsureRead(fileData, 0, (int)trackStream.Length);

        int fileSize = fileData.Length;

        List<uint> fluxPulses = [];

        // Stream position of the byte after each flux transition, to place the index pulses among them
        List<uint> fluxEnds = [];

        uint cellAccumulator = 0;
        int  streamOfs       = 0;
        uint streamPos       = 0;

        double sck = SCK;
        double ick = ICK;

        List<(uint streamPosition, uint sampleCounter, uint indexCounter)> indexEvents = [];
        List<string>                                                       problems    = [];

        int oobHeaderSize = Marshal.SizeOf<OobBlock>();

        while(streamOfs < fileSize)
        {
            byte curOp = fileData[streamOfs];
            int  curOpLen;

            if(curOp == (byte)BlockIds.Oob)
            {
                if(fileSize - streamOfs < oobHeaderSize) return ErrorNumber.InvalidArgument;

                byte[] oobBytes = new byte[oobHeaderSize];
                Array.Copy(fileData, streamOfs, oobBytes, 0, oobHeaderSize);
                OobBlock oobBlk = Marshal.ByteArrayToStructureLittleEndian<OobBlock>(oobBytes);

                if(oobBlk.blockType == OobTypes.EOF) break;

                curOpLen = oobHeaderSize + oobBlk.length;

                if(fileSize - streamOfs < curOpLen) return ErrorNumber.InvalidArgument;

                int oobDataStart = streamOfs + oobHeaderSize;

                switch(oobBlk.blockType)
                {
                    case OobTypes.KFInfo:
                    {
                        byte[] kfinfo = new byte[oobBlk.length];
                        Array.Copy(fileData, oobDataStart, kfinfo, 0, oobBlk.length);

                        foreach(string[] kvp in StringHandlers.CToString(kfinfo)
                                                              .Split([','], StringSplitOptions.RemoveEmptyEntries)
                                                              .Select(static line => line.Split('='))
                                                              .Where(static kvp => kvp.Length == 2))
                        {
                            string key   = kvp[0].Trim();
                            string value = kvp[1].Trim();

                            AaruLogging.Debug(MODULE_NAME, "\"{0}\" = \"{1}\"", key, value);

                            // The first file's are the set's; a time changes from file to file
                            if(key is HOST_DATE or HOST_TIME)
                                _kfInfo[$"{key}#{track}.{head}"] = value;
                            else
                                _kfInfo.TryAdd(key, value);

                            switch(key)
                            {
                                case KF_SCK:
                                    if(double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture,
                                                       out double parsedSck))
                                        sck = parsedSck;

                                    break;
                                case KF_ICK:
                                    if(double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture,
                                                       out double parsedIck))
                                        ick = parsedIck;

                                    break;
                            }
                        }

                        break;
                    }
                    case OobTypes.StreamInfo:
                    {
                        if(oobDataStart + Marshal.SizeOf<OobStreamRead>() > fileSize) break;

                        byte[] streamReadBytes = new byte[Marshal.SizeOf<OobStreamRead>()];
                        Array.Copy(fileData, oobDataStart, streamReadBytes, 0, Marshal.SizeOf<OobStreamRead>());

                        OobStreamRead oobStreamRead =
                            Marshal.ByteArrayToStructureLittleEndian<OobStreamRead>(streamReadBytes);

                        // Where the device says the stream is, against the stream bytes actually read
                        if(oobStreamRead.streamPosition != streamPos)
                        {
                            problems.Add(string.Format(Localization.KryoFlux_stream_says_byte_0_but_1_were_read,
                                                       oobStreamRead.streamPosition,
                                                       streamPos));
                        }

                        break;
                    }
                    case OobTypes.Index:
                    {
                        if(oobDataStart + Marshal.SizeOf<OobIndex>() > fileSize) break;

                        byte[] indexBytes = new byte[Marshal.SizeOf<OobIndex>()];
                        Array.Copy(fileData, oobDataStart, indexBytes, 0, Marshal.SizeOf<OobIndex>());

                        OobIndex oobIndex = Marshal.ByteArrayToStructureLittleEndian<OobIndex>(indexBytes);

                        indexEvents.Add((oobIndex.streamPosition, oobIndex.timer, oobIndex.sysTime));

                        break;
                    }
                    case OobTypes.StreamEnd:
                    {
                        if(oobDataStart + Marshal.SizeOf<OobStreamEnd>() > fileSize) break;

                        byte[] streamEndBytes = new byte[Marshal.SizeOf<OobStreamEnd>()];
                        Array.Copy(fileData, oobDataStart, streamEndBytes, 0, Marshal.SizeOf<OobStreamEnd>());

                        OobStreamEnd oobStreamEnd =
                            Marshal.ByteArrayToStructureLittleEndian<OobStreamEnd>(streamEndBytes);

                        if(oobStreamEnd.streamPosition != streamPos)
                        {
                            problems.Add(string.Format(Localization.KryoFlux_stream_says_byte_0_but_1_were_read,
                                                       oobStreamEnd.streamPosition,
                                                       streamPos));
                        }

                        switch(oobStreamEnd.result)
                        {
                            case STREAM_END_OK:
                                break;
                            case STREAM_END_BUFFERING:
                                problems.Add(Localization.KryoFlux_device_could_not_send_flux_fast_enough);

                                break;
                            case STREAM_END_NO_INDEX:
                                problems.Add(Localization.KryoFlux_device_found_no_index);

                                break;
                            default:
                                problems.Add(string.Format(Localization.KryoFlux_stream_ended_with_error_0,
                                                           oobStreamEnd.result));

                                break;
                        }

                        break;
                    }
                }

                streamOfs += curOpLen;

                continue;
            }

            // Non-OOB: determine operation length and decode flux data
            bool newCell = false;

            switch(curOp)
            {
                case (byte)BlockIds.Nop1:
                    curOpLen = 1;

                    break;
                case (byte)BlockIds.Nop2:
                    curOpLen = 2;

                    break;
                case (byte)BlockIds.Nop3:
                    curOpLen = 3;

                    break;
                case (byte)BlockIds.Ovl16:
                    curOpLen        =  1;
                    cellAccumulator += 0x10000;

                    break;
                case (byte)BlockIds.Flux3:
                    if(streamOfs + 2 >= fileSize) return ErrorNumber.InvalidArgument;

                    curOpLen        =  3;
                    cellAccumulator += (uint)(fileData[streamOfs + 1] << 8 | fileData[streamOfs + 2]);
                    newCell         =  true;

                    break;
                default:
                    if(curOp >= 0x0E)
                    {
                        curOpLen        =  1;
                        cellAccumulator += curOp;
                        newCell         =  true;
                    }
                    else if((curOp & 0xF8) == 0)
                    {
                        if(streamOfs + 1 >= fileSize) return ErrorNumber.InvalidArgument;

                        curOpLen        =  2;
                        cellAccumulator += (uint)curOp << 8 | fileData[streamOfs + 1];
                        newCell         =  true;
                    }
                    else
                        return ErrorNumber.InvalidArgument;

                    break;
            }

            if(fileSize - streamOfs < curOpLen) return ErrorNumber.InvalidArgument;

            streamPos += (uint)curOpLen;
            streamOfs += curOpLen;

            if(!newCell) continue;

            fluxPulses.Add(cellAccumulator);
            fluxEnds.Add(streamPos);
            cellAccumulator = 0;
        }

        // Each index pulse falls during the first flux transition whose bytes end past its stream position: it is the
        // time of the transition before that one, plus the samples the device counted since it
        ulong[] indexTicks = new ulong[indexEvents.Count];
        ulong   elapsed    = 0;
        int     flux       = 0;

        for(int k = 0; k < indexEvents.Count; k++)
        {
            while(flux < fluxPulses.Count && fluxEnds[flux] <= indexEvents[k].streamPosition)
                elapsed += fluxPulses[flux++];

            indexTicks[k] = elapsed + indexEvents[k].sampleCounter;
        }

        // The index clock counts the same revolutions: both must agree
        for(int k = 1; k < indexEvents.Count; k++)
        {
            double bySamples = (indexTicks[k] - indexTicks[k - 1]) / sck;
            double byIndex   = (uint)(indexEvents[k].indexCounter - indexEvents[k - 1].indexCounter) / ick;

            if(bySamples <= 0 || Math.Abs(bySamples - byIndex) / bySamples <= INDEX_CLOCK_TOLERANCE) continue;

            problems.Add(string.Format(Localization.KryoFlux_revolution_0_is_1_ms_by_samples_and_2_ms_by_index_clock,
                                       k,
                                       bySamples * 1000,
                                       byIndex   * 1000));
        }

        ulong resolution = CalculateResolution(sck);

        AaruLogging.Debug(MODULE_NAME,
                          "Decoded {0} flux pulses, {1} index signals, resolution {2} ps",
                          fluxPulses.Count,
                          indexTicks.Length,
                          resolution);

        if(problems.Count > 0)
        {
            _damaged.Add((head, track, problems));

            foreach(string problem in problems)
                AaruLogging.Error(Localization.KryoFlux_track_0_head_1_2, track, head, problem);
        }

        _trackCaptures.Add(new TrackCapture
        {
            head       = head,
            track      = track,
            resolution = resolution,
            fluxPulses = fluxPulses.ToArray(),
            indexTicks = indexTicks
        });

        return ErrorNumber.NoError;
    }

#region IFluxImage Members

    /// <inheritdoc />
    public ErrorNumber CapturesLength(uint head, ushort track, byte subTrack, out uint length)
    {
        length = 0;

        if(_trackCaptures == null) return ErrorNumber.NotOpened;

        // KryoFlux doesn't support subtracks - only subTrack 0 is valid
        if(subTrack != 0) return ErrorNumber.OutOfRange;

        // KryoFlux has one file per track/head, which results in exactly one capture
        bool hasCapture = _trackCaptures.Any(c => c.head == head && c.track == track);

        length = hasCapture ? 1u : 0u;

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadFluxIndexResolution(uint      head, ushort track, byte subTrack, uint captureIndex,
                                               out ulong resolution)
    {
        resolution = 0;

        // KryoFlux doesn't support subtracks - only subTrack 0 is valid
        if(subTrack != 0) return ErrorNumber.OutOfRange;

        // KryoFlux has one file per track/head, which results in exactly one capture (captureIndex 0)
        if(captureIndex != 0) return ErrorNumber.OutOfRange;

        TrackCapture capture = _trackCaptures.Find(c => c.head == head && c.track == track);

        if(capture == null) return ErrorNumber.OutOfRange;

        resolution = capture.resolution;

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadFluxDataResolution(uint      head, ushort track, byte subTrack, uint captureIndex,
                                              out ulong resolution)
    {
        resolution = 0;

        // KryoFlux doesn't support subtracks - only subTrack 0 is valid
        if(subTrack != 0) return ErrorNumber.OutOfRange;

        // KryoFlux has one file per track/head, which results in exactly one capture (captureIndex 0)
        if(captureIndex != 0) return ErrorNumber.OutOfRange;

        TrackCapture capture = _trackCaptures.Find(c => c.head == head && c.track == track);

        if(capture == null) return ErrorNumber.OutOfRange;

        resolution = capture.resolution;

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadFluxResolution(uint      head,            ushort    track, byte subTrack, uint captureIndex,
                                          out ulong indexResolution, out ulong dataResolution)
    {
        indexResolution = dataResolution = 0;

        // KryoFlux doesn't support subtracks - only subTrack 0 is valid
        if(subTrack != 0) return ErrorNumber.OutOfRange;

        // KryoFlux has one file per track/head, which results in exactly one capture (captureIndex 0)
        if(captureIndex != 0) return ErrorNumber.OutOfRange;

        TrackCapture capture = _trackCaptures.Find(c => c.head == head && c.track == track);

        if(capture == null) return ErrorNumber.OutOfRange;

        indexResolution = dataResolution = capture.resolution;

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadFluxCapture(uint       head,            ushort    track, byte subTrack, uint captureIndex,
                                       out ulong  indexResolution, out ulong dataResolution, out byte[] indexBuffer,
                                       out byte[] dataBuffer)
    {
        indexBuffer     = dataBuffer     = null;
        indexResolution = dataResolution = 0;

        // KryoFlux doesn't support subtracks - only subTrack 0 is valid
        if(subTrack != 0) return ErrorNumber.OutOfRange;

        // KryoFlux has one file per track/head, which results in exactly one capture (captureIndex 0)
        if(captureIndex != 0) return ErrorNumber.OutOfRange;

        ErrorNumber error =
            ReadFluxResolution(head, track, subTrack, captureIndex, out indexResolution, out dataResolution);

        if(error != ErrorNumber.NoError) return error;

        error = ReadFluxDataCapture(head, track, subTrack, captureIndex, out dataBuffer);

        if(error != ErrorNumber.NoError) return error;

        error = ReadFluxIndexCapture(head, track, subTrack, captureIndex, out indexBuffer);

        return error;
    }

    /// <inheritdoc />
    public ErrorNumber ReadFluxIndexCapture(uint       head, ushort track, byte subTrack, uint captureIndex,
                                            out byte[] buffer)
    {
        buffer = null;

        // KryoFlux doesn't support subtracks - only subTrack 0 is valid
        if(subTrack != 0) return ErrorNumber.OutOfRange;

        // KryoFlux has one file per track/head, which results in exactly one capture (captureIndex 0)
        if(captureIndex != 0) return ErrorNumber.OutOfRange;

        TrackCapture capture = _trackCaptures.Find(c => c.head == head && c.track == track);

        if(capture == null) return ErrorNumber.OutOfRange;

        var   tmpBuffer = new List<byte>();
        ulong previous  = 0;

        // From the start of the capture to the first index pulse, then from each to the next
        foreach(ulong ticks in capture.indexTicks)
        {
            tmpBuffer.AddRange(UInt32ToFluxRepresentation((uint)(ticks - previous)));
            previous = ticks;
        }

        buffer = tmpBuffer.ToArray();

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadFluxDataCapture(uint head, ushort track, byte subTrack, uint captureIndex, out byte[] buffer)
    {
        buffer = null;

        // KryoFlux doesn't support subtracks - only subTrack 0 is valid
        if(subTrack != 0) return ErrorNumber.OutOfRange;

        // KryoFlux has one file per track/head, which results in exactly one capture (captureIndex 0)
        if(captureIndex != 0) return ErrorNumber.OutOfRange;

        TrackCapture capture = _trackCaptures.Find(c => c.head == head && c.track == track);

        if(capture == null) return ErrorNumber.OutOfRange;

        // Each pulse is written as a byte of 255 per whole 255 ticks it holds, then a byte with the rest. Sized first
        // and filled in place: a capture of dozens of revolutions holds millions of pulses, and an array for each is
        // slow.
        long length = 0;

        foreach(uint pulse in capture.fluxPulses) length += pulse / 255 + 1;

        buffer = new byte[length];

        long at = 0;

        foreach(uint pulse in capture.fluxPulses)
        {
            uint over = pulse / 255;

            if(over > 0)
            {
                Array.Fill(buffer, (byte)255, (int)at, (int)over);
                at += over;
            }

            buffer[at++] = (byte)(pulse % 255);
        }

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber SubTrackLength(uint head, ushort track, out byte length)
    {
        length = 0;

        if(_trackCaptures == null) return ErrorNumber.NotOpened;

        // KryoFlux doesn't support subtracks - filenames only contain cylinder and head
        // Check if any captures exist for this track
        List<TrackCapture> captures = _trackCaptures.FindAll(c => c.head == head && c.track == track);

        if(captures.Count <= 0) return ErrorNumber.OutOfRange;

        // Always return 1 since KryoFlux doesn't support subtracks
        length = 1;

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber GetAllFluxCaptures(out List<FluxCapture> captures)
    {
        captures = [];

        if(_trackCaptures is { Count: > 0 })
        {
            // Group captures by head/track to assign capture indices
            // Note: KryoFlux doesn't support subtracks, so subTrack is always 0
            var grouped = _trackCaptures.GroupBy(c => new
                                         {
                                             c.head,
                                             c.track
                                         })
                                        .ToList();

            foreach(var group in grouped)
            {
                uint captureIndex = 0;

                foreach(TrackCapture trackCapture in group)
                {
                    captures.Add(new FluxCapture
                    {
                        Head            = trackCapture.head,
                        Track           = trackCapture.track,
                        SubTrack        = 0, // KryoFlux doesn't support subtracks
                        CaptureIndex    = captureIndex++,
                        IndexResolution = trackCapture.resolution,
                        DataResolution  = trackCapture.resolution
                    });
                }
            }
        }

        return ErrorNumber.NoError;
    }

#endregion
}