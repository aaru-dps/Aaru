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
//     Reads PCE bit images (PBIT).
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

public sealed partial class PBIT
{
#region IBitstreamImage Members

    /// <inheritdoc />
    public ErrorNumber Open(IFilter imageFilter)
    {
        Stream stream = imageFilter.GetDataForkStream();

        if(!PceChunks.ReadHeader(stream, CHUNK_PBIT, 8, out byte[] header) ||
           BinaryPrimitives.ReadUInt32BigEndian(header) != VERSION)
            return ErrorNumber.InvalidArgument;

        _tracks.Clear();

        StringBuilder              comments = new();
        (uint head, ushort track)? current  = null;
        bool                       ended    = false;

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
                    if(data.Length < 20) return ErrorNumber.InvalidArgument;

                    uint cylinder = BinaryPrimitives.ReadUInt32BigEndian(data);
                    uint head     = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(4));
                    uint length   = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(8));
                    uint clock    = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(12));

                    if(cylinder > ushort.MaxValue || length > int.MaxValue) return ErrorNumber.InvalidArgument;

                    current = (head, (ushort)cylinder);

                    // An empty track has no bitstream
                    if(length == 0)
                    {
                        _tracks.Remove(current.Value);

                        break;
                    }

                    _tracks[current.Value] = new Track
                    {
                        Info = new BitstreamInfo
                        {
                            Head            = head,
                            Track           = (ushort)cylinder,
                            SubTrack        = 0,
                            Construction    = BitstreamConstruction.Imported,
                            Encoding        = FloppyEncoding.Unknown,
                            Flags           = BitstreamFlags.None,
                            BitLength       = length,
                            NominalCellTime = clock == 0 ? 0 : (PICOSECONDS_PER_SECOND + clock / 2) / clock,
                            IndexCount      = 1,
                            Agreement       = 0xFFFF
                        },
                        Bits = new byte[(length + 7) / 8]
                    };

                    break;
                }
                case PceChunks.DATA:
                    if(!current.HasValue) return ErrorNumber.InvalidArgument;

                    // A shorter chunk leaves the rest of the track as no flux, a longer one is cut
                    if(_tracks.TryGetValue(current.Value, out Track track))
                        Array.Copy(data, track.Bits, Math.Min(data.Length, track.Bits.Length));

                    break;
                default:
                    AaruLogging.Debug(MODULE_NAME, "Skipping unknown chunk 0x{0:X8} at {1}", id, position);

                    break;
            }
        }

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

        return subTrack == 0 && _tracks.ContainsKey((head, track)) ? ErrorNumber.NoData : ErrorNumber.SectorNotFound;
    }

#endregion
}