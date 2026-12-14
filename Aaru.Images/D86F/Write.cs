// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Write.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disc image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Writes 86Box floppy images (86F).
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
using Aaru.CommonTypes.AaruMetadata;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;
using Aaru.Helpers;
using Aaru.Logging;

namespace Aaru.Images;

[SuppressMessage("ReSharper", "UnusedType.Global")]
public sealed partial class D86F
{
#region IWritableBitstreamImage Members

    /// <inheritdoc />
    public bool Create(string path, MediaType mediaType, Dictionary<string, string> options, ulong sectors,
                       uint   negativeSectors, uint overflowSectors, uint sectorSize)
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

        _tracks.Clear();
        _imageInfo.MediaType = mediaType;
        IsWriting            = true;
        ErrorMessage         = null;

        return true;
    }

    /// <inheritdoc />
    /// <remarks>
    ///     86F stores whole tracks of heads 0 and 1 with one index each, their weak cells and the changes of their cell
    ///     time, at most 848,768 cells a track. It has no place for sources or provenance, which are not kept, but a
    ///     bitstream read from an 86F image gets its flags back.
    /// </remarks>
    public ErrorNumber WriteBitstream(BitstreamInfo info, byte[] bits, uint[] indexOffsets, byte[] weakMask,
                                      BitstreamCellRun[] cellTimes, BitstreamSource[] sources, string provenance)
    {
        if(!IsWriting)
        {
            ErrorMessage = Localization.Image_is_not_opened_for_writing;

            return ErrorNumber.WriteError;
        }

        if(info.BitLength == 0 || bits is null || (ulong)bits.Length * 8 < info.BitLength)
        {
            ErrorMessage = Localization.Bitstream_has_fewer_bytes_than_its_length_needs;

            return ErrorNumber.InvalidArgument;
        }

        if(info.Head > 1 || info.SubTrack != 0 || info.Track >= TABLE_ENTRIES / 2)
        {
            ErrorMessage = string.Format(Localization.D86F_cannot_store_track_0_head_1_sub_track_2,
                                         info.Track,
                                         info.Head,
                                         info.SubTrack);

            return ErrorNumber.NotSupported;
        }

        if(indexOffsets?.Length > 1)
        {
            ErrorMessage = Localization.D86F_cannot_store_the_sector_holes_of_hard_sectored_tracks;

            return ErrorNumber.NotSupported;
        }

        if(info.BitLength > MAX_WORDS * 16)
        {
            ErrorMessage = string.Format(Localization.D86F_track_0_head_1_has_2_cells_but_stores_at_most_3,
                                         info.Track,
                                         info.Head,
                                         info.BitLength,
                                         MAX_WORDS * 16);

            return ErrorNumber.NotSupported;
        }

        ulong cellTime = info.NominalCellTime != 0 ? info.NominalCellTime : cellTimes?.FirstOrDefault().CellTime ?? 0;

        if(cellTime == 0)
        {
            ErrorMessage = Localization.D86F_needs_the_cell_time_of_the_track;

            return ErrorNumber.NotSupported;
        }

        int    length = (int)((info.BitLength + 7) / 8);
        byte[] stored = bits[..length];

        if(info.BitLength % 8 != 0) stored[^1] &= (byte)(0xFF << (int)(8 - info.BitLength % 8));

        byte[] weak = null;

        if(weakMask is not null)
        {
            weak = new byte[length];
            Array.Copy(weakMask, weak, Math.Min(length, weakMask.Length));

            if(info.BitLength % 8 != 0) weak[^1] &= (byte)(0xFF << (int)(8 - info.BitLength % 8));

            if(weak.All(static b => b == 0)) weak = null;
        }

        // Runs that only repeat the nominal cell time need no table
        BitstreamCellRun[] runs = cellTimes is { Length: > 0 } && cellTimes.Any(r => r.CellTime != cellTime)
                                      ? cellTimes.OrderBy(static r => r.FirstCell).ToArray()
                                      : null;

        BitstreamInfo kept = info;
        kept.NominalCellTime = cellTime;
        kept.IndexCount      = 1;
        kept.CellRunCount    = (uint)(runs?.Length ?? 0);
        kept.SourceCount     = 0;
        kept.WriteSplice     = 0;
        kept.Flags           = weak is null ? BitstreamFlags.None : BitstreamFlags.HasWeakMask;

        _tracks[(info.Head, info.Track)] = new Track
        {
            Info       = kept,
            Bits       = stored,
            Weak       = weak,
            Index      = indexOffsets is { Length: 1 } ? indexOffsets[0] % info.BitLength : 0,
            CellTimes  = runs,
            Provenance = provenance
        };

        ErrorMessage = null;

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public bool Close()
    {
        if(!IsWriting)
        {
            ErrorMessage = Localization.Image_is_not_opened_for_writing;

            return false;
        }

        if(_tracks.Count == 0)
        {
            ErrorMessage = Localization.There_are_no_tracks_to_write;

            return false;
        }

        int  sides   = (int)_tracks.Keys.Max(static k => k.head) + 1;
        int  tracks  = _tracks.Keys.Max(static k => k.track)     + 1;
        bool anyWeak = _tracks.Values.Any(static t => t.Weak is not null);

        // Every track's flags, and the disk's and version of the image the bitstreams were read from, if any
        Dictionary<(uint head, ushort track), ushort> trackFlags = [];

        foreach(((uint head, ushort track) key, Track track) in _tracks) trackFlags[key] = TrackFlagsFor(track);

        (ushort version, DiskFlags flags, string thick, bool imported) = DiskFlagsFor(trackFlags, sides, anyWeak);
        DiskFlags effective = Effective(flags, version);

        // A 48 tpi disk takes two tracks of the 96 tpi drive 86Box emulates; an image read keeps its layout
        if(!imported) thick ??= tracks <= MAX_THICK_TRACKS ? "doubled" : null;
        int positions = thick is null ? tracks : tracks * 2;

        if(positions > TABLE_ENTRIES / 2)
        {
            ErrorMessage = string.Format(Localization.D86F_cannot_store_track_0_head_1_sub_track_2, tracks - 1, 0, 0);

            return false;
        }

        int    entries = TABLE_ENTRIES / 2 * sides;
        byte[] table   = new byte[entries * 4];

        // Every record with its entry, in the order of the image the bitstreams were read from, else of the entries
        List<(int entry, byte[] record, long order)> records = [];

        for(int position = 0; position < positions; position++)
        {
            for(int h = 0; h < sides; h++)
            {
                ushort number = (ushort)(thick is null ? position : position / 2);
                bool   odd    = thick is not null && position % 2 == 1;
                int    entry  = position * sides + h;

                if(!_tracks.TryGetValue(((uint)h, number), out Track track)) continue;

                FromProvenance(track.Provenance, out _, out _, out _, out _, out uint? offset, out uint? pairOffset,
                               out _, out _);

                // An image read has the odd tracks it had
                if(odd && imported && pairOffset is null) continue;

                long order = imported ? (odd ? pairOffset : offset) ?? long.MaxValue : entry;

                byte[] record = odd && thick == "blank"
                                    ? BlankRecord(effective)
                                    : TrackRecord(track, trackFlags[((uint)h, number)], effective, imported);

                records.Add((entry, record, order));
            }
        }

        long written = HEADER_SIZE + table.Length;

        _writingStream.Seek(written, SeekOrigin.Begin);

        foreach((int entry, byte[] record, long _) in records.OrderBy(static r => r.order).ThenBy(static r => r.entry))
        {
            BitConverter.GetBytes((uint)written).CopyTo(table, entry * 4);
            _writingStream.Write(record, 0, record.Length);
            written += record.Length;
        }

        _header = new Header
        {
            signature = _signature,
            version   = version,
            flags     = flags
        };

        _writingStream.Seek(0, SeekOrigin.Begin);
        _writingStream.Write(Marshal.StructureToByteArrayLittleEndian(_header), 0, HEADER_SIZE);
        _writingStream.Write(table, 0, table.Length);
        _writingStream.SetLength(written);
        _writingStream.Flush();
        _writingStream.Close();

        IsWriting    = false;
        ErrorMessage = null;

        return true;
    }

    /// <inheritdoc />
    public bool SetImageInfo(ImageInfo imageInfo) => true;

    /// <inheritdoc />
    public bool SetDumpHardware(List<DumpHardware> dumpHardware) => false;

    /// <inheritdoc />
    public bool SetMetadata(Metadata metadata) => false;

#endregion

    /// <summary>
    ///     A track's flags: its encoding, its standard bit rate or the variable one when its cell time is no standard
    ///     one or changes along it, and 360 rpm if a revolution lasts about 1/6 s; a track read from an 86F image keeps
    ///     its encoding and rotation speed when they still agree with it
    /// </summary>
    static ushort TrackFlagsFor(Track track)
    {
        TrackEncoding encoding = ToTrackEncoding(track.Info.Encoding);
        bool read = FromProvenance(track.Provenance, out _, out DiskFlags original, out ushort flags, out _, out _,
                                   out _, out _, out _);

        if(read && ToFloppyEncoding(EncodingOf(flags), original) == track.Info.Encoding) encoding = EncodingOf(flags);

        double hz   = PICOSECONDS_PER_SECOND / track.Info.NominalCellTime;
        int    code = RATE_VARIABLE;

        if(track.CellTimes is null && !(read && (flags & 7) == RATE_VARIABLE))
        {
            foreach(int candidate in (int[])[0, 1, 2, 3, 5])
            {
                if(Math.Abs(hz - CodeHz(candidate, encoding)) > CodeHz(candidate, encoding) / 200.0) continue;

                code = candidate;

                break;
            }
        }

        int rpm;

        if(read)
            rpm = flags & 0xE0;
        else
        {
            double revolution = track.Info.BitLength / hz;
            rpm = revolution > 0 && 60 / revolution is > 330 and < 400 ? 0x20 : 0;
        }

        return (ushort)(rpm | (int)encoding << 3 | code);
    }

    /// <summary>
    ///     The version and disk flags to write: those of the 86F image the bitstreams were read from when every track
    ///     can be stored with them, else version 2.12 with each track's whole cell count, as 86Box recommends for
    ///     conversions; the hole by the fastest bit rate and surface cells if any track has weak cells. Also how the
    ///     image stored a 48 tpi disk, and whether every bitstream was read from the same 86F image.
    /// </summary>
    (ushort version, DiskFlags flags, string thick, bool imported) DiskFlagsFor(
        Dictionary<(uint head, ushort track), ushort> trackFlags, int sides, bool anyWeak)
    {
        ushort    version  = 0;
        DiskFlags original = DiskFlags.None;
        string    thick    = null;
        bool      same     = true;

        foreach(Track track in _tracks.Values)
        {
            if(!FromProvenance(track.Provenance, out ushort v, out DiskFlags f, out _, out string t, out _, out _,
                               out _, out _))
            {
                same = false;

                break;
            }

            if(version == 0)
            {
                version  = v;
                original = f;
                thick    = t;
            }
            else if(v != version || f != original || t != thick)
            {
                same = false;

                break;
            }
        }

        if(same && version is VERSION_2_11 or VERSION_2_12)
        {
            DiskFlags flags = original | (sides == 2 ? DiskFlags.TwoSides : DiskFlags.None);

            if(anyWeak) flags |= DiskFlags.SurfaceData;

            DiskFlags effective = Effective(flags, version);

            bool fits = _tracks.All(t => Fits(t.Value, trackFlags[t.Key], effective)) &&
                        (sides == 2) == original.HasFlag(DiskFlags.TwoSides);

            if(fits) return (version, flags, thick, true);
        }

        int fastest = trackFlags.Values.Select(static f => f & 7).Max(static code => code switch
                                                                                  {
                                                                                      0 => 1,
                                                                                      3 => 2,
                                                                                      5 => 3,
                                                                                      RATE_VARIABLE => 0,
                                                                                      _ => 0
                                                                                  });

        DiskFlags fresh = DiskFlags.ExtraBitCells | DiskFlags.SpeedUp | (DiskFlags)(fastest << 1);

        if(sides == 2) fresh |= DiskFlags.TwoSides;

        if(anyWeak) fresh |= DiskFlags.SurfaceData;

        return (VERSION_2_12, fresh, same ? thick : null, same);
    }

    /// <summary>Whether a track's length can be told with those disk flags</summary>
    static bool Fits(Track track, ushort trackFlags, DiskFlags flags)
    {
        if(TotalCount(flags)) return true;

        long nominal = NominalCells(trackFlags, flags, BaseRate(track));
        long extra   = track.Info.BitLength - nominal;

        if(!flags.HasFlag(DiskFlags.ExtraBitCells)) return extra == 0;

        return extra is >= -MAX_EXTRA_CELLS and <= MAX_EXTRA_CELLS &&
               (long)ArrayBytes(flags, (int)extra) * 8 >= track.Info.BitLength;
    }

    /// <summary>Base rate in cells per second of a track's nominal cell time</summary>
    static uint BaseRate(Track track) => (uint)Math.Round(PICOSECONDS_PER_SECOND / track.Info.NominalCellTime);

    /// <summary>A side of a track as the file stores it</summary>
    /// <param name="track">Bitstream</param>
    /// <param name="trackFlags">Flags of the track</param>
    /// <param name="effective">Flags of the disk, as its version means them</param>
    /// <param name="imported">
    ///     Whether the bitstreams were read from this image: the cells past the track's length and the room the
    ///     track had are restored
    /// </param>
    static byte[] TrackRecord(Track track, ushort trackFlags, DiskFlags effective, bool imported)
    {
        uint baseRate = BaseRate(track);

        int extra = TotalCount(effective)
                        ? (int)track.Info.BitLength
                        : (int)(track.Info.BitLength - NominalCells(trackFlags, effective, baseRate));

        int arrayBytes = ArrayBytes(effective, extra);

        byte[] tail = null;

        if(imported)
        {
            FromProvenance(track.Provenance, out _, out _, out _, out _, out _, out _, out tail, out int? room);

            if(room >= track.Bits.Length && room < arrayBytes) arrayBytes = room.Value;
        }

        using MemoryStream record = new();
        record.Write(BitConverter.GetBytes(trackFlags));

        if(effective.HasFlag(DiskFlags.ExtraBitCells)) record.Write(BitConverter.GetBytes(extra));

        record.Write(BitConverter.GetBytes(track.Index));

        byte[] cells = new byte[arrayBytes];
        Array.Copy(track.Bits, cells, Math.Min(track.Bits.Length, arrayBytes));

        // What the cells held past the length, as the image it was read from had it
        if(tail is not null)
        {
            int  first = (int)(track.Info.BitLength / 8);
            byte keep  = (byte)(0xFF << (int)(8 - track.Info.BitLength % 8));

            for(int i = 0; i < tail.Length && first + i < arrayBytes; i++)
                cells[first + i] = i == 0 && track.Info.BitLength % 8 != 0
                                       ? (byte)(cells[first] & keep | tail[0] & ~keep)
                                       : tail[i];
        }

        if(effective.HasFlag(DiskFlags.ReverseEndianness)) SwapPairs(cells);

        record.Write(cells);

        if(effective.HasFlag(DiskFlags.SurfaceData))
        {
            byte[] surface = new byte[arrayBytes];

            if(track.Weak is not null) Array.Copy(track.Weak, surface, Math.Min(track.Weak.Length, arrayBytes));

            if(effective.HasFlag(DiskFlags.ReverseEndianness)) SwapPairs(surface);

            record.Write(surface);
        }

        if((trackFlags & 7) != RATE_VARIABLE) return record.ToArray();

        // The clock table: base rate, then where the clock changes and how much faster it runs, 16.16
        double nominal = track.Info.NominalCellTime;

        BitstreamCellRun[] runs = track.CellTimes ?? [];

        record.Write(BitConverter.GetBytes(baseRate));
        record.Write(BitConverter.GetBytes((uint)runs.Length));

        foreach(BitstreamCellRun run in runs)
        {
            uint multiplier = run.CellTime == track.Info.NominalCellTime || run.CellTime == 0
                                  ? 0
                                  : (uint)Math.Round(CLOCK_ONE * nominal / run.CellTime);

            record.Write(BitConverter.GetBytes(run.FirstCell));
            record.Write(BitConverter.GetBytes(multiplier));
        }

        return record.ToArray();
    }

    /// <summary>
    ///     An empty track, double density MFM at 300 rpm, as 86Box leaves the odd tracks of a 48 tpi disk
    /// </summary>
    static byte[] BlankRecord(DiskFlags flags)
    {
        const ushort blankFlags = 0x0A;

        uint cells      = NominalCells(blankFlags, flags, 0);
        int  extra      = TotalCount(flags) ? (int)cells : 0;
        int  arrayBytes = ArrayBytes(flags, extra);

        using MemoryStream record = new();
        record.Write(BitConverter.GetBytes(blankFlags));

        if(flags.HasFlag(DiskFlags.ExtraBitCells)) record.Write(BitConverter.GetBytes(extra));

        record.Write(BitConverter.GetBytes(0u));
        record.Write(new byte[arrayBytes * (flags.HasFlag(DiskFlags.SurfaceData) ? 2 : 1)]);

        return record.ToArray();
    }
}