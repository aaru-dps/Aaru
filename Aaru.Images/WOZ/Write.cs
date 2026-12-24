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
//     Writes Applesauce WOZ and MOOF bitstream images.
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
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using Aaru.CommonTypes;
using Aaru.CommonTypes.AaruMetadata;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;
using Aaru.Flux;
using Aaru.Logging;
using Version = Aaru.CommonTypes.Interop.Version;

namespace Aaru.Images;

public abstract partial class ApplesauceBitstreamImage
{
    /// <summary>Whether a media type is of 5.25" disks, mapped by quarter track; null if it does not tell</summary>
    static bool? QuarterTracksOf(MediaType mediaType)
    {
        return mediaType switch
               {
                   MediaType.Apple32SS or MediaType.Apple32DS or MediaType.Apple33SS or MediaType.Apple33DS => true,
                   MediaType.Unknown => null,
                   _ => false
               };
    }

    /// <inheritdoc cref="Aaru.CommonTypes.Interfaces.IBaseWritableImage.Create" />
    public bool Create(string path, MediaType mediaType, Dictionary<string, string> options, ulong sectors,
                       uint negativeSectors, uint overflowSectors, uint sectorSize)
    {
        if(!SupportedMediaTypes.Contains(mediaType))
        {
            ErrorMessage = string.Format(Localization.Unsupported_media_format_0, mediaType);

            return false;
        }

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
        _aliases.Clear();
        _fluxTracks.Clear();
        _fluxAliases.Clear();
        _pendingIndex.Clear();
        _pendingData.Clear();
        _metadata            = null;
        _writingMediaType    = mediaType;
        _imageInfo.MediaType = mediaType;
        IsWriting            = true;
        ErrorMessage         = null;

        return true;
    }

    /// <summary>Checks a position can be stored, setting the error message when it cannot</summary>
    ErrorNumber CheckPosition(uint head, ushort track, byte subTrack)
    {
        if(!IsWriting)
        {
            ErrorMessage = Localization.Image_is_not_opened_for_writing;

            return ErrorNumber.WriteError;
        }

        bool? quarterTracks = Family == ApplesauceFamily.Moof ? false : QuarterTracksOf(_writingMediaType);

        if(head > 1 || head > 0 && quarterTracks == true)
        {
            ErrorMessage = Localization.Applesauce_stores_one_side_of_525_and_two_of_35_disks;

            return ErrorNumber.NotSupported;
        }

        if(subTrack > 3 || subTrack > 0 && (quarterTracks == false || head > 0))
        {
            ErrorMessage = Localization.Applesauce_stores_quarter_tracks_of_525_disks_only;

            return ErrorNumber.NotSupported;
        }

        if((subTrack > 0 || quarterTracks == true) && track * 4 + subTrack >= MAP_ENTRIES ||
           subTrack == 0 && quarterTracks != true && track * 2 + head >= MAP_ENTRIES)
        {
            ErrorMessage = string.Format(Localization.Applesauce_cannot_store_track_0, track);

            return ErrorNumber.NotSupported;
        }

        return ErrorNumber.NoError;
    }

    /// <inheritdoc cref="Aaru.CommonTypes.Interfaces.IWritableBitstreamImage.WriteBitstream" />
    /// <remarks>
    ///     The format stores Apple's GCR encodings (and MFM in MOOF), whole tracks at one bit timing for the whole
    ///     disk, the index at the first cell or nowhere. It has no place for weak masks, sources or provenance.
    /// </remarks>
    public ErrorNumber WriteBitstream(BitstreamInfo info, byte[] bits, uint[] indexOffsets, byte[] weakMask,
                                      BitstreamCellRun[] cellTimes, BitstreamSource[] sources, string provenance)
    {
        ErrorNumber errno = CheckPosition(info.Head, info.Track, info.SubTrack);

        if(errno != ErrorNumber.NoError) return errno;

        if(info.BitLength == 0 || bits is null || (ulong)bits.Length * 8 < info.BitLength)
        {
            ErrorMessage = Localization.Bitstream_has_fewer_bytes_than_its_length_needs;

            return ErrorNumber.InvalidArgument;
        }

        if((ulong)(info.BitLength + 7) / 8 > ushort.MaxValue * (ulong)BLOCK_SIZE)
        {
            ErrorMessage = string.Format(Localization.Applesauce_cannot_store_track_0, info.Track);

            return ErrorNumber.NotSupported;
        }

        if(indexOffsets?.Length > 1)
        {
            ErrorMessage = Localization.Applesauce_cannot_store_the_sector_holes_of_hard_sectored_tracks;

            return ErrorNumber.NotSupported;
        }

        if(cellTimes?.Select(static r => r.CellTime).Distinct().Count() > 1)
        {
            ErrorMessage = Localization.Applesauce_cannot_store_tracks_whose_cell_time_changes;

            return ErrorNumber.NotSupported;
        }

        bool encodingFits = Family == ApplesauceFamily.Moof
                                ? info.Encoding is FloppyEncoding.Unknown or FloppyEncoding.SonyGcr
                                                    or FloppyEncoding.Mfm
                                : info.Encoding is FloppyEncoding.Unknown or FloppyEncoding.AppleGcr53
                                                    or FloppyEncoding.AppleGcr62 or FloppyEncoding.SonyGcr;

        if(!encodingFits)
        {
            ErrorMessage = string.Format(Localization.Applesauce_cannot_store_0_tracks, info.Encoding);

            return ErrorNumber.NotSupported;
        }

        ulong cellTime = info.NominalCellTime != 0 ? info.NominalCellTime : cellTimes?.FirstOrDefault().CellTime ?? 0;
        ulong timing   = (cellTime + TICK_PICOSECONDS / 2) / TICK_PICOSECONDS;

        if(timing is 0 or > byte.MaxValue)
        {
            ErrorMessage = Localization.Applesauce_needs_the_cell_time_of_the_track;

            return ErrorNumber.NotSupported;
        }

        // One bit timing for the whole disk: tracks within 10% of the first one's
        if(_tracks.Count > 0)
        {
            ulong first = _tracks.Values.First().Info.NominalCellTime;

            if(Math.Abs((double)cellTime - first) > first / 10.0)
            {
                ErrorMessage = string.Format(Localization.Applesauce_stores_one_bit_timing_0_ns_differs_from_1_ns,
                                             cellTime / 1000, first / 1000);

                return ErrorNumber.NotSupported;
            }
        }

        // Tracks start at the index, when there is one
        uint   index  = indexOffsets?.Length == 1 ? indexOffsets[0] % info.BitLength : 0;
        byte[] stored = index == 0 ? bits[..(int)((info.BitLength + 7) / 8)] : Rotate(bits, info.BitLength, index);

        // Cells past the bitstream's length are stored as no flux
        if(info.BitLength % 8 != 0) stored[^1] &= (byte)(0xFF << (int)(8 - info.BitLength % 8));

        BitstreamInfo kept = info;
        kept.NominalCellTime = cellTime;
        kept.IndexCount      = (ushort)(indexOffsets?.Length == 1 ? 1 : 0);
        kept.CellRunCount    = 0;
        kept.SourceCount     = 0;

        if(index != 0 && (kept.Flags & BitstreamFlags.HasWriteSplice) != 0)
            kept.WriteSplice = (info.WriteSplice + info.BitLength - index) % info.BitLength;

        if(Family == ApplesauceFamily.Moof) kept.Flags &= ~BitstreamFlags.HasWriteSplice;

        kept.Flags &= BitstreamFlags.HasWriteSplice;

        _tracks[(info.Head, info.Track, info.SubTrack)] = new Track
        {
            Info       = kept,
            Bits       = stored,
            Indexed    = indexOffsets?.Length == 1,
            Provenance = provenance
        };

        ErrorMessage = null;

        return ErrorNumber.NoError;
    }

    /// <inheritdoc cref="Aaru.CommonTypes.Interfaces.IWritableFluxImage.WriteFluxCapture" />
    /// <remarks>
    ///     A flux track is one revolution at ticks of 125 ns, looped: the first revolution between two index pulses (or
    ///     from the start of the capture to the only one) is kept. One capture per track.
    /// </remarks>
    public ErrorNumber WriteFluxCapture(ulong indexResolution, ulong dataResolution, byte[] indexBuffer,
                                        byte[] dataBuffer, uint head, ushort track, byte subTrack, uint captureIndex)
    {
        ErrorNumber errno = CheckPosition(head, track, subTrack);

        if(errno != ErrorNumber.NoError) return errno;

        if(captureIndex != 0)
        {
            ErrorMessage = Localization.Applesauce_keeps_one_flux_capture_per_track;

            return ErrorNumber.NotSupported;
        }

        if(indexResolution == 0 || dataResolution == 0 || dataBuffer is null)
        {
            ErrorMessage = Localization.Applesauce_needs_a_whole_revolution_between_index_pulses;

            return ErrorNumber.InvalidArgument;
        }

        // Index pulses and transitions, in picoseconds from the start of the capture
        List<ulong> pulses = [];
        ulong       time   = 0;

        foreach(uint ticks in FluxCodec.Decode(indexBuffer))
        {
            time += ticks * indexResolution;
            pulses.Add(time);
        }

        ulong start, end;

        if(pulses.Count >= 2)
        {
            start = pulses[0];
            end   = pulses[1];
        }
        else if(pulses.Count == 1 && pulses[0] > 0)
        {
            start = 0;
            end   = pulses[0];
        }
        else
        {
            ErrorMessage = Localization.Applesauce_needs_a_whole_revolution_between_index_pulses;

            return ErrorNumber.NotSupported;
        }

        ulong       length      = (end - start + TICK_PICOSECONDS / 2) / TICK_PICOSECONDS;
        List<ulong> transitions = [];
        time = 0;

        foreach(uint ticks in FluxCodec.Decode(dataBuffer))
        {
            time += ticks * dataResolution;

            if(time <= start) continue;

            if(time > end) break;

            transitions.Add(Math.Min((time - start + TICK_PICOSECONDS / 2) / TICK_PICOSECONDS, length));
        }

        if(transitions.Count == 0 || length > uint.MaxValue)
        {
            ErrorMessage = Localization.Applesauce_needs_a_whole_revolution_between_index_pulses;

            return ErrorNumber.NotSupported;
        }

        // Looped: the first transition counts from the last one, across the end of the revolution
        List<uint> intervals = [(uint)(transitions[0] + length - transitions[^1])];

        for(int i = 1; i < transitions.Count; i++)
        {
            // Two transitions in the same tick are one
            if(transitions[i] > transitions[i - 1]) intervals.Add((uint)(transitions[i] - transitions[i - 1]));
        }

        if(intervals[0] == 0) intervals.RemoveAt(0);

        _fluxTracks[(head, track, subTrack)] = new StoredFlux
        {
            Data = FluxCodec.Encode(intervals)
        };

        ErrorMessage = null;

        return ErrorNumber.NoError;
    }

    /// <inheritdoc cref="Aaru.CommonTypes.Interfaces.IWritableFluxImage.WriteFluxIndexCapture" />
    public ErrorNumber WriteFluxIndexCapture(ulong resolution, byte[] index, uint head, ushort track, byte subTrack,
                                             uint captureIndex)
    {
        ErrorNumber errno = CheckPosition(head, track, subTrack);

        if(errno != ErrorNumber.NoError) return errno;

        if(captureIndex != 0)
        {
            ErrorMessage = Localization.Applesauce_keeps_one_flux_capture_per_track;

            return ErrorNumber.NotSupported;
        }

        if(!_pendingData.Remove((head, track, subTrack), out (ulong resolution, byte[] buffer) data))
        {
            _pendingIndex[(head, track, subTrack)] = (resolution, index);

            return ErrorNumber.NoError;
        }

        return WriteFluxCapture(resolution, data.resolution, index, data.buffer, head, track, subTrack, captureIndex);
    }

    /// <inheritdoc cref="Aaru.CommonTypes.Interfaces.IWritableFluxImage.WriteFluxDataCapture" />
    public ErrorNumber WriteFluxDataCapture(ulong resolution, byte[] data, uint head, ushort track, byte subTrack,
                                            uint captureIndex)
    {
        ErrorNumber errno = CheckPosition(head, track, subTrack);

        if(errno != ErrorNumber.NoError) return errno;

        if(captureIndex != 0)
        {
            ErrorMessage = Localization.Applesauce_keeps_one_flux_capture_per_track;

            return ErrorNumber.NotSupported;
        }

        if(!_pendingIndex.Remove((head, track, subTrack), out (ulong resolution, byte[] buffer) index))
        {
            _pendingData[(head, track, subTrack)] = (resolution, data);

            return ErrorNumber.NoError;
        }

        return WriteFluxCapture(index.resolution, resolution, index.buffer, data, head, track, subTrack, captureIndex);
    }

    /// <summary>Whether the tracks written are of a 5.25" disk, mapped by quarter track</summary>
    bool WrittenQuarterTracks()
    {
        if(Family == ApplesauceFamily.Moof) return false;

        bool? known = QuarterTracksOf(_writingMediaType);

        if(known.HasValue) return known.Value;

        // 5.25" disks have one side, Apple's 4 µs cells and its 5.25" encodings
        return _tracks.Keys.All(static k => k.head == 0)     &&
               _fluxTracks.Keys.All(static k => k.head == 0) &&
               _tracks.Values.All(static t => t.Info.Encoding != FloppyEncoding.SonyGcr &&
                                              t.Info.NominalCellTime >= 3 * 1000 * 1000);
    }

    /// <summary>
    ///     The track map of the tracks given: each at its own entry, and where its provenance says the image it came
    ///     from mapped it, or else at the quarter tracks next to a whole track when no other track is there
    /// </summary>
    /// <param name="homes">Each track's own entry, and the entries its provenance maps it to, or null</param>
    /// <param name="quarterTracks">Whether the map is by quarter track</param>
    static byte[] BuildMap(List<(int home, int[] positions, byte entry)> homes, bool quarterTracks)
    {
        byte[]       map   = new byte[MAP_ENTRIES];
        HashSet<int> owned = homes.Select(static h => h.home).ToHashSet();

        Array.Fill(map, NO_TRACK);

        foreach((int home, _, byte entry) in homes) map[home] = entry;

        foreach((int home, int[] positions, byte entry) in homes)
        {
            if(positions is not null)
            {
                foreach(int p in positions.Where(static p => p is >= 0 and < MAP_ENTRIES))
                {
                    if(map[p] == NO_TRACK) map[p] = entry;
                }

                continue;
            }

            if(!quarterTracks || home % 4 != 0) continue;

            // A whole track is read from the quarter tracks beside it, unless another track is there or next to them
            foreach(int p in new[] { home - 1, home + 1 })
            {
                if(p is < 0 or >= MAP_ENTRIES || map[p] != NO_TRACK) continue;

                if(owned.Contains(p - 1) && p - 1 != home || owned.Contains(p + 1) && p + 1 != home) continue;

                map[p] = entry;
            }
        }

        return map;
    }

    /// <inheritdoc cref="Aaru.CommonTypes.Interfaces.IBaseWritableImage.Close" />
    public bool Close()
    {
        if(!IsWriting)
        {
            ErrorMessage = Localization.Image_is_not_opened_for_writing;

            return false;
        }

        if(_tracks.Count == 0 && _fluxTracks.Count == 0)
        {
            ErrorMessage = Localization.There_are_no_tracks_to_write;

            return false;
        }

        bool quarterTracks = WrittenQuarterTracks();

        if(quarterTracks && _tracks.Keys.Concat(_fluxTracks.Keys).Any(static k => k.head > 0) ||
           !quarterTracks && _tracks.Keys.Concat(_fluxTracks.Keys).Any(static k => k.subTrack > 0))
        {
            ErrorMessage = Localization.Applesauce_stores_quarter_tracks_of_525_disks_only;

            return false;
        }

        // What the image the tracks came from said about the disk
        JsonDocument original = null;

        foreach(Track track in _tracks.Values)
        {
            original = ParseProvenance(track.Provenance);

            if(original is not null) break;
        }

        // Every track's cells or flux, once; identical tracks share an entry
        List<byte[]>                                       entries = [];
        List<uint>                                         counts  = [];
        List<bool>                                         isFlux  = [];
        List<(int home, int[] positions, byte entry)>      bitMap  = [];
        List<(int home, int[] positions, byte entry)>      fluxMap = [];
        Dictionary<int, (byte[] writ, Track track, int position)> writs = [];

        foreach(((uint head, ushort track, byte subTrack) key, Track track) in _tracks)
        {
            int entry = -1;

            for(int e = 0; e < entries.Count; e++)
            {
                if(isFlux[e] || counts[e] != track.Info.BitLength || !entries[e].SequenceEqual(track.Bits)) continue;

                entry = e;

                break;
            }

            if(entry < 0)
            {
                if(entries.Count == MAP_ENTRIES)
                {
                    ErrorMessage = Localization.Applesauce_stores_at_most_160_tracks;

                    return false;
                }

                entry = entries.Count;
                entries.Add(track.Bits);
                counts.Add(track.Info.BitLength);
                isFlux.Add(false);
            }

            int          home       = ToPosition(key.head, key.track, key.subTrack, quarterTracks);
            JsonDocument provenance = ParseProvenance(track.Provenance);
            int[]        positions  = null;

            // The quarter tracks the image the track came from read it at, as long as it is listed at one of them
            if(provenance?.RootElement.TryGetProperty("positions", out JsonElement listed) == true &&
               listed.ValueKind == JsonValueKind.Array                                          &&
               Number(provenance, "diskType", -1) == Number(original, "diskType", -2))
            {
                int[] read = listed.EnumerateArray()
                                   .Where(static p => p.ValueKind == JsonValueKind.Number)
                                   .Select(static p => p.GetInt32())
                                   .ToArray();

                if(read.Contains(home)) positions = read;
            }

            bitMap.Add((home, positions, (byte)entry));

            if(Family == ApplesauceFamily.Woz && (track.Info.Flags & BitstreamFlags.HasWriteSplice) != 0)
            {
                byte[] writ = null;

                if(provenance?.RootElement.TryGetProperty("writ", out JsonElement hex) == true &&
                   hex.ValueKind == JsonValueKind.String)
                {
                    try
                    {
                        writ = Convert.FromHexString(hex.GetString() ?? "");
                    }
                    catch(FormatException) {}
                }

                writs[home] = (writ, track, home);
            }

            provenance?.Dispose();
        }

        foreach(((uint head, ushort track, byte subTrack) key, StoredFlux flux) in _fluxTracks)
        {
            if(entries.Count == MAP_ENTRIES)
            {
                ErrorMessage = Localization.Applesauce_stores_at_most_160_tracks;

                return false;
            }

            int home = ToPosition(key.head, key.track, key.subTrack, quarterTracks);

            fluxMap.Add((home, flux.Positions, (byte)entries.Count));
            entries.Add(flux.Data);
            counts.Add((uint)flux.Data.Length);
            isFlux.Add(true);
        }

        byte[] tmap     = BuildMap(bitMap, quarterTracks);
        byte[] fluxTmap = fluxMap.Count > 0 ? BuildMap(fluxMap, quarterTracks) : null;

        // The track entries and their data, from block 3
        byte[] trks         = new byte[MAP_ENTRIES * TRK_SIZE];
        int    block        = FIRST_TRACK_BLOCK;
        ushort largest      = 0;
        ushort largestFlux  = 0;

        for(int e = 0; e < entries.Count; e++)
        {
            ushort blocks = (ushort)((entries[e].Length + BLOCK_SIZE - 1) / BLOCK_SIZE);

            if(block + blocks > ushort.MaxValue)
            {
                ErrorMessage = Localization.Image_is_too_large_for_Applesauce;

                return false;
            }

            BitConverter.GetBytes((ushort)block).CopyTo(trks, e * TRK_SIZE);
            BitConverter.GetBytes(blocks).CopyTo(trks, e * TRK_SIZE + 2);
            BitConverter.GetBytes(counts[e]).CopyTo(trks, e * TRK_SIZE + 4);
            block += blocks;

            if(isFlux[e])
                largestFlux = Math.Max(largestFlux, blocks);
            else
                largest = Math.Max(largest, blocks);
        }

        // The disk, as the image the tracks came from said, else as the tracks tell
        byte timing = (byte)_tracks.Values.Select(static t => (t.Info.NominalCellTime + TICK_PICOSECONDS / 2) /
                                                              TICK_PICOSECONDS)
                                   .GroupBy(static t => t)
                                   .OrderByDescending(static g => g.Count())
                                   .Select(static g => g.Key)
                                   .DefaultIfEmpty(0UL)
                                   .First();

        uint sides = quarterTracks ? 1u : _tracks.Keys.Concat(_fluxTracks.Keys).Max(static k => k.head) + 1;

        if(!quarterTracks && _writingMediaType is MediaType.AppleSonyDS or MediaType.DOS_35_HD) sides = 2;

        byte diskType;

        if(Family == ApplesauceFamily.Woz)
            diskType = (byte)(quarterTracks ? WozDiskType.Disk525 : WozDiskType.Disk35);
        else
        {
            diskType = _writingMediaType switch
                       {
                           MediaType.AppleSonySS   => (byte)MoofDiskType.SsddGcr,
                           MediaType.AppleSonyDS   => (byte)MoofDiskType.DsddGcr,
                           MediaType.DOS_35_HD     => (byte)MoofDiskType.DshdMfm,
                           MediaType.AppleFileWare => (byte)MoofDiskType.Twiggy,
                           _ => _tracks.Values.Any(static t => t.Info.Encoding == FloppyEncoding.Mfm) ||
                                timing is > 0 and <= TIMING_MFM + 2
                                    ? (byte)MoofDiskType.DshdMfm
                                    : sides > 1
                                        ? (byte)MoofDiskType.DsddGcr
                                        : (byte)MoofDiskType.SsddGcr
                       };
        }

        if(original is not null && Number(original, "diskType", diskType) != diskType) original = null;

        byte bootSector = (byte)Number(original, "bootSectorFormat", -1);

        if(original is null && quarterTracks)
        {
            HashSet<FloppyEncoding> found = _tracks.Where(static t => t.Key.track == 0)
                                                   .Select(static t => t.Value.Info.Encoding)
                                                   .ToHashSet();

            bootSector = (byte)((found.Contains(FloppyEncoding.AppleGcr62) ? 1 : 0) |
                                (found.Contains(FloppyEncoding.AppleGcr53) ? 2 : 0));
        }
        else if(original is null) bootSector = 0;

        bool synchronized = _tracks.Count > 0 ? _tracks.Values.All(static t => t.Indexed)
                                              : Boolean(original, "synchronized", false);

        // The file: header, INFO, TMAP, TRKS and its blocks, FLUX on a block of its own, WRIT, META
        using MemoryStream file = new();

        file.Write(Family == ApplesauceFamily.Woz ? "WOZ2"u8 : "MOOF"u8);
        file.Write(_headerTail);
        file.Write(new byte[4]);

        byte[] info = new byte[INFO_SIZE];
        info[1] = diskType;
        info[2] = (byte)(Boolean(original, "writeProtected", false) ? 1 : 0);
        info[3] = (byte)(synchronized ? 1 : 0);

        byte[] creator = Encoding.UTF8.GetBytes("Aaru v" + Version.GetVersion());
        Array.Fill(info, (byte)' ', 5, CREATOR_SIZE);
        Array.Copy(creator, 0, info, 5, Math.Min(creator.Length, CREATOR_SIZE));

        if(Family == ApplesauceFamily.Woz)
        {
            info[0] = (byte)(fluxMap.Count > 0 ? 3 : 2);
            info[4] = (byte)(Boolean(original, "cleaned", false) ? 1 : 0);
            info[37] = (byte)sides;
            info[38] = bootSector;
            info[39] = timing;
            BitConverter.GetBytes((ushort)Number(original, "compatibleHardware", 0)).CopyTo(info, 40);
            BitConverter.GetBytes((ushort)Number(original, "requiredRam", 0)).CopyTo(info, 42);
            BitConverter.GetBytes(largest).CopyTo(info, 44);
        }
        else
        {
            info[0] = 1;
            info[4] = timing;
            BitConverter.GetBytes(largest).CopyTo(info, 38);
        }

        WriteChunk(file, _infoId, info);
        WriteChunk(file, _tmapId, tmap);

        file.Write(_trksId);
        file.Write(BitConverter.GetBytes((uint)(trks.Length + (block - FIRST_TRACK_BLOCK) * BLOCK_SIZE)));
        file.Write(trks);

        foreach(byte[] entry in entries)
        {
            file.Write(entry);
            file.Write(new byte[(BLOCK_SIZE - entry.Length % BLOCK_SIZE) % BLOCK_SIZE]);
        }

        if(fluxTmap is not null)
        {
            ushort fluxBlock = (ushort)(file.Position / BLOCK_SIZE);

            WriteChunk(file, _fluxId, fluxTmap);

            byte[] buffer = file.GetBuffer();
            int    at     = HEADER_SIZE + CHUNK_HEADER_SIZE;

            if(Family == ApplesauceFamily.Woz)
            {
                BitConverter.GetBytes(fluxBlock).CopyTo(buffer, at + 46);
                BitConverter.GetBytes(largestFlux).CopyTo(buffer, at + 48);
            }
            else
            {
                BitConverter.GetBytes(fluxBlock).CopyTo(buffer, at + 40);
                BitConverter.GetBytes(largestFlux).CopyTo(buffer, at + 42);
            }
        }

        if(writs.Count > 0) WriteChunk(file, _writId, BuildWrit(writs, tmap, quarterTracks));

        string meta = BuildMeta();

        if(meta is not null) WriteChunk(file, _metaId, Encoding.UTF8.GetBytes(meta));

        byte[] image = file.ToArray();
        BitConverter.GetBytes(Crc(image, HEADER_SIZE, image.Length - HEADER_SIZE)).CopyTo(image, 8);

        original?.Dispose();

        _writingStream.Seek(0, SeekOrigin.Begin);
        _writingStream.Write(image, 0, image.Length);
        _writingStream.SetLength(image.Length);
        _writingStream.Flush();
        _writingStream.Close();

        IsWriting    = false;
        ErrorMessage = null;

        return true;
    }

    /// <summary>Writes a chunk: its identifier, size and data</summary>
    static void WriteChunk(Stream file, byte[] id, byte[] data)
    {
        file.Write(id);
        file.Write(BitConverter.GetBytes((uint)data.Length));
        file.Write(data);
    }

    /// <summary>
    ///     The WRIT chunk: the entry of the image a track came from when it still writes the same cells, else one write
    ///     of the whole track from its write splice, with no leader
    /// </summary>
    static byte[] BuildWrit(Dictionary<int, (byte[] writ, Track track, int position)> writs, byte[] tmap,
                            bool quarterTracks)
    {
        using MemoryStream chunk = new();

        foreach((int home, (byte[] writ, Track track, _)) in writs.OrderBy(static w => w.Key))
        {
            byte[] cells = track.Bits.AsSpan(0, (int)((track.Info.BitLength + 7) / 8)).ToArray();
            uint   crc   = Crc(cells, 0, cells.Length);

            if(writ is { Length: >= WTRK_HEADER_SIZE }                                &&
               writ.Length == WTRK_HEADER_SIZE + writ[1] * WCMD_SIZE                  &&
               BitConverter.ToUInt32(writ, 4) == crc                                  &&
               writ[0] < MAP_ENTRIES && tmap[writ[0]] == tmap[home])
            {
                chunk.Write(writ);

                continue;
            }

            byte[] entry = new byte[WTRK_HEADER_SIZE + WCMD_SIZE];
            entry[0] = (byte)home;
            entry[1] = 1;
            BitConverter.GetBytes(crc).CopyTo(entry, 4);
            BitConverter.GetBytes(track.Info.WriteSplice).CopyTo(entry, WTRK_HEADER_SIZE);
            BitConverter.GetBytes(track.Info.BitLength).CopyTo(entry, WTRK_HEADER_SIZE + 4);
            chunk.Write(entry);
        }

        return chunk.ToArray();
    }

    /// <inheritdoc cref="Aaru.CommonTypes.Interfaces.IBaseWritableImage.SetImageInfo" />
    public bool SetImageInfo(ImageInfo imageInfo)
    {
        _imageInfo.MediaTitle    = imageInfo.MediaTitle;
        _imageInfo.Comments      = imageInfo.Comments;
        _imageInfo.Creator       = imageInfo.Creator;
        _imageInfo.MediaSequence = imageInfo.MediaSequence;

        return true;
    }

    /// <inheritdoc cref="Aaru.CommonTypes.Interfaces.IBaseWritableImage.SetDumpHardware" />
    public bool SetDumpHardware(List<DumpHardware> dumpHardware)
    {
        return false;
    }

    /// <inheritdoc cref="Aaru.CommonTypes.Interfaces.IBaseWritableImage.SetMetadata" />
    public bool SetMetadata(Metadata metadata)
    {
        _metadata = metadata;

        return true;
    }
}