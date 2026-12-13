// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Write.cs
// Author(s)      : Rebecca Wallander <sakcheen@gmail.com>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Writes SuperCardPro flux images.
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
using Aaru.CommonTypes;
using Aaru.CommonTypes.AaruMetadata;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;
using Aaru.Flux;
using Aaru.Logging;

namespace Aaru.Images;

public sealed partial class SuperCardPro
{
#region IWritableFluxImage Members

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
            ErrorMessage = Localization.SuperCardPro_flux_resolution_cannot_be_zero;

            return ErrorNumber.InvalidArgument;
        }

        // Per SCP spec: 168 track data header entries, two per cylinder, odd ones are half-tracks for Commodore and
        // Apple II disks, that only have one side
        bool halfTracks = IsHalfTrackType(Header.type);

        if(track    > 83                   ||
           head     > (halfTracks ? 0 : 1) ||
           subTrack != 0 && (!halfTracks || subTrack != HALF_TRACK_SUB_TRACK))
        {
            ErrorMessage = string.Format(Localization.SuperCardPro_cannot_store_track_0_head_1_sub_track_2,
                                         track,
                                         head,
                                         subTrack);

            return ErrorNumber.NotSupported;
        }

        // Per SCP spec: one capture, of any number of revolutions, per track
        if(!_capturesToWrite.TryAdd((head, track, subTrack),
                                    new CaptureToWrite
                                    {
                                        IndexResolution = indexResolution,
                                        DataResolution  = dataResolution,
                                        Index           = indexBuffer ?? [],
                                        Data            = dataBuffer  ?? []
                                    }))
        {
            ErrorMessage = string.Format(Localization.SuperCardPro_only_one_capture_per_track_0_head_1_sub_track_2,
                                         track,
                                         head,
                                         subTrack);

            return ErrorNumber.NotSupported;
        }

        return ErrorNumber.NoError;
    }

    public ErrorNumber WriteFluxIndexCapture(ulong resolution, byte[] index, uint head, ushort track, byte subTrack,
                                             uint  captureIndex) => ErrorNumber.NotImplemented;

    public ErrorNumber WriteFluxDataCapture(ulong resolution, byte[] data, uint head, ushort track, byte subTrack,
                                            uint  captureIndex) => ErrorNumber.NotImplemented;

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

        _capturesToWrite = new Dictionary<(uint head, ushort track, byte subTrack), CaptureToWrite>();
        _writingInfo     = new ImageInfo();

        IsWriting    = true;
        ErrorMessage = null;

        Header = new ScpHeader
        {
            signature = _scpSignature,

            // Per SCP spec: third party developers set the flux creator bit. With the footer the version is in it.
            flags = ScpFlags.CreatedByOtherDevice | ScpFlags.HasFooter
        };

        Header.type = MediaTypeToScpDiskType(mediaType);

        return true;
    }

    public bool Close()
    {
        if(!IsWriting)
        {
            ErrorMessage = Localization.Image_is_not_opened_for_writing;

            return false;
        }

        WriteTracks();

        _writingStream.Seek(0, SeekOrigin.Begin);

        _writingStream.Write(Header.signature, 0, 3);
        _writingStream.WriteByte(Header.version);
        _writingStream.WriteByte((byte)Header.type);
        _writingStream.WriteByte(Header.revolutions);
        _writingStream.WriteByte(Header.start);
        _writingStream.WriteByte(Header.end);
        _writingStream.WriteByte((byte)Header.flags);
        _writingStream.WriteByte(Header.bitCellEncoding);
        _writingStream.WriteByte(Header.heads);
        _writingStream.WriteByte(Header.resolution);

        _writingStream.Seek(0, SeekOrigin.End);

        // Per SCP spec: an ASCII timestamp after the flux data, then the extension footer
        DateTime now  = DateTime.Now;
        byte[]   date = Encoding.ASCII.GetBytes(now.ToString("M/d/yyyy h:mm:ss tt", CultureInfo.InvariantCulture));
        _writingStream.Write(date, 0, date.Length);
        WriteFooter(new DateTimeOffset(now).ToUnixTimeSeconds());

        Header.checksum = CalculateChecksum(_writingStream);
        _writingStream.Seek(0x0C, SeekOrigin.Begin);
        _writingStream.Write(BitConverter.GetBytes(Header.checksum), 0, 4);

        _writingStream.Flush();
        _writingStream.Close();

        IsWriting    = false;
        ErrorMessage = "";

        return true;
    }


    public bool SetDumpHardware(List<DumpHardware> dumpHardware) => false;

    public bool SetMetadata(Metadata metadata) => false;

    public bool SetImageInfo(ImageInfo imageInfo)
    {
        // Written in the extension footer when the image is closed
        _writingInfo = imageInfo;

        return true;
    }

#endregion

    /// <summary>
    ///     Lays out the captures given to write as the SCP track data headers and their flux, after the header and
    ///     its track offset table, and fills the header fields they set
    /// </summary>
    void WriteTracks()
    {
        // Per SCP spec: a single resolution, a multiple of 25ns, for the whole image. When the captures do not share
        // one, they are taken to 25ns, the finest SCP can store.
        ulong[] dataResolutions = _capturesToWrite.Values.Select(static c => c.DataResolution).Distinct().ToArray();

        ulong scpResolution = dataResolutions.Length == 1 &&
                              dataResolutions[0] % DEFAULT_RESOLUTION == 0 &&
                              dataResolutions[0] / DEFAULT_RESOLUTION <= 256
                                  ? dataResolutions[0]
                                  : DEFAULT_RESOLUTION;

        // Per SCP spec: byte 0x0A, 0 when both heads are in the image, 1 when only side 0, 2 when only side 1
        bool side0 = _capturesToWrite.Keys.Any(static l => l.head == 0);
        bool side1 = _capturesToWrite.Keys.Any(static l => l.head == 1);
        Header.heads = side0 && side1 ? (byte)0 : side1 ? (byte)2 : (byte)1;

        // Per SCP spec: single sided images skip every other entry, side 1 uses the odd ones
        Dictionary<int, ScpCapture> tracks =
            _capturesToWrite.ToDictionary(l => l.Key.track * 2 +
                                               (Header.heads switch
                                                {
                                                    0 => (int)l.Key.head,
                                                    2 => 1,
                                                    _ => l.Key.subTrack / HALF_TRACK_SUB_TRACK
                                                }),
                                          l => ToScpCapture(l.Value, scpResolution));

        // Per SCP spec: all tracks have the same number of revolutions
        int revolutions = tracks.Count == 0
                              ? 0
                              : int.Min(tracks.Values.Min(static t => t.Revolutions), byte.MaxValue);

        Header.revolutions = (byte)revolutions;
        Header.resolution  = (byte)(scpResolution / DEFAULT_RESOLUTION - 1);
        Header.start       = tracks.Count == 0 ? (byte)0 : (byte)tracks.Keys.Min();
        Header.end         = tracks.Count == 0 ? (byte)0 : (byte)tracks.Keys.Max();
        Header.flags       = Header.flags & ~ScpFlags.StartsAtIndex;

        if(tracks.Count > 0 && tracks.Values.All(static t => t.StartsAtIndex)) Header.flags |= ScpFlags.StartsAtIndex;

        // Per SCP spec: 96 TPI only applies to 5.25" drives, that cannot reach past cylinder 42 at 48 TPI
        bool threeAndHalf = Header.type is ScpDiskType.CommodoreAmiga or ScpDiskType.CommodoreAmigaHD
                                        or ScpDiskType.AtariSTSS or ScpDiskType.AtariSTDS or ScpDiskType.Apple400K
                                        or ScpDiskType.Apple800K or ScpDiskType.PC720K or ScpDiskType.PC144M
                                        or ScpDiskType.Generic720K or ScpDiskType.Generic144M;

        if(!threeAndHalf && _capturesToWrite.Keys.Any(static l => l.track > 42)) Header.flags |= ScpFlags.Tpi;

        // Per SCP spec: 360 RPM drives, revolutions of 166.67ms instead of 200ms (hard sectored disks give sectors)
        double[] revolutionTimes = tracks.Values.Where(static t => t.StartsAtIndex)
                                         .SelectMany(static t => t.Boundaries.Zip(t.Boundaries.Skip(1),
                                                                    static (a, b) => (double)(b - a)))
                                         .Select(t => t * scpResolution / 1e9)
                                         .ToArray();

        if(revolutionTimes.Length > 0 && revolutionTimes.Average() is > 150 and < 183.33)
            Header.flags |= ScpFlags.Rpm;

        _writingStream.SetLength(FULL_HEADER_OFFSET);
        _writingStream.Seek(FULL_HEADER_OFFSET, SeekOrigin.Begin);

        foreach(KeyValuePair<int, ScpCapture> track in tracks.OrderBy(static t => t.Key))
        {
            var tdhOffset = (uint)_writingStream.Position;

            _writingStream.Seek(HEADER_OFFSET + 4 * track.Key, SeekOrigin.Begin);
            _writingStream.Write(BitConverter.GetBytes(tdhOffset), 0, 4);
            _writingStream.Seek(tdhOffset, SeekOrigin.Begin);

            (uint[] indexTimes, List<ushort>[] cells) = SplitRevolutions(track.Value, revolutions);

            _writingStream.Write(_trkSignature, 0, 3);
            _writingStream.WriteByte((byte)track.Key);

            var dataOffset = (uint)(4 + 12 * revolutions);

            for(int r = 0; r < revolutions; r++)
            {
                _writingStream.Write(BitConverter.GetBytes(indexTimes[r]),       0, 4);
                _writingStream.Write(BitConverter.GetBytes((uint)cells[r].Count), 0, 4);
                _writingStream.Write(BitConverter.GetBytes(dataOffset),          0, 4);

                dataOffset += (uint)cells[r].Count * 2;
            }

            // Per SCP spec: flux cells are 16-bit big-endian
            foreach(List<ushort> revolution in cells)
            {
                var data = new byte[revolution.Count * 2];

                for(int i = 0; i < revolution.Count; i++)
                {
                    data[i * 2]     = (byte)(revolution[i] >> 8);
                    data[i * 2 + 1] = (byte)revolution[i];
                }

                _writingStream.Write(data, 0, data.Length);
            }
        }
    }

    /// <summary>Writes the strings and the extension footer, at the end of the file</summary>
    /// <param name="now">Creation time, seconds since 1970-01-01 00:00:00 UTC</param>
    void WriteFooter(long now)
    {
        // Per SCP spec: strings are UTF-8 with a 16-bit length before them (not counting itself or the terminator)
        uint WriteString(string value)
        {
            if(string.IsNullOrEmpty(value)) return 0;

            var    offset = (uint)_writingStream.Position;
            byte[] bytes  = Encoding.UTF8.GetBytes(value);

            if(bytes.Length > ushort.MaxValue) bytes = bytes[..ushort.MaxValue];

            _writingStream.Write(BitConverter.GetBytes((ushort)bytes.Length), 0, 2);
            _writingStream.Write(bytes,                                       0, bytes.Length);
            _writingStream.WriteByte(0);

            return offset;
        }

        // Per SCP spec: applications supporting the footer are required to store their name in it
        uint[] offsets =
        [
            WriteString(_writingInfo.DriveManufacturer), WriteString(_writingInfo.DriveModel),
            WriteString(_writingInfo.DriveSerialNumber), WriteString(_writingInfo.Creator),
            WriteString(_writingInfo.Application ?? "Aaru"), WriteString(_writingInfo.Comments)
        ];

        foreach(uint offset in offsets) _writingStream.Write(BitConverter.GetBytes(offset), 0, 4);

        _writingStream.Write(BitConverter.GetBytes(now), 0, 8);
        _writingStream.Write(BitConverter.GetBytes(now), 0, 8);
        _writingStream.WriteByte(ToNibbleVersion(_writingInfo.ApplicationVersion));
        _writingStream.WriteByte(0); // SuperCard Pro hardware version
        _writingStream.WriteByte(0); // SuperCard Pro firmware version
        _writingStream.WriteByte(FOOTER_REVISION);
        _writingStream.Write(BitConverter.GetBytes(FOOTER_SIGNATURE), 0, 4);
    }

    /// <summary>Gets a "major.minor..." version as (Version&lt;&lt;4|Revision), 0 if it is not a version</summary>
    static byte ToNibbleVersion(string version)
    {
        string[] parts = version?.Split('.') ?? [];

        if(parts.Length < 2) return 0;

        int Leading(string part)
        {
            int digits = part.TakeWhile(char.IsAsciiDigit).Count();

            return digits == 0 ? -1 : int.Parse(part[..int.Min(digits, 6)], CultureInfo.InvariantCulture);
        }

        int major = Leading(parts[0]);
        int minor = Leading(parts[1]);

        if(major < 0 || minor < 0) return 0;

        return (byte)(int.Min(major, 15) << 4 | int.Min(minor, 15));
    }

    /// <summary>Takes a capture to the SCP time base: times since the capture start, in SCP ticks</summary>
    static ScpCapture ToScpCapture(CaptureToWrite capture, ulong scpResolution)
    {
        ulong[] flux   = ToScpTimes(capture.Data,  capture.DataResolution,  scpResolution);
        ulong[] pulses = ToScpTimes(capture.Index, capture.IndexResolution, scpResolution);

        // Per SCP spec: revolutions go from index pulse to index pulse. Without two pulses the whole capture is one.
        bool startsAtIndex = pulses.Length >= 2;

        return new ScpCapture
        {
            Flux          = flux,
            Boundaries    = startsAtIndex ? pulses : [0, flux.Length > 0 ? flux[^1] : 0],
            StartsAtIndex = startsAtIndex
        };
    }

    /// <summary>Gets when each interval of a stream ends, since the capture start, in SCP ticks</summary>
    /// <remarks>Times are rounded from the sum of the intervals, so rounding errors do not add up</remarks>
    static ulong[] ToScpTimes(byte[] stream, ulong resolution, ulong scpResolution)
    {
        uint[]  ticks = FluxCodec.Decode(stream);
        var     times = new ulong[ticks.Length];
        UInt128 sum   = 0;

        for(int i = 0; i < ticks.Length; i++)
        {
            sum      += ticks[i];
            times[i] =  (ulong)((sum * resolution + scpResolution / 2) / scpResolution);
        }

        return times;
    }

    /// <summary>Splits a capture in revolutions of 16-bit SCP flux cells</summary>
    /// <param name="capture">Capture in the SCP time base</param>
    /// <param name="revolutions">Revolutions to keep</param>
    /// <returns>Index time and flux cells of each revolution</returns>
    static (uint[] indexTimes, List<ushort>[] cells) SplitRevolutions(ScpCapture capture, int revolutions)
    {
        var indexTimes = new uint[revolutions];
        var cells      = new List<ushort>[revolutions];

        for(int r = 0; r < revolutions; r++)
        {
            indexTimes[r] = (uint)ulong.Min(capture.Boundaries[r + 1] - capture.Boundaries[r], uint.MaxValue);
            cells[r]      = [];
        }

        if(revolutions == 0) return (indexTimes, cells);

        ulong start = capture.Boundaries[0];
        ulong end   = capture.Boundaries[revolutions];

        // What comes after the last index pulse goes with the last revolution, as SuperCard Pro does, unless
        // revolutions were left out
        bool keepTrailing = revolutions == capture.Boundaries.Length - 1;

        ulong previous = start;
        int   rev      = 0;

        foreach(ulong time in capture.Flux)
        {
            // Per SCP spec: flux data starts at an index pulse, what comes before it is left out
            if(time <= start) continue;

            if(time > end && !keepTrailing) break;

            while(rev < revolutions - 1 && time > capture.Boundaries[rev + 1]) rev++;

            // Shorter than the SCP resolution, merged with the next one
            if(time <= previous) continue;

            ulong interval  = time - previous;
            ulong overflows = interval / 65536;
            ulong rest      = interval % 65536;

            // Per SCP spec: a 0x0000 cell adds 65536 to the next one, that cannot be 0, so the cell ends a tick early
            // and the next one is a tick longer
            if(rest == 0)
            {
                overflows--;
                rest = 65535;
            }

            for(ulong o = 0; o < overflows; o++) cells[rev].Add(0);

            cells[rev].Add((ushort)rest);
            previous += overflows * 65536 + rest;
        }

        return (indexTimes, cells);
    }
}