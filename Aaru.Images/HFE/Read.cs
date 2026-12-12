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
using Aaru.Localization;


using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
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

        if(!_header.signature.SequenceEqual(_signature) || _header.formatRevision != REVISION_1)
            return ErrorNumber.InvalidArgument;

        if(_header.numberOfTracks == 0 || _header.numberOfSides == 0 || _header.bitRate == 0)
        {
            AaruLogging.Debug(MODULE_NAME, "Header has no tracks, no sides or no bit rate");

            return ErrorNumber.InvalidArgument;
        }

        AaruLogging.Debug(MODULE_NAME,
                          "{0} tracks, {1} sides, {2} kbit/s, {3} rpm, encoding {4}, interface {5}",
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
                        Flags           = BitstreamFlags.None,
                        BitLength       = (uint)sideLength * 8,
                        NominalCellTime = cellTime,
                        IndexCount      = 1,
                        Agreement       = 0xFFFF
                    },
                    Bits       = bits,
                    Provenance = MakeProvenance(_header,
                                                FindPadPattern(data, side, sideLength),
                                                firstTrackBlock)
                };
            }
        }

        if(_tracks.Count == 0) return ErrorNumber.InvalidArgument;

        _imageInfo.Application          = "HxC";
        _imageInfo.Version              = "1";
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
        indexOffsets = [0];

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadBitstreamWeakMask(uint head, ushort track, byte subTrack, out byte[] mask)
    {
        mask = null;

        return subTrack == 0 && _tracks.ContainsKey((head, track)) ? ErrorNumber.NoData : ErrorNumber.SectorNotFound;
    }

    /// <inheritdoc />
    public ErrorNumber ReadBitstreamCellTimes(uint head, ushort track, byte subTrack, out BitstreamCellRun[] runs)
    {
        runs = null;

        return subTrack == 0 && _tracks.ContainsKey((head, track)) ? ErrorNumber.NoData : ErrorNumber.SectorNotFound;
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