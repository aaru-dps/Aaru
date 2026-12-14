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
//     Writes KryoFlux STREAM images.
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
using Aaru.Flux;
using Directory = System.IO.Directory;
using Aaru.Logging;

namespace Aaru.Images;

public sealed partial class KryoFlux
{
#region IWritableFluxImage Members

    /// <inheritdoc />
    public bool Create(string path,            MediaType mediaType, Dictionary<string, string> options, ulong sectors,
                       uint   negativeSectors, uint      overflowSectors, uint sectorSize)
    {
        // DTC names the files of a set with a prefix it is given, then the track and the head: the path given is the
        // prefix, its .raw extension and any track and head it already ends in left out. A folder gets DTC's own
        // prefix, "track".
        string folder = path;
        string name   = "";

        if(!Directory.Exists(path))
        {
            folder = Path.GetDirectoryName(path) ?? "";
            name   = Path.GetFileName(path);

            if(name.EndsWith(".raw", StringComparison.OrdinalIgnoreCase)) name = name[..^4];

            name = Regex.Replace(name, @"\d{2}\.[01]$", "");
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
        _streamsToWrite  = [];
        _writingInfo     = new ImageInfo();
        _writingHardware = null;

        IsWriting    = true;
        ErrorMessage = null;

        return true;
    }

    /// <inheritdoc />
    /// <remarks>
    ///     A KryoFlux stream holds one capture, of as many revolutions as it has, per track and head, in a file named
    ///     after them. Further captures of a track, as dumps read again, go in files with the capture number after the
    ///     head, which DTC and other tools do not read. Flux taken with another clock is converted to the KryoFlux
    ///     sample clock, the nearest sample to each transition and index pulse.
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
            ErrorMessage = Localization.KryoFlux_flux_resolution_cannot_be_zero;

            return ErrorNumber.InvalidArgument;
        }

        if(track > MAX_WRITABLE_TRACK || head > 1 || subTrack != 0)
        {
            ErrorMessage = string.Format(Localization.KryoFlux_cannot_store_track_0_head_1_sub_track_2,
                                         track,
                                         head,
                                         subTrack);

            return ErrorNumber.NotSupported;
        }

        ulong[] flux    = ToSampleTimes(dataBuffer  ?? [], dataResolution);
        ulong[] indexes = ToSampleTimes(indexBuffer ?? [], indexResolution);

        _streamsToWrite[(track, head, captureIndex)] = new StreamToWrite
        {
            Blocks  = LayOutStream(flux, indexes, !IsSampleClock(dataResolution)),
            Written = DateTime.Now
        };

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

        byte[] device = InfoBlock(DeviceInformation());

        foreach(KeyValuePair<(ushort track, uint head, uint capture), StreamToWrite> stream in _streamsToWrite)
        {
            string path = stream.Key.capture == 0
                              ? $"{_writingPrefix}{stream.Key.track:D2}.{stream.Key.head}.raw"
                              : $"{_writingPrefix}{stream.Key.track:D2}.{stream.Key.head}.{stream.Key.capture}.raw";

            // As DTC: when the host read the track, then what the device says of itself
            byte[] host = InfoBlock(string.Format(CultureInfo.InvariantCulture,
                                                  "host_date={0:yyyy.MM.dd}, host_time={0:HH:mm:ss}, hc=0",
                                                  stream.Value.Written));

            try
            {
                using FileStream file = new(path, FileMode.Create, FileAccess.Write, FileShare.None);

                file.Write(host,                0, host.Length);
                file.Write(device,              0, device.Length);
                file.Write(stream.Value.Blocks, 0, stream.Value.Blocks.Length);
            }
            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException)
            {
                ErrorMessage = string.Format(Localization.KryoFlux_could_not_write_0_1, path, ex.Message);
                AaruLogging.Exception(ex, Localization.KryoFlux_could_not_write_0_1, path, ex.Message);

                return false;
            }
        }

        _streamsToWrite = null;
        IsWriting       = false;
        ErrorMessage    = null;

        return true;
    }

    /// <inheritdoc />
    public bool SetImageInfo(ImageInfo imageInfo)
    {
        // Names the software in the information blocks when no KryoFlux read the flux
        _writingInfo = imageInfo;

        return true;
    }

    /// <inheritdoc />
    public bool SetDumpHardware(List<DumpHardware> dumpHardware)
    {
        _writingHardware = dumpHardware;

        // Only a KryoFlux's own description is kept, in the information blocks
        return KryoFluxHardware() is not null;
    }

    /// <inheritdoc />
    public bool SetMetadata(Metadata metadata) => false;

#endregion

    /// <summary>
    ///     Gets when each interval of a capture's stream ends, since the capture start, in KryoFlux sample clocks
    /// </summary>
    /// <remarks>
    ///     Flux taken with the KryoFlux clock is kept as it is. Other flux is converted from the sum of its intervals,
    ///     so rounding errors do not add up.
    /// </remarks>
    static ulong[] ToSampleTimes(byte[] stream, ulong resolution)
    {
        uint[]  ticks = FluxCodec.Decode(stream);
        ulong[] times = new ulong[ticks.Length];
        UInt128 sum   = 0;

        bool    native = IsSampleClock(resolution);

        for(int i = 0; i < ticks.Length; i++)
        {
            sum += ticks[i];

            times[i] = native
                           ? (ulong)sum
                           : (ulong)((sum * resolution * 168192 + 3_500_000_000) / 7_000_000_000);
        }

        return times;
    }

    /// <summary>Whether a resolution is the period of the KryoFlux sample clock</summary>
    /// <remarks>The sample clock is 168192000 / 7 Hz; its period, 41619.17 ps, is given rounded either way</remarks>
    static bool IsSampleClock(ulong resolution) => Math.Abs(resolution - 1e12 / SCK) < 1;

    /// <summary>
    ///     Lays out a capture as DTC writes it after the information blocks: the stream information at its start, the
    ///     flux in transfers of <see cref="TRANSFER_SIZE" /> bytes, each ended by a NOP and followed by the index
    ///     pulses it holds and the stream information, then the last index pulses, the stream end and the end of file
    /// </summary>
    /// <param name="flux">When each flux transition happens, in sample clocks since the capture start</param>
    /// <param name="indexes">When each index pulse happens, in sample clocks since the capture start</param>
    /// <param name="merge">
    ///     Whether transitions in the same sample clock as the one before are merged with the next, as flux converted
    ///     from another clock may have; flux taken with the KryoFlux clock is kept as it is
    /// </param>
    static byte[] LayOutStream(ulong[] flux, ulong[] indexes, bool merge)
    {
        List<byte> blocks   = new(flux.Length + 1024);
        uint       position = 0;
        int        used     = 0;

        // Each index pulse is told by the transition it falls in: where that one starts in the stream, and the clocks
        // since the transition before it
        Queue<(uint position, uint counter, uint indexClock)> pending = [];
        int                                                   next    = 0;

        Oob(blocks, OobTypes.StreamInfo, 0, 0);

        void Code(params byte[] bytes)
        {
            blocks.AddRange(bytes);
            position += (uint)bytes.Length;
            used     += bytes.Length;

            // Blocks start in the transfer up to its last three bytes; a NOP fills what is left of it
            if(used < TRANSFER_FLUX_SIZE) return;

            int nop = TRANSFER_SIZE - used;

            blocks.Add((byte)(nop switch
                              {
                                  1 => BlockIds.Nop1,
                                  2 => BlockIds.Nop2,
                                  _ => BlockIds.Nop3
                              }));

            for(int i = 1; i < nop; i++) blocks.Add(0);

            position += (uint)nop;
            used     =  0;

            // The index pulses whose transition is already sent
            while(pending.Count > 0 && pending.Peek().position < position)
            {
                (uint at, uint counter, uint clock) = pending.Dequeue();
                Oob(blocks, OobTypes.Index, at, counter, clock);
            }

            Oob(blocks, OobTypes.StreamInfo, position, 0);
        }

        void Index(ulong previous)
        {
            // The index clock runs at an eighth of the sample clock
            ulong time = indexes[next++];
            pending.Enqueue((position, (uint)(time - previous), (uint)((time + 4) / 8)));
        }

        ulong last = 0;

        foreach(ulong time in flux)
        {
            // Shorter than a sample clock, merged with the next one
            if(merge && time == last) continue;

            while(next < indexes.Length && indexes[next] < time) Index(last);

            ulong interval = time - last;
            last = time;

            for(; interval >= 0x10000; interval -= 0x10000) Code((byte)BlockIds.Ovl16);

            if(interval is >= 0x0E and <= 0xFF)
                Code((byte)interval);
            else if(interval < 0x800)
                Code((byte)(interval >> 8), (byte)interval);
            else
                Code((byte)BlockIds.Flux3, (byte)(interval >> 8), (byte)interval);
        }

        // Pulses after the last transition point to where the next one would be
        while(next < indexes.Length) Index(last);

        while(pending.Count > 0)
        {
            (uint at, uint counter, uint clock) = pending.Dequeue();
            Oob(blocks, OobTypes.Index, at, counter, clock);
        }

        Oob(blocks, OobTypes.StreamEnd, position, STREAM_END_OK);

        // As DTC ends its files: the end of file block, and three more of its bytes
        blocks.AddRange([0x0D, 0x0D, 0x0D, 0x0D, 0x0D, 0x0D, 0x0D]);

        return blocks.ToArray();
    }

    /// <summary>Adds an out-of-band block of 32-bit little-endian words</summary>
    static void Oob(List<byte> blocks, OobTypes type, params uint[] words)
    {
        blocks.AddRange([(byte)BlockIds.Oob, (byte)type, (byte)(words.Length * 4), 0]);

        foreach(uint word in words) blocks.AddRange(BitConverter.GetBytes(word));
    }

    /// <summary>A KryoFlux information block holding a text, terminated by a NUL as the device sends it</summary>
    static byte[] InfoBlock(string text)
    {
        byte[] bytes = Encoding.ASCII.GetBytes(text + "\0");
        byte[] block = new byte[bytes.Length + 4];

        block[0] = (byte)BlockIds.Oob;
        block[1] = (byte)OobTypes.KFInfo;
        block[2] = (byte)bytes.Length;
        block[3] = (byte)(bytes.Length >> 8);
        bytes.CopyTo(block, 4);

        return block;
    }

    /// <summary>The KryoFlux that read the image being written, as the dump hardware describes it, if one did</summary>
    DumpHardware KryoFluxHardware() =>
        _writingHardware?.FirstOrDefault(static h => h.Model == "KryoFlux" &&
                                                     h.Firmware?.StartsWith("KryoFlux ", StringComparison.Ordinal) ==
                                                     true);

    /// <summary>
    ///     What the information block of the device says: the KryoFlux firmware, as the KryoFlux that read the flux
    ///     gave it, else this software, as other tools that write streams name themselves; and the clocks
    /// </summary>
    string DeviceInformation()
    {
        List<string> fields = [];

        if(KryoFluxHardware() is { } kryoFlux)
        {
            // The firmware as the reader puts it together: its name, version, build date and time
            Match firmware = Regex.Match(kryoFlux.Firmware,
                                         @"^(?<name>KryoFlux \S+)(?: (?<version>\S+))?" +
                                         @"(?: (?<date>[A-Z][a-z]{2} +\d{1,2} \d{4}))?" +
                                         @"(?: (?<time>\d{2}:\d{2}:\d{2}))?$");

            if(firmware.Success)
            {
                fields.Add("name=" + firmware.Groups["name"].Value);

                if(firmware.Groups["version"].Success) fields.Add("version=" + firmware.Groups["version"].Value);

                if(firmware.Groups["date"].Success) fields.Add("date=" + firmware.Groups["date"].Value);

                if(firmware.Groups["time"].Success) fields.Add("time=" + firmware.Groups["time"].Value);
            }
            else
                fields.Add("name=" + kryoFlux.Firmware);

            string[] revision = kryoFlux.Revision?.Split('.') ?? [];

            if(revision.Length == 2)
            {
                fields.Add("hwid=" + revision[0]);
                fields.Add("hwrv=" + revision[1]);
            }
        }
        else
        {
            fields.Add("name=" + (_writingInfo.Application ?? "Aaru"));

            if(!string.IsNullOrEmpty(_writingInfo.ApplicationVersion))
                fields.Add("version=" + _writingInfo.ApplicationVersion);
        }

        fields.Add("sck=" + SCK_TEXT);
        fields.Add("ick=" + ICK_TEXT);

        return string.Join(", ", fields);
    }
}