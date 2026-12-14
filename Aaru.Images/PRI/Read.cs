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
//     Reads PCE raw bitstream images (PRI).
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
using System.Text;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Logging;

namespace Aaru.Images;

public sealed partial class PRI
{
#region IBitstreamImage Members

    /// <inheritdoc />
    public ErrorNumber Open(IFilter imageFilter)
    {
        Stream stream = imageFilter.GetDataForkStream();

        if(!PceChunks.ReadHeader(stream, CHUNK_PRI, 4, out byte[] header) ||
           BinaryPrimitives.ReadUInt16BigEndian(header) != VERSION)
            return ErrorNumber.InvalidArgument;

        _tracks.Clear();

        StringBuilder comments = new();

        // The track the chunks after a TRAK chunk describe, and its weak bits and cell rate changes
        (uint head, ushort track)?      current = null;
        uint                            clock   = 0;
        byte[]                          bits    = null;
        uint                            length  = 0;
        List<(uint offset, uint mask)>  weak    = [];
        List<(uint offset, uint value)> clocks  = [];
        bool                            ended   = false;

        while(!ended)
        {
            long position = stream.Position;

            if(!PceChunks.Read(stream, out uint id, out byte[] data, out bool crcOk))
            {
                AaruLogging.Debug(MODULE_NAME, "Image ends at {0} with no end chunk", position);

                break;
            }

            if(!crcOk) AaruLogging.Debug(MODULE_NAME, "Chunk 0x{0:X8} at {1} has a wrong CRC", id, position);

            switch(id)
            {
                case PceChunks.END:
                    ended = true;

                    break;
                case PceChunks.TEXT:
                    if(comments.Length > 0) comments.Append('\n');

                    comments.Append(PceChunks.Comment(data));

                    break;
                case PceChunks.TRAK:
                {
                    if(data.Length < 16) return ErrorNumber.InvalidArgument;

                    if(current.HasValue) AddTrack(current.Value, length, clock, bits, weak, clocks);

                    uint cylinder = BinaryPrimitives.ReadUInt32BigEndian(data);
                    uint head     = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(4));
                    length = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(8));
                    clock  = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(12));

                    if(cylinder > ushort.MaxValue || length > int.MaxValue) return ErrorNumber.InvalidArgument;

                    current = (head, (ushort)cylinder);
                    bits    = new byte[(length + 7) / 8];
                    weak    = [];
                    clocks  = [];

                    break;
                }
                case PceChunks.DATA:
                    if(!current.HasValue) return ErrorNumber.InvalidArgument;

                    // A shorter chunk leaves the rest of the track as no flux, a longer one is cut
                    Array.Copy(data, bits, Math.Min(data.Length, bits.Length));

                    break;
                case PceChunks.WEAK:
                case CHUNK_FUZZ:
                    if(!current.HasValue) return ErrorNumber.InvalidArgument;

                    for(int i = 0; i + 8 <= data.Length; i += 8)
                    {
                        weak.Add((BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(i)),
                                  BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(i + 4))));
                    }

                    break;
                case CHUNK_BCLK:
                    if(!current.HasValue) return ErrorNumber.InvalidArgument;

                    for(int i = 0; i + 8 <= data.Length; i += 8)
                    {
                        clocks.Add((BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(i)),
                                    BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(i + 4))));
                    }

                    break;
                default:
                    AaruLogging.Debug(MODULE_NAME, "Skipping unknown chunk 0x{0:X8} at {1}", id, position);

                    break;
            }
        }

        if(current.HasValue) AddTrack(current.Value, length, clock, bits, weak, clocks);

        if(_tracks.Count == 0) return ErrorNumber.InvalidArgument;

        _imageInfo.Version              = VERSION.ToString();
        _imageInfo.ImageSize            = (ulong)stream.Length;
        _imageInfo.CreationTime         = imageFilter.CreationTime;
        _imageInfo.LastModificationTime = imageFilter.LastWriteTime;
        _imageInfo.MediaTitle           = Path.GetFileNameWithoutExtension(imageFilter.Filename);
        _imageInfo.Comments             = comments.Length > 0 ? comments.ToString() : null;
        _imageInfo.MediaType            = MediaType.Unknown;
        _imageInfo.MetadataMediaType    = MetadataMediaType.BlockMedia;
        _imageInfo.Cylinders            = (uint)_tracks.Keys.Max(static k => k.track) + 1;
        _imageInfo.Heads                = _tracks.Keys.Max(static k => k.head) + 1;
        _imageInfo.Sectors              = 0;
        _imageInfo.SectorSize           = 0;

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber GetAllBitstreams(out List<BitstreamInfo> bitstreams)
    {
        bitstreams = _tracks.Values.Select(static t => t.Info).ToList();

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadBitstream(uint head, ushort track, byte subTrack, out BitstreamInfo info, out byte[] bits,
                                     out uint[] indexOffsets)
    {
        info         = default(BitstreamInfo);
        bits         = null;
        indexOffsets = null;

        if(subTrack != 0 || !_tracks.TryGetValue((head, track), out Track stored)) return ErrorNumber.SectorNotFound;

        info         = stored.Info;
        bits         = (byte[])stored.Bits.Clone();
        indexOffsets = [0];

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadBitstreamWeakMask(uint head, ushort track, byte subTrack, out byte[] mask)
    {
        mask = null;

        if(subTrack != 0 || !_tracks.TryGetValue((head, track), out Track stored)) return ErrorNumber.SectorNotFound;

        if(stored.Weak is null) return ErrorNumber.NoData;

        mask = (byte[])stored.Weak.Clone();

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadBitstreamCellTimes(uint head, ushort track, byte subTrack, out BitstreamCellRun[] runs)
    {
        runs = null;

        if(subTrack != 0 || !_tracks.TryGetValue((head, track), out Track stored)) return ErrorNumber.SectorNotFound;

        if(stored.CellTimes is null) return ErrorNumber.NoData;

        runs = (BitstreamCellRun[])stored.CellTimes.Clone();

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadBitstreamSources(uint head, ushort track, byte subTrack, out BitstreamSource[] sources)
    {
        sources = null;

        return subTrack == 0 && _tracks.ContainsKey((head, track)) ? ErrorNumber.NoData : ErrorNumber.SectorNotFound;
    }

    /// <inheritdoc />
    public ErrorNumber ReadBitstreamProvenance(uint head, ushort track, byte subTrack, out string provenance)
    {
        provenance = null;

        return subTrack == 0 && _tracks.ContainsKey((head, track)) ? ErrorNumber.NoData : ErrorNumber.SectorNotFound;
    }

#endregion

    /// <summary>Keeps a track read from the image, with its weak mask and cell time runs</summary>
    /// <param name="key">Head and track</param>
    /// <param name="length">Cells</param>
    /// <param name="clock">Cell rate in Hz, 0 if unknown</param>
    /// <param name="bits">Cells</param>
    /// <param name="weak">Weak cells: offset and 32 cells from it, the first in the most significant bit</param>
    /// <param name="clocks">Cell rate changes: offset and rate in 65536ths of the track's, 0 for the track's</param>
    void AddTrack((uint head, ushort track) key, uint length, uint clock, byte[] bits,
                  List<(uint offset, uint mask)> weak, List<(uint offset, uint value)> clocks)
    {
        // An empty track has no bitstream
        if(length == 0)
        {
            _tracks.Remove(key);

            return;
        }

        byte[] mask = null;

        foreach((uint offset, uint value) in weak)
        {
            for(int i = 0; i < 32; i++)
            {
                ulong cell = (ulong)offset + (ulong)i;

                if((value & 0x80000000u >> i) == 0 || cell >= length) continue;

                mask           ??= new byte[bits.Length];
                mask[cell / 8] |= (byte)(0x80 >> (int)(cell % 8));
            }
        }

        ulong                  cellTime = clock == 0 ? 0 : (PICOSECONDS_PER_SECOND + clock / 2) / clock;
        List<BitstreamCellRun> runs     = null;

        if(clocks.Count > 0 && cellTime != 0)
        {
            runs = [];

            foreach((uint offset, uint value) in clocks.Where(c => c.offset < length).OrderBy(static c => c.offset))
            {
                // A rate n / 65536 of the track's is a cell time 65536 / n of the track's
                ulong time = value == 0 ? cellTime : (cellTime * CLOCK_UNIT + value / 2) / value;

                if(runs.Count == 0 && offset != 0)
                {
                    runs.Add(new BitstreamCellRun
                    {
                        FirstCell = 0,
                        CellTime  = cellTime
                    });
                }

                if(runs.Count > 0 && runs[^1].FirstCell == offset) runs.RemoveAt(runs.Count - 1);

                if(runs.Count > 0 && runs[^1].CellTime == time) continue;

                runs.Add(new BitstreamCellRun
                {
                    FirstCell = offset,
                    CellTime  = time
                });
            }

            if(runs.Count == 0) runs = null;
        }

        _tracks[key] = new Track
        {
            Info = new BitstreamInfo
            {
                Head            = key.head,
                Track           = key.track,
                SubTrack        = 0,
                Construction    = BitstreamConstruction.Imported,
                Encoding        = FloppyEncoding.Unknown,
                Flags           = mask is null ? BitstreamFlags.None : BitstreamFlags.HasWeakMask,
                BitLength       = length,
                NominalCellTime = cellTime,
                IndexCount      = 1,
                Agreement       = 0xFFFF,
                CellRunCount    = (uint)(runs?.Count ?? 0)
            },
            Bits      = bits,
            Weak      = mask,
            CellTimes = runs?.ToArray()
        };
    }
}