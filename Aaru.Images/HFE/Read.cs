// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Read.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disc image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Reads HxC Floppy Emulator (HFE) images.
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
using System.Globalization;
using System.IO;
using System.Linq;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Helpers;
using Aaru.Logging;

namespace Aaru.Images;

[SuppressMessage("ReSharper", "UnusedType.Global")]
public sealed partial class HFE
{
#region IBitstreamImage Members

    /// <inheritdoc />
    public ErrorNumber Open(IFilter imageFilter)
    {
        Stream stream = imageFilter.GetDataForkStream();

        if(stream.Length < BLOCK_SIZE * 2) return ErrorNumber.InvalidArgument;

        byte[] block = new byte[BLOCK_SIZE];
        stream.Seek(0, SeekOrigin.Begin);
        stream.EnsureRead(block, 0, BLOCK_SIZE);
        _header = Marshal.ByteArrayToStructureLittleEndian<Header>(block);

        int version = HeaderVersion(_header);

        if(version == 0)
        {
            AaruLogging.Debug(MODULE_NAME, "Not an HFE header, or one with no tracks, no sides or no bit rate");

            return ErrorNumber.InvalidArgument;
        }

        AaruLogging.Debug(MODULE_NAME,
                          "Version {0}, {1} tracks, {2} sides, {3} kbit/s, {4} rpm, encoding {5}, interface {6}",
                          version,
                          _header.numberOfTracks,
                          _header.numberOfSides,
                          _header.bitRate,
                          _header.rpm,
                          _header.trackEncoding,
                          _header.interfaceMode);

        // HxC's reader takes the list at the second block whatever the header says, and its writer puts it there
        long listOffset = (_header.trackListOffset == 0 ? 1 : _header.trackListOffset) * (long)BLOCK_SIZE;
        int  sides      = Math.Min((int)_header.numberOfSides, 2);

        if(listOffset + _header.numberOfTracks * 4 > stream.Length) return ErrorNumber.InvalidArgument;

        byte[] list = new byte[_header.numberOfTracks * 4];
        stream.Seek(listOffset, SeekOrigin.Begin);
        stream.EnsureRead(list, 0, list.Length);

        _tracks.Clear();
        ushort firstTrackBlock = Marshal.ByteArrayToStructureLittleEndian<TrackEntry>(list, 0, 4).offset;
        ulong cellTime = PICOSECONDS_PER_KBPS_CELL / _header.bitRate;

        for(ushort t = 0; t < _header.numberOfTracks; t++)
        {
            TrackEntry entry = Marshal.ByteArrayToStructureLittleEndian<TrackEntry>(list, t * 4, 4);

            if(entry.length < 2) continue;

            int  sideLength = entry.length / 2;
            int  blocks     = (sideLength + SIDE_CHUNK - 1) / SIDE_CHUNK;
            long start      = entry.offset * (long)BLOCK_SIZE;

            if(start + (long)blocks * BLOCK_SIZE > stream.Length)
            {
                AaruLogging.Debug(MODULE_NAME, "Track {0} is past the end of the file", t);

                return ErrorNumber.InvalidArgument;
            }

            byte[] data = new byte[blocks * BLOCK_SIZE];
            stream.Seek(start, SeekOrigin.Begin);
            stream.EnsureRead(data, 0, data.Length);

            for(int side = 0; side < sides; side++)
            {
                byte[] bits = new byte[sideLength];

                for(int k = 0; k < blocks; k++)
                {
                    int count = Math.Min(SIDE_CHUNK, sideLength - k * SIDE_CHUNK);
                    Array.Copy(data, k * BLOCK_SIZE + side * SIDE_CHUNK, bits, k * SIDE_CHUNK, count);
                }

                ReverseBits(bits);

                uint               bitLength = (uint)sideLength * 8;
                ulong              trackCell = cellTime;
                byte[]             weak      = null;
                uint[]             index     = null;
                BitstreamCellRun[] runs      = null;

                // Version 3 tracks are opcodes and cells: what they say goes with the cells
                if(version == 3)
                {
                    bits = DecodeOpcodes(bits, cellTime, out bitLength, out weak, out index, out runs, out trackCell);

                    if(bitLength == 0) continue;
                }

                HfeEncoding encoding = _header.trackEncoding;

                if(t == 0 && side == 0 && _header.track0Side0AltEncoding == 0)
                    encoding = _header.track0Side0Encoding;
                else if(t == 0 && side == 1 && _header.track0Side1AltEncoding == 0)
                    encoding = _header.track0Side1Encoding;

                _tracks[((uint)side, t)] = new Track
                {
                    Info = new BitstreamInfo
                    {
                        Head            = (uint)side,
                        Track           = t,
                        SubTrack        = 0,
                        Construction    = BitstreamConstruction.Imported,
                        Encoding        = ToFloppyEncoding(encoding),
                        Flags           = weak is null ? BitstreamFlags.None : BitstreamFlags.HasWeakMask,
                        BitLength       = bitLength,
                        NominalCellTime = trackCell,
                        IndexCount      = (ushort)(index?.Length ?? 1),
                        CellRunCount    = (uint)(runs?.Length ?? 0),
                        Agreement       = 0xFFFF
                    },
                    Bits  = bits,
                    Weak  = weak,
                    Index = index,
                    Runs  = runs,
                    Provenance = MakeProvenance(_header,
                                                version == 3 ? -1 : FindPadPattern(data, side, sideLength),
                                                firstTrackBlock)
                };
            }
        }

        if(_tracks.Count == 0) return ErrorNumber.InvalidArgument;

        _imageInfo.Application          = "HxC";
        _imageInfo.Version              = version.ToString(CultureInfo.InvariantCulture);
        _imageInfo.ImageSize            = (ulong)stream.Length;
        _imageInfo.CreationTime         = imageFilter.CreationTime;
        _imageInfo.LastModificationTime = imageFilter.LastWriteTime;
        _imageInfo.MediaTitle           = Path.GetFileNameWithoutExtension(imageFilter.Filename);
        _imageInfo.MediaType            = MediaType.Unknown;
        _imageInfo.MetadataMediaType    = MetadataMediaType.BlockMedia;
        _imageInfo.Cylinders            = _header.numberOfTracks;
        _imageInfo.Heads                = (uint)sides;
        _imageInfo.Sectors              = 0;
        _imageInfo.SectorSize           = 0;

        return ErrorNumber.NoError;
    }

    /// <summary>
    ///     The two bytes, first in the low byte, a side repeats past its cells to the end of its last chunk, or -1 if
    ///     there are none. Kept to write the image back as it was.
    /// </summary>
    static int FindPadPattern(byte[] data, int side, int sideLength)
    {
        int used = sideLength % SIDE_CHUNK;

        if(sideLength < 1 || used == 0) return -1;

        int at = sideLength / SIDE_CHUNK * BLOCK_SIZE + side * SIDE_CHUNK;

        // A single byte of padding is its own pattern
        if(used == SIDE_CHUNK - 1) return data[at + used] | data[at + used] << 8;

        for(int p = used + 2; p < SIDE_CHUNK; p++)
            if(data[at + p] != data[at + p - 2])
                return -1;

        return data[at + used] | data[at + used + 1] << 8;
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
        indexOffsets = stored.Index is null ? [0] : (uint[])stored.Index.Clone();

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

        if(stored.Runs is null) return ErrorNumber.NoData;

        runs = (BitstreamCellRun[])stored.Runs.Clone();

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

        if(subTrack != 0 || !_tracks.TryGetValue((head, track), out Track stored)) return ErrorNumber.SectorNotFound;

        provenance = stored.Provenance;

        return provenance is null ? ErrorNumber.NoData : ErrorNumber.NoError;
    }

#endregion
}