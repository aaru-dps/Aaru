// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Helpers.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disc image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Contains helpers for 86Box floppy images (86F).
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
using System.Globalization;
using System.Text.Json;
using Aaru.CommonTypes.Enums;

namespace Aaru.Images;

public sealed partial class D86F
{
    /// <summary>
    ///     The flags as the version of the file means them: version 2.11 has no speed-up nor byte array bits
    /// </summary>
    static DiskFlags Effective(DiskFlags flags, ushort version) =>
        version == VERSION_2_11 ? flags & ~(DiskFlags.SpeedUp | DiskFlags.ByteArray) : flags;

    /// <summary>
    ///     Whether the cell count of each track is its whole length rather than cells added to its nominal one
    /// </summary>
    static bool TotalCount(DiskFlags flags) =>
        flags.HasFlag(DiskFlags.ExtraBitCells) && flags.HasFlag(DiskFlags.SpeedUp) && (flags & DiskFlags.RpmMask) == 0;

    /// <summary>Encoding of a track, from its flags</summary>
    static TrackEncoding EncodingOf(ushort trackFlags) => (TrackEncoding)(trackFlags >> 3 & 3);

    /// <summary>
    ///     Cells per second of a rate code: 1 MHz, 600 kHz, 500 kHz, 2 MHz and 4 MHz for MFM (500, 300, 250, 1000 and
    ///     2000 kbit/s), half for the other encodings
    /// </summary>
    static uint CodeHz(int code, TrackEncoding encoding)
    {
        uint hz = code switch
                  {
                      0 => 1_000_000,
                      1 => 600_000,
                      3 => 2_000_000,
                      5 => 4_000_000,
                      _ => 500_000
                  };

        return encoding == TrackEncoding.Mfm ? hz : hz >> 1;
    }

    /// <summary>
    ///     The standard rate code nearest a rate of cells, as 86Box finds it for variable bit rate tracks
    /// </summary>
    static int NearestCode(uint hz, TrackEncoding encoding)
    {
        if(hz == 0) return 2;

        int    best     = 2;
        double bestDist = double.MaxValue;

        foreach(int code in (int[])[0, 1, 2, 3, 5])
        {
            double distance = Math.Abs(Math.Log(hz / (double)CodeHz(code, encoding)));

            if(distance >= bestDist) continue;

            bestDist = distance;
            best     = code;
        }

        return best;
    }

    /// <summary>
    ///     Cells of a track not giving its whole length: those of a revolution at its bit rate and rotation speed, at
    ///     the disk's RPM change, a multiple of 16
    /// </summary>
    static uint NominalCells(ushort trackFlags, DiskFlags flags, uint baseRate)
    {
        TrackEncoding encoding = EncodingOf(trackFlags);
        int           code     = trackFlags & 7;

        if(code == RATE_VARIABLE) code = NearestCode(baseRate, encoding);

        double rate = code switch
                      {
                          0 => 500,
                          1 => 300,
                          3 => 1000,
                          5 => 2000,
                          _ => 250
                      };

        if(encoding != TrackEncoding.Mfm) rate /= 2;

        double rpm = (trackFlags & 0xE0) == 0x20 ? 360 : 300;

        double change = ((int)(flags & DiskFlags.RpmMask) >> 5) switch
                        {
                            1 => 1.01,
                            2 => 1.015,
                            3 => 1.02,
                            _ => 1
                        };

        if(flags.HasFlag(DiskFlags.SpeedUp)) change = 1 / change;

        double size = 100000.0 / 250 * rate * 300 / rpm * change;

        return (uint)size >> 4 << 4;
    }

    /// <summary>
    ///     Bytes 86Box reads for a track's cells, and as many for its surface cells: a length in words by the hole and
    ///     RPM change, plus the track's cell count, in whole words, or whole bytes with <see cref="DiskFlags.ByteArray"
    ///     />
    /// </summary>
    static int ArrayBytes(DiskFlags flags, int extra)
    {
        int  rm   = (int)(flags & DiskFlags.RpmMask) >> 5;
        bool up   = flags.HasFlag(DiskFlags.SpeedUp);
        int  hole = (int)(flags & DiskFlags.HoleMask) >> 1;

        int words = TotalCount(flags) ? 0 : hole switch
                                            {
                                                2 => rm switch
                                                     {
                                                         1 => up ? 24752 : 25250,
                                                         2 => up ? 24630 : 25375,
                                                         3 => up ? 24509 : 25500,
                                                         _ => 25000
                                                     },
                                                3 => rm switch
                                                     {
                                                         1 => up ? 49504 : 50500,
                                                         2 => up ? 49261 : 50750,
                                                         3 => up ? 49019 : 51000,
                                                         _ => 50000
                                                     },
                                                _ => rm switch
                                                     {
                                                         1 => up ? 12376 : 12625,
                                                         2 => up ? 12315 : 12687,
                                                         3 => up ? 12254 : 12750,
                                                         _ => 12500
                                                     }
                                            };

        long cells = ((long)words << 4) + (flags.HasFlag(DiskFlags.ExtraBitCells) ? extra : 0);

        if(cells < 0) cells = 0;

        long bytes = flags.HasFlag(DiskFlags.ByteArray) ? (cells + 7) / 8 : (cells + 15) / 16 * 2;

        return (int)Math.Min(bytes, MAX_WORDS * 2);
    }

    /// <summary>Encoding of a track as Aaru names it</summary>
    static FloppyEncoding ToFloppyEncoding(TrackEncoding encoding, DiskFlags flags) => encoding switch
    {
        TrackEncoding.Fm   => FloppyEncoding.Fm,
        TrackEncoding.Mfm  => FloppyEncoding.Mfm,
        TrackEncoding.M2fm => FloppyEncoding.M2fmIntel,

        // GCR is only told apart by the zones of the disk
        _ => ((int)(flags & DiskFlags.ZoneMask) >> 9) switch
             {
                 3 => FloppyEncoding.CommodoreGcr,
                 2 => FloppyEncoding.SonyGcr,
                 _ => FloppyEncoding.Unknown
             }
    };

    /// <summary>
    ///     86Box's encoding for one of Aaru: the GCR ones as GCR, the M²FM ones as M²FM, FM as FM, the rest MFM
    /// </summary>
    static TrackEncoding ToTrackEncoding(FloppyEncoding encoding) => encoding switch
    {
        FloppyEncoding.Fm or FloppyEncoding.AtariFm or FloppyEncoding.EmuFm => TrackEncoding.Fm,
        FloppyEncoding.M2fmIntel or FloppyEncoding.M2fmDec or FloppyEncoding.M2fmHp => TrackEncoding.M2fm,
        FloppyEncoding.AppleGcr53 or FloppyEncoding.AppleGcr62 or FloppyEncoding.SonyGcr
         or FloppyEncoding.CommodoreGcr or FloppyEncoding.VictorGcr or FloppyEncoding.BrotherGcr => TrackEncoding.Gcr,
        _ => TrackEncoding.Mfm
    };

    /// <summary>Swaps each pair of bytes, for images storing their cells as little-endian words</summary>
    static void SwapPairs(byte[] buffer)
    {
        for(int i = 0; i + 1 < buffer.Length; i += 2) (buffer[i], buffer[i + 1]) = (buffer[i + 1], buffer[i]);
    }

    /// <summary>
    ///     The provenance of a bitstream read: the format, its version, the disk's and the track's flags, the track's
    ///     cell count, how a 48 tpi disk was stored and where the side, and the odd track of the 96 tpi drive paired
    ///     with it, were in the file, as a JSON object. Writing an 86F image from it restores them.
    /// </summary>
    static string MakeProvenance(ushort version, DiskFlags flags, ushort trackFlags, int? extra, string thick,
                                 uint   offset,  uint?     pairOffset, string tail, int? room) =>
        string.Format(CultureInfo.InvariantCulture,
                      "{{\"format\":\"86F\",\"version\":\"{0}.{1:00}\",\"diskFlags\":{2},\"trackFlags\":{3}" +
                      "{4}{5},\"offset\":{6}{7}{8}{9}}}",
                      version >> 8,
                      version & 0xFF,
                      (ushort)flags,
                      trackFlags,
                      extra is null ? "" : string.Format(CultureInfo.InvariantCulture, ",\"extraBitCells\":{0}", extra),
                      thick is null ? "" : $",\"thick\":\"{thick}\"",
                      offset,
                      pairOffset is null
                          ? ""
                          : string.Format(CultureInfo.InvariantCulture, ",\"pairOffset\":{0}", pairOffset),
                      tail is null ? "" : $",\"tail\":\"{tail}\"",
                      room is null ? "" : string.Format(CultureInfo.InvariantCulture, ",\"room\":{0}", room));

    /// <summary>What a provenance string says of the 86F image a bitstream was read from, if it was</summary>
    /// <param name="provenance">Provenance string</param>
    /// <param name="version">Gets the version of the image</param>
    /// <param name="flags">Gets the disk's flags</param>
    /// <param name="trackFlags">Gets the track's flags</param>
    /// <param name="thick">Gets how a 48 tpi disk was stored, "doubled", "blank" or null</param>
    /// <param name="offset">Gets where the side was in the file, null if not known</param>
    /// <param name="pairOffset">Gets where the odd track paired with it was, null if there was none</param>
    /// <param name="tail">Gets what the cells held past the side's length, from the byte with its last cell</param>
    /// <param name="room">Gets the bytes of cells the side had room for, if fewer than 86Box reads</param>
    static bool FromProvenance(string     provenance, out ushort version, out DiskFlags flags, out ushort trackFlags,
                               out string thick,      out uint?  offset,  out uint?     pairOffset, out byte[] tail,
                               out int?   room)
    {
        offset     = null;
        pairOffset = null;
        tail       = null;
        room       = null;
        version    = 0;
        flags      = DiskFlags.None;
        trackFlags = 0;
        thick      = null;

        if(string.IsNullOrEmpty(provenance)) return false;

        try
        {
            using JsonDocument document = JsonDocument.Parse(provenance);
            JsonElement        root     = document.RootElement;

            if(root.ValueKind != JsonValueKind.Object                                             ||
               !root.TryGetProperty("format", out JsonElement format)                             ||
               format.ValueKind != JsonValueKind.String || format.GetString() != "86F"             ||
               !root.TryGetProperty("version", out JsonElement versionText)                       ||
               versionText.ValueKind != JsonValueKind.String                                      ||
               !root.TryGetProperty("diskFlags", out JsonElement disk)                            ||
               !disk.TryGetUInt16(out ushort diskValue)                                           ||
               !root.TryGetProperty("trackFlags", out JsonElement track)                          ||
               !track.TryGetUInt16(out trackFlags))
                return false;

            string[] parts = (versionText.GetString() ?? "").Split('.');

            if(parts.Length != 2                                                                   ||
               !byte.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out byte major) ||
               !byte.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out byte minor))
                return false;

            version = (ushort)(major << 8 | minor);
            flags   = (DiskFlags)diskValue;

            if(root.TryGetProperty("thick", out JsonElement layout) && layout.ValueKind == JsonValueKind.String)
                thick = layout.GetString();

            if(root.TryGetProperty("offset", out JsonElement at) && at.TryGetUInt32(out uint atValue))
                offset = atValue;

            if(root.TryGetProperty("pairOffset", out JsonElement pair) && pair.TryGetUInt32(out uint pairValue))
                pairOffset = pairValue;

            if(root.TryGetProperty("tail", out JsonElement bytes) && bytes.ValueKind == JsonValueKind.String)
                tail = Convert.FromHexString(bytes.GetString() ?? "");

            if(root.TryGetProperty("room", out JsonElement space) && space.TryGetInt32(out int spaceValue))
                room = spaceValue;

            return true;
        }
        catch(JsonException)
        {
            return false;
        }
        catch(FormatException)
        {
            return false;
        }
    }
}