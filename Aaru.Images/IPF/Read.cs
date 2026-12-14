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
//     Manages SPS Interchangeable Preservation Format (IPF) images.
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
using Aaru.CommonTypes.AaruMetadata;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Helpers;
using Aaru.Logging;

namespace Aaru.Images;

[SuppressMessage("ReSharper", "UnusedType.Global")]
public sealed partial class IPF
{
#region IBitstreamImage Members

    /// <inheritdoc />
    public ErrorNumber Open(IFilter imageFilter)
    {
        Stream stream = imageFilter.GetDataForkStream();

        if(SpsContainer.Identify(stream) != SpsProduct.Ipf ||
           !SpsContainer.ReadChunks(stream, false, out List<SpsChunk> chunks))
            return ErrorNumber.InvalidArgument;

        // The last INFO wins
        int infoChunk = chunks.FindLastIndex(static c => c.Id == SpsContainer.INFO_ID &&
                                                          c.Record.Length >= INFO_RECORD_SIZE);

        if(infoChunk < 0)
        {
            AaruLogging.Debug(MODULE_NAME, "Image has no INFO record");

            return ErrorNumber.InvalidArgument;
        }

        InfoRecord info =
            Marshal.ByteArrayToStructureBigEndian<InfoRecord>(chunks[infoChunk].Record, 0, INFO_RECORD_SIZE);

        AaruLogging.Debug(MODULE_NAME,
                          "Encoder {0} revision {1}, release {2} revision {3}, origin {4:X8}, cylinders {5}-{6}, " +
                          "heads {7}-{8}, created {9} {10}, platforms {11} {12} {13} {14}, disk {15}, creator {16}",
                          info.encoderType,
                          info.encoderRevision,
                          info.release,
                          info.releaseRevision,
                          info.origin,
                          info.minCylinder,
                          info.maxCylinder,
                          info.minHead,
                          info.maxHead,
                          info.creationDate,
                          info.creationTime,
                          info.platform1,
                          info.platform2,
                          info.platform3,
                          info.platform4,
                          info.diskNumber,
                          info.creatorId);

        if(info.encoderType is not (ENCODER_CAPS or ENCODER_SPS) || info.encoderRevision != ENCODER_REVISION)
        {
            AaruLogging.Debug(MODULE_NAME, "Unknown encoder {0} revision {1}", info.encoderType, info.encoderRevision);

            return ErrorNumber.NotSupported;
        }

        Platform[] platforms = new[] { info.platform1, info.platform2, info.platform3, info.platform4 }
                              .Where(static p => p != Platform.None)
                              .ToArray();

        FloppyEncoding encoding = platforms.Length > 0 && platforms[0] == Platform.Amiga
                                      ? FloppyEncoding.AmigaMfm
                                      : FloppyEncoding.Mfm;

        _tracks.Clear();
        uint cylinders   = 0;
        uint heads       = 0;
        int  unformatted = 0;

        foreach((SpsChunk imge, SpsChunk data) in SpsContainer.PairTracks(chunks, SpsContainer.IMGE_ID,
                                                                          IMGE_KEY_OFFSET))
        {
            if(imge.Record.Length < IMGE_RECORD_SIZE) continue;

            ImageRecord record =
                Marshal.ByteArrayToStructureBigEndian<ImageRecord>(imge.Record, 0, IMGE_RECORD_SIZE);

            if(record.cylinder > ushort.MaxValue) continue;

            ushort track = (ushort)record.cylinder;

            // A later record of the same track replaces an earlier one
            _tracks.Remove((record.head, track));

            cylinders = Math.Max(cylinders, record.cylinder + 1);
            heads     = Math.Max(heads,     record.head     + 1);

            if(record.density == DensityType.Noise)
            {
                unformatted++;

                continue;
            }

            if(record.density is < DensityType.Noise or > DensityType.AdamBrierleyKeyAmiga ||
               record.signalType != SIGNAL_2US                                              ||
               record.encoderProcess != 0)
            {
                AaruLogging.Debug(MODULE_NAME,
                                  "Track {0}.{1} has density {2}, signal {3}, process {4}: not supported",
                                  track,
                                  record.head,
                                  (uint)record.density,
                                  record.signalType,
                                  record.encoderProcess);

                continue;
            }

            byte[] area = SpsContainer.ReadDataArea(stream, data);

            if(area is null)
            {
                AaruLogging.Debug(MODULE_NAME, "Data area of track {0}.{1} has a wrong CRC", track, record.head);

                continue;
            }

            ErrorNumber errno = GenerateTrack(record,
                                              area,
                                              info.encoderType,
                                              out byte[] bits,
                                              out uint length,
                                              out byte[] weak,
                                              out long splice,
                                              out int[] densityMap);

            if(errno != ErrorNumber.NoError)
            {
                AaruLogging.Debug(MODULE_NAME, "Track {0}.{1} cannot be built: {2}", track, record.head, errno);

                continue;
            }

            BitstreamFlags flags = BitstreamFlags.None;

            if(weak != null) flags |= BitstreamFlags.HasWeakMask;

            if(splice >= 0) flags |= BitstreamFlags.HasWriteSplice;

            BitstreamCellRun[] runs = CellRuns(densityMap);

            _tracks[(record.head, track)] = new Track
            {
                Info = new BitstreamInfo
                {
                    Head            = record.head,
                    Track           = track,
                    SubTrack        = 0,
                    Construction    = BitstreamConstruction.Imported,
                    Encoding        = encoding,
                    Flags           = flags,
                    BitLength       = length,
                    NominalCellTime = NOMINAL_CELL_TIME,
                    WriteSplice     = splice >= 0 ? (uint)splice : 0,
                    IndexCount      = 1,
                    Agreement       = 0xFFFF,
                    CellRunCount    = (uint)(runs?.Length ?? 0)
                },
                Bits       = bits,
                Weak       = weak,
                Runs       = runs,
                Provenance = MakeProvenance(info, record)
            };
        }

        AaruLogging.Debug(MODULE_NAME, "{0} tracks built, {1} unformatted", _tracks.Count, unformatted);

        if(_tracks.Count == 0 && unformatted == 0) return ErrorNumber.InvalidArgument;

        string creator = info.creatorId != 0 ? info.creatorId.ToString(CultureInfo.InvariantCulture) : null;

        _imageInfo.Application          = info.encoderType == ENCODER_CAPS ? "CAPS" : "SPS";
        _imageInfo.ApplicationVersion   = info.encoderRevision.ToString(CultureInfo.InvariantCulture);
        _imageInfo.ImageSize            = (ulong)stream.Length;
        _imageInfo.CreationTime         = DecodeDate(info.creationDate, info.creationTime) ?? imageFilter.CreationTime;
        _imageInfo.LastModificationTime = imageFilter.LastWriteTime;
        _imageInfo.MediaTitle           = Path.GetFileNameWithoutExtension(imageFilter.Filename);
        _imageInfo.MediaSequence        = (int)Math.Min(info.diskNumber, int.MaxValue);
        _imageInfo.Creator              = creator;
        _imageInfo.Comments             = string.Format(Localization.IPF_release_0_revision_1, info.release,
                                                        info.releaseRevision);
        _imageInfo.MediaType            = MediaType.Unknown;
        _imageInfo.MetadataMediaType    = MetadataMediaType.BlockMedia;
        _imageInfo.Cylinders            = cylinders;
        _imageInfo.Heads                = heads;
        _imageInfo.Sectors              = 0;
        _imageInfo.SectorSize           = 0;

        _metadata = platforms.Length == 0
                        ? null
                        : new Metadata
                        {
                            Systems = platforms.Select(PlatformName).Distinct().ToList()
                        };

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

        return ErrorNumber.NoError;
    }

#endregion
}