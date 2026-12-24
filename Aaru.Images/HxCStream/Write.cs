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
//     Writes HxC Stream flux images.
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
using System.Text;
using System.Text.RegularExpressions;
using Aaru.CommonTypes;
using Aaru.CommonTypes.AaruMetadata;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;
using Aaru.Compression;
using Aaru.Flux;
using Aaru.Logging;
using Directory = System.IO.Directory;
using File = System.IO.File;

namespace Aaru.Images;

public sealed partial class HxCStream
{
#region IWritableFluxImage Members

    /// <inheritdoc />
    public bool Create(string path,            MediaType mediaType, Dictionary<string, string> options, ulong sectors,
                       uint   negativeSectors, uint      overflowSectors, uint sectorSize)
    {
        // The path given is the prefix of the files of the set, its .hxcstream extension and any track and side it
        // already ends in left out. A folder gets Pauline's own prefix, "track".
        string folder = path;
        string name   = "";

        if(!Directory.Exists(path))
        {
            folder = Path.GetDirectoryName(path) ?? "";
            name   = Path.GetFileName(path);

            if(name.EndsWith(".hxcstream", StringComparison.OrdinalIgnoreCase)) name = name[..^10];

            name = Regex.Replace(name, @"\d{2,3}\.[01]$", "");
        }

        if(name.Length == 0) name = "track";

        try
        {
            if(folder.Length > 0) Directory.CreateDirectory(folder);
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException)
        {
            ErrorMessage = string.Format(Localization.Could_not_create_new_image_file_exception_0, ex.Message);
            AaruLogging.Exception(ex, Localization.Could_not_create_new_image_file_exception_0, ex.Message);

            return false;
        }

        _writingPrefix   = Path.Combine(folder, name);
        _capturesToWrite = [];
        _writingInfo     = new ImageInfo();
        _writingHardware = null;

        IsWriting    = true;
        ErrorMessage = null;

        return true;
    }

    /// <inheritdoc />
    /// <remarks>
    ///     A file holds one capture per track and side, as Pauline writes them; further captures of a track, as dumps
    ///     read again, go in files with the capture number after the side, which HxC's software does not read. Flux
    ///     taken at 25 or 50 MHz, Pauline's sample rates, is kept as it is; flux taken with other clocks is converted
    ///     to 50 MHz, the nearest sample to each transition and index pulse. Index pulses are kept to the I/O sample,
    ///     16 samples. Transitions in the same sample are merged: Pauline's value of 0 is no transition.
    /// </remarks>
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
            ErrorMessage = Localization.HxCStream_flux_resolution_cannot_be_zero;

            return ErrorNumber.InvalidArgument;
        }

        if(track > MAX_FILE_TRACK * 2 || head > 1 || subTrack != 0)
        {
            ErrorMessage = string.Format(Localization.HxCStream_cannot_store_track_0_head_1_sub_track_2,
                                         track,
                                         head,
                                         subTrack);

            return ErrorNumber.NotSupported;
        }

        ulong resolution = dataResolution is DEFAULT_RESOLUTION or HIGH_RESOLUTION ? dataResolution : HIGH_RESOLUTION;

        ulong[] flux    = ToSampleTimes(dataBuffer  ?? [], dataResolution,  resolution);
        ulong[] indexes = ToSampleTimes(indexBuffer ?? [], indexResolution, resolution);

        CaptureToWrite capture = LayOutCapture(flux, indexes);

        if(capture.Chunks is null)
        {
            ErrorMessage = Localization.HxCStream_could_not_compress_the_flux;

            return ErrorNumber.InvalidArgument;
        }

        capture.Resolution = (uint)resolution;
        capture.Written    = DateTime.Now;

        _capturesToWrite[(track, head, captureIndex)] = capture;

        ErrorMessage = null;

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber WriteFluxIndexCapture(ulong resolution, byte[] index, uint head, ushort track, byte subTrack,
                                             uint  captureIndex) => ErrorNumber.NotImplemented;

    /// <inheritdoc />
    public ErrorNumber WriteFluxDataCapture(ulong resolution, byte[] data, uint head, ushort track, byte subTrack,
                                            uint  captureIndex) => ErrorNumber.NotImplemented;

    /// <inheritdoc />
    public bool Close()
    {
        if(!IsWriting)
        {
            ErrorMessage = Localization.Image_is_not_opened_for_writing;

            return false;
        }

        // A 40-track disk read in an 80-track drive, the head on every other track, is written as Pauline dumps it
        // stepping twice: named by the tracks of the disk
        ushort[] positions = _capturesToWrite.Keys.Select(static k => k.track).Distinct().Order().ToArray();
        int      step      = positions.Length > 1 && positions.All(static t => t % 2 == 0) ? 2 : 1;

        if(positions.Any(t => t / step > MAX_FILE_TRACK))
        {
            ushort track = positions.Last();

            ErrorMessage = string.Format(Localization.HxCStream_cannot_store_track_0_head_1_sub_track_2, track, 0, 0);

            return false;
        }

        SetInfo set = new()
        {
            Step       = step,
            FirstTrack = positions.Length > 0 ? positions[0]  / step : 0,
            LastTrack  = positions.Length > 0 ? positions[^1] / step : 0,
            FirstSide  = _capturesToWrite.Count > 0 ? _capturesToWrite.Keys.Min(static k => k.head) : 0,
            LastSide   = _capturesToWrite.Count > 0 ? _capturesToWrite.Keys.Max(static k => k.head) : 0
        };

        foreach(KeyValuePair<(ushort track, uint head, uint capture), CaptureToWrite> capture in _capturesToWrite)
        {
            int    fileTrack = capture.Key.track / step;
            string name      = $"{_writingPrefix}{fileTrack:D2}.{capture.Key.head}";
            string path      = capture.Key.capture == 0
                                   ? $"{name}.hxcstream"
                                   : $"{name}.{capture.Key.capture}.hxcstream";

            byte[] file = TrackFile(capture.Value, set, fileTrack, capture.Key.head);

            if(file is null)
            {
                ErrorMessage = Localization.HxCStream_could_not_compress_the_flux;

                return false;
            }

            try
            {
                File.WriteAllBytes(path, file);
            }
            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException)
            {
                ErrorMessage = string.Format(Localization.HxCStream_could_not_write_0_1, path, ex.Message);
                AaruLogging.Exception(ex, Localization.HxCStream_could_not_write_0_1, path, ex.Message);

                return false;
            }
        }

        _capturesToWrite = null;
        IsWriting        = false;
        ErrorMessage     = null;

        return true;
    }

    /// <inheritdoc />
    public bool SetImageInfo(ImageInfo imageInfo)
    {
        // The dump's name, comments, operator and drive go in the metadata of every chunk
        _writingInfo = imageInfo;

        return true;
    }

    /// <inheritdoc />
    public bool SetDumpHardware(List<DumpHardware> dumpHardware)
    {
        _writingHardware = dumpHardware;

        // Only a Pauline's software version is kept, in the metadata
        return PaulineHardware() is not null;
    }

    /// <inheritdoc />
    public bool SetMetadata(Metadata metadata) => false;

#endregion

    /// <summary>
    ///     Gets when each interval of a stream ends, since the capture start, in samples of the resolution written.
    ///     Converted from the sum of the intervals, so rounding errors do not add up.
    /// </summary>
    static ulong[] ToSampleTimes(byte[] stream, ulong from, ulong to)
    {
        uint[]  ticks = FluxCodec.Decode(stream);
        ulong[] times = new ulong[ticks.Length];
        UInt128 sum   = 0;

        for(int i = 0; i < ticks.Length; i++)
        {
            sum += ticks[i];

            times[i] = from == to ? (ulong)sum : (ulong)((sum * from + to / 2) / to);
        }

        return times;
    }

    /// <summary>
    ///     Lays out a capture as Pauline cuts it: chunks of <see cref="IO_SAMPLES_PER_CHUNK" /> I/O samples, each with
    ///     the flux transitions that end in it, compressed. The I/O samples last up to the last transition or index
    ///     pulse.
    /// </summary>
    /// <param name="flux">When each transition happens, in samples since the capture start</param>
    /// <param name="indexes">When each index pulse happens, in samples since the capture start</param>
    /// <returns>The capture laid out, its chunks <c>null</c> if they could not be compressed</returns>
    static CaptureToWrite LayOutCapture(ulong[] flux, ulong[] indexes)
    {
        List<List<byte>> chunkBytes = [];
        List<uint>       pulses     = [];
        List<ulong>      lastTimes  = [];
        ulong            last       = 0;

        foreach(ulong time in flux)
        {
            // Transitions in the same sample as the one before are merged with it: a value of 0 is no transition
            if(time <= last) continue;

            int chunk = (int)(time / TICKS_PER_IO_SAMPLE / IO_SAMPLES_PER_CHUNK);

            while(chunkBytes.Count <= chunk)
            {
                chunkBytes.Add([]);
                pulses.Add(0);
                lastTimes.Add(lastTimes.Count > 0 ? lastTimes[^1] : 0);
            }

            EncodePulse((uint)Math.Min(time - last, MAX_FLUX_VALUE), chunkBytes[chunk]);
            pulses[chunk]++;

            for(int c = chunk; c < lastTimes.Count; c++) lastTimes[c] = time;

            last = time;
        }

        // Each index pulse is told by the I/O sample it starts in; two in the same or the next sample cannot be told
        // apart, the later is left out
        List<ulong> indexSamples = [];

        foreach(ulong sample in indexes.Select(static t => t / TICKS_PER_IO_SAMPLE))
        {
            if(indexSamples.Count == 0 || sample >= indexSamples[^1] + 2) indexSamples.Add(sample);
        }

        ulong ioSamples = Math.Max(last / TICKS_PER_IO_SAMPLE + 1, indexSamples.Count > 0 ? indexSamples[^1] + 1 : 1);
        int   chunks    = (int)((ioSamples + IO_SAMPLES_PER_CHUNK - 1) / IO_SAMPLES_PER_CHUNK);

        List<FluxChunk> laidOut = [];
        ulong           before  = 0;

        for(int c = 0; c < chunks; c++)
        {
            byte[] stream = c < chunkBytes.Count ? chunkBytes[c].ToArray() : [];
            byte[] packed = Pack(stream);

            if(packed is null) return new CaptureToWrite();

            ulong lastTime = c < lastTimes.Count ? lastTimes[c] : before;

            laidOut.Add(new FluxChunk
            {
                Packed       = packed,
                UnpackedSize = (uint)stream.Length,
                Pulses       = c < pulses.Count ? pulses[c] : 0,
                DataSamples  = lastTime - before
            });

            before = lastTime;
        }

        return new CaptureToWrite
        {
            Chunks       = laidOut,
            IoSamples    = ioSamples,
            IndexSamples = indexSamples
        };
    }

    /// <summary>Compresses a packet's data as Pauline does, an LZ4 block</summary>
    /// <returns>The block, or <c>null</c> if LZ4 is not available</returns>
    static byte[] Pack(byte[] data)
    {
        byte[] packed = new byte[LZ4.MaxEncodedLength(data.Length)];
        int    length = LZ4.EncodeBuffer(data, packed);

        return length < 0 ? null : packed[..length];
    }

    /// <summary>
    ///     Writes the file of a capture as Pauline writes them: a chunk per <see cref="IO_SAMPLES_PER_CHUNK" /> I/O
    ///     samples, each with its metadata, its flux and its I/O samples, then its CRC32
    /// </summary>
    /// <returns>The file, or <c>null</c> if its I/O samples could not be compressed</returns>
    byte[] TrackFile(CaptureToWrite capture, SetInfo set, int fileTrack, uint side)
    {
        // The index signal active from each index pulse for about as long as a drive holds it, always going inactive
        // before the next one
        ulong    pulseLength = Math.Max(1, INDEX_PULSE_LENGTH / capture.Resolution / TICKS_PER_IO_SAMPLE);
        ushort[] io          = new ushort[capture.IoSamples];

        for(int i = 0; i < capture.IndexSamples.Count; i++)
        {
            ulong start = capture.IndexSamples[i];
            ulong end   = Math.Min(start + pulseLength, capture.IoSamples);

            if(i + 1 < capture.IndexSamples.Count) end = Math.Min(end, capture.IndexSamples[i + 1] - 1);

            for(ulong s = start; s < end; s++) io[s] |= INDEX_SIGNAL;
        }

        List<byte> file = [];

        for(int c = 0; c < capture.Chunks.Count; c++)
        {
            FluxChunk chunk   = capture.Chunks[c];
            int       first   = c * IO_SAMPLES_PER_CHUNK;
            int       samples = (int)Math.Min(IO_SAMPLES_PER_CHUNK, capture.IoSamples - (ulong)first);
            byte[]    ioBytes = new byte[samples * 2];

            Buffer.BlockCopy(io, first * 2, ioBytes, 0, ioBytes.Length);

            byte[] ioPacked = Pack(ioBytes);

            if(ioPacked is null) return null;

            string text = ChunkMetadata(capture, set, fileTrack, side, c, chunk, samples);

            List<byte> block = new(CHUNK_HEADER_SIZE + text.Length + chunk.Packed.Length + ioPacked.Length + 64);

            // Header, its size filled in at the end
            block.AddRange("CHKH"u8.ToArray());
            block.AddRange(new byte[4]);
            block.AddRange(BitConverter.GetBytes((uint)c));

            // The metadata, a text ended by a NUL, padded with them to a multiple of 4 bytes
            byte[] metadata = Encoding.UTF8.GetBytes(text + "\0");
            int    padded   = (metadata.Length + 3) & ~3;

            block.AddRange(BitConverter.GetBytes(METADATA_ID));
            block.AddRange(BitConverter.GetBytes((uint)padded));
            block.AddRange(metadata);
            block.AddRange(new byte[padded - metadata.Length]);

            // The flux; its payload holds the sizes, the transitions and the data padded to a multiple of 4 bytes
            int streamPad = (4 - (chunk.Packed.Length & 3)) & 3;

            block.AddRange(BitConverter.GetBytes(STREAM_ID));
            block.AddRange(BitConverter.GetBytes((uint)(12 + chunk.Packed.Length + streamPad)));
            block.AddRange(BitConverter.GetBytes((uint)chunk.Packed.Length));
            block.AddRange(BitConverter.GetBytes(chunk.UnpackedSize));
            block.AddRange(BitConverter.GetBytes(chunk.Pulses));
            block.AddRange(chunk.Packed);
            block.AddRange(new byte[streamPad]);

            // The I/O samples; its payload holds the sizes and the data, padded to a multiple of 4 bytes
            int ioPayload = (8 + ioPacked.Length + 3) & ~3;

            block.AddRange(BitConverter.GetBytes(IO_STREAM_ID));
            block.AddRange(BitConverter.GetBytes((uint)ioPayload));
            block.AddRange(BitConverter.GetBytes((uint)ioPacked.Length));
            block.AddRange(BitConverter.GetBytes((uint)ioBytes.Length));
            block.AddRange(ioPacked);
            block.AddRange(new byte[ioPayload - 8 - ioPacked.Length]);

            byte[] bytes = [.. block, 0, 0, 0, 0];

            BitConverter.GetBytes((uint)bytes.Length).CopyTo(bytes, 4);
            BitConverter.GetBytes(ChunkCrc32(bytes, 0, bytes.Length - 4)).CopyTo(bytes, bytes.Length - 4);

            file.AddRange(bytes);
        }

        return file.ToArray();
    }

    /// <summary>
    ///     The metadata of a chunk, with the keys Pauline writes, in its order: what this software knows of the dump.
    ///     Flux a Pauline read keeps its software version; other flux names the software that wrote it.
    /// </summary>
    string ChunkMetadata(CaptureToWrite capture, SetInfo set, int fileTrack, uint side, int number, FluxChunk chunk,
                         int samples)
    {
        StringBuilder text     = new();
        Software      pauline  = PaulineHardware()?.Software;
        string[]      comments = _writingInfo.Comments?.Split('\n') ?? [];

        void Line(string key, string value) => text.Append(CultureInfo.InvariantCulture, $"{key} {value}\n");

        string Quoted(string value) => "\"" + (value ?? "").Replace("\"", "'").Replace('\n', ' ') + "\"";

        Line("format_version", "v1.0");

        if(pauline is not null)
            Line("software_version", pauline.Version);
        else
        {
            Line("software_version", _writingInfo.ApplicationVersion ?? "");
            Line("software_name",    Quoted(_writingInfo.Application ?? "Aaru"));
        }

        Line("chunk_number", number.ToString(CultureInfo.InvariantCulture));
        Line("current_time", capture.Written.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));

        Line("sample_rate_hz",
             (1_000_000_000_000 / capture.Resolution).ToString(CultureInfo.InvariantCulture));

        if(!string.IsNullOrEmpty(_writingInfo.DriveModel))
            Line("floppy_drive", "0 " + Quoted(_writingInfo.DriveModel));

        Line("drive_reference", Quoted(_writingInfo.DriveSerialNumber));
        Line("dump_name",       Quoted(_writingInfo.MediaTitle));
        Line("dump_comment",    Quoted(comments.Length > 0 ? comments[0] : ""));
        Line("dump_comment2",   Quoted(comments.Length > 1 ? string.Join(" ", comments[1..]) : ""));
        Line("operator",        Quoted(_writingInfo.Creator));
        Line("start_track",     set.FirstTrack.ToString(CultureInfo.InvariantCulture));
        Line("max_track",       set.LastTrack.ToString(CultureInfo.InvariantCulture));
        Line("double_step",     set.Step == 2 ? "1" : "0");
        Line("start_side",      set.FirstSide.ToString(CultureInfo.InvariantCulture));
        Line("max_side",        set.LastSide.ToString(CultureInfo.InvariantCulture));

        Line("time_per_track",
             (capture.IoSamples * TICKS_PER_IO_SAMPLE * capture.Resolution / 1_000_000_000).ToString(CultureInfo
                .InvariantCulture));

        Line("current_track",          fileTrack.ToString(CultureInfo.InvariantCulture));
        Line("current_side",           side.ToString(CultureInfo.InvariantCulture));
        Line("number_of_data_pulses",  chunk.Pulses.ToString(CultureInfo.InvariantCulture));
        Line("number_of_data_samples", chunk.DataSamples.ToString(CultureInfo.InvariantCulture));
        Line("number_of_ios_samples",  samples.ToString(CultureInfo.InvariantCulture));
        Line("io_channel",             "0 floppy_i_index");
        Line("io_channel",             "5 floppy_i_wpt");

        return text.ToString();
    }

    /// <summary>The Pauline that read the image being written, as the dump hardware describes it, if one did</summary>
    DumpHardware PaulineHardware() =>
        _writingHardware?.FirstOrDefault(static h => h.Model == "Pauline" && h.Software?.Version is not null);
}