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
//     Writes PCE raw bitstream images (PRI).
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
using Aaru.CommonTypes;
using Aaru.CommonTypes.AaruMetadata;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;
using Aaru.Logging;

namespace Aaru.Images;

public sealed partial class PRI
{
#region IWritableBitstreamImage Members

    /// <inheritdoc />
    public bool Create(string path, MediaType mediaType, Dictionary<string, string> options, ulong sectors,
                       uint negativeSectors, uint overflowSectors, uint sectorSize)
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
        _imageInfo.Comments  = null;
        IsWriting            = true;
        ErrorMessage         = null;

        return true;
    }

    /// <inheritdoc />
    /// <remarks>
    ///     PRI stores whole tracks from the index, with their weak masks and cell time runs. A track whose index is not
    ///     its first cell is rotated to start there. It has no sub-tracks, sector holes, sources or provenance.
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

        if(info.SubTrack != 0)
        {
            ErrorMessage = string.Format(Localization.PCE_cannot_store_track_0_head_1_sub_track_2,
                                         info.Track,
                                         info.Head,
                                         info.SubTrack);

            return ErrorNumber.NotSupported;
        }

        if(indexOffsets?.Length > 1)
        {
            ErrorMessage = Localization.PCE_cannot_store_the_sector_holes_of_hard_sectored_tracks;

            return ErrorNumber.NotSupported;
        }

        ulong cellTime = info.NominalCellTime != 0 ? info.NominalCellTime : cellTimes?.FirstOrDefault().CellTime ?? 0;

        if(cellTime == 0)
        {
            ErrorMessage = Localization.PCE_needs_the_cell_time_of_the_track;

            return ErrorNumber.NotSupported;
        }

        // PRI tracks start at the index
        uint length = info.BitLength;
        uint index  = indexOffsets?.Length == 1 ? indexOffsets[0] % length : 0;

        byte[] stored = index == 0 ? bits[..(int)((length + 7) / 8)] : PceBits.Rotate(bits, length, index);

        // Cells past the bitstream's length are stored as no flux
        if(length % 8 != 0) stored[^1] &= (byte)(0xFF << (int)(8 - length % 8));

        byte[] weak = null;

        if(weakMask is not null && weakMask.Any(static b => b != 0))
        {
            byte[] mask = new byte[stored.Length];
            Array.Copy(weakMask, mask, Math.Min(mask.Length, weakMask.Length));

            weak = index == 0 ? mask : PceBits.Rotate(mask, length, index);

            if(length % 8 != 0) weak[^1] &= (byte)(0xFF << (int)(8 - length % 8));
        }

        BitstreamCellRun[] runs = cellTimes?.Where(r => r.FirstCell < length && r.CellTime != 0)
                                            .OrderBy(static r => r.FirstCell)
                                            .ToArray();

        if(runs is { Length: > 0 })
        {
            // From the first cell, at the track's cell time until the first run
            if(runs[0].FirstCell != 0)
            {
                runs =
                [
                    new BitstreamCellRun
                    {
                        FirstCell = 0,
                        CellTime  = cellTime
                    },
                    .. runs
                ];
            }

            runs = PceBits.Rotate(runs, length, index);

            // Runs all at the track's cell time say nothing
            if(runs.All(r => r.CellTime == cellTime)) runs = null;
        }
        else
            runs = null;

        BitstreamInfo kept = info;
        kept.NominalCellTime = cellTime;
        kept.IndexCount      = 1;
        kept.CellRunCount    = (uint)(runs?.Length ?? 0);
        kept.SourceCount     = 0;
        kept.Flags           = weak is null ? BitstreamFlags.None : BitstreamFlags.HasWeakMask;
        kept.WriteSplice     = 0;

        _tracks[(info.Head, info.Track)] = new Track
        {
            Info      = kept,
            Bits      = stored,
            Weak      = weak,
            CellTimes = runs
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

        _writingStream.Seek(0, SeekOrigin.Begin);

        byte[] header = new byte[4];
        BinaryPrimitives.WriteUInt16BigEndian(header, VERSION);
        PceChunks.Write(_writingStream, CHUNK_PRI, header);
        PceChunks.WriteComment(_writingStream, _imageInfo.Comments);

        // By cylinder, then head, as PCE writes them
        foreach(KeyValuePair<(uint head, ushort track), Track> pair in
                _tracks.OrderBy(static t => t.Key.track).ThenBy(static t => t.Key.head))
        {
            Track  track    = pair.Value;
            uint   length   = track.Info.BitLength;
            ulong  cellTime = track.Info.NominalCellTime;
            uint   clock    = (uint)Math.Min(uint.MaxValue, (PICOSECONDS_PER_SECOND + cellTime / 2) / cellTime);
            byte[] trak     = new byte[16];

            BinaryPrimitives.WriteUInt32BigEndian(trak,             pair.Key.track);
            BinaryPrimitives.WriteUInt32BigEndian(trak.AsSpan(4),  pair.Key.head);
            BinaryPrimitives.WriteUInt32BigEndian(trak.AsSpan(8),  length);
            BinaryPrimitives.WriteUInt32BigEndian(trak.AsSpan(12), clock);
            PceChunks.Write(_writingStream, PceChunks.TRAK, trak);
            PceChunks.Write(_writingStream, PceChunks.DATA, track.Bits.AsSpan(0, (int)((length + 7) / 8)));

            if(track.Weak is not null) PceChunks.Write(_writingStream, PceChunks.WEAK, WeakEntries(track.Weak, length));

            if(track.CellTimes is not null)
                PceChunks.Write(_writingStream, CHUNK_BCLK, ClockEntries(track.CellTimes, cellTime));
        }

        PceChunks.Write(_writingStream, PceChunks.END, []);

        _writingStream.SetLength(_writingStream.Position);
        _writingStream.Flush();
        _writingStream.Close();

        IsWriting    = false;
        ErrorMessage = null;

        return true;
    }

    /// <inheritdoc />
    public bool SetImageInfo(ImageInfo imageInfo)
    {
        // The comments are kept as a TEXT chunk
        _imageInfo.Comments = imageInfo.Comments;

        return true;
    }

    /// <inheritdoc />
    public bool SetDumpHardware(List<DumpHardware> dumpHardware) => false;

    /// <inheritdoc />
    public bool SetMetadata(Metadata metadata) => false;

#endregion

    /// <summary>The WEAK chunk of a weak mask: offset and 32 cells from it, for each 32 cells with a weak one</summary>
    static byte[] WeakEntries(byte[] weak, uint length)
    {
        List<byte> entries = [];
        byte[]     entry   = new byte[8];

        for(uint offset = 0; offset < length; offset += 32)
        {
            uint mask = 0;

            for(int i = 0; i < 32 && offset + i < length; i++)
            {
                uint cell = offset + (uint)i;

                if((weak[cell >> 3] & 0x80 >> (int)(cell & 7)) != 0) mask |= 0x80000000u >> i;
            }

            if(mask == 0) continue;

            BinaryPrimitives.WriteUInt32BigEndian(entry,            offset);
            BinaryPrimitives.WriteUInt32BigEndian(entry.AsSpan(4), mask);
            entries.AddRange(entry);
        }

        return entries.ToArray();
    }

    /// <summary>The BCLK chunk of cell time runs: offset and rate in 65536ths of the track's, 0 the track's</summary>
    static byte[] ClockEntries(BitstreamCellRun[] runs, ulong cellTime)
    {
        List<byte> entries = [];
        byte[]     entry   = new byte[8];
        ulong      current = cellTime;

        foreach(BitstreamCellRun run in runs)
        {
            if(run.CellTime == current) continue;

            // A cell time t of the track's T is a rate T / t of the track's
            ulong value = run.CellTime == cellTime ? 0 : (cellTime * CLOCK_UNIT + run.CellTime / 2) / run.CellTime;

            BinaryPrimitives.WriteUInt32BigEndian(entry,            run.FirstCell);
            BinaryPrimitives.WriteUInt32BigEndian(entry.AsSpan(4), (uint)Math.Min(value, uint.MaxValue));
            entries.AddRange(entry);
            current = run.CellTime;
        }

        return entries.ToArray();
    }
}