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
//     Reads Applesauce WOZ and MOOF bitstream images.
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
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Flux;
using Aaru.Helpers;
using Aaru.Logging;

namespace Aaru.Images;

public abstract partial class ApplesauceBitstreamImage
{
    /// <summary>Name of the plugin in the debug log</summary>
    protected abstract string ModuleName { get; }

    /// <summary>Whether the first four bytes of a file are a signature of the format</summary>
    protected abstract bool IsMagic(ReadOnlySpan<byte> magic);

    /// <summary>Whether a file starts with a signature of the format and the high bit and line ending tests</summary>
    bool IsSignature(ReadOnlySpan<byte> header)
    {
        return header.Length >= 8 && IsMagic(header[..4]) && header[4..8].SequenceEqual(_headerTail);
    }

    /// <inheritdoc cref="Aaru.CommonTypes.Interfaces.IBaseImage.Identify" />
    public bool Identify(IFilter imageFilter)
    {
        Stream stream = imageFilter.GetDataForkStream();

        if(stream.Length < HEADER_SIZE + CHUNK_HEADER_SIZE + INFO_SIZE) return false;

        byte[] header = new byte[HEADER_SIZE + 4];
        stream.Seek(0, SeekOrigin.Begin);
        stream.EnsureRead(header, 0, header.Length);

        // The INFO chunk is always first
        return IsSignature(header) && header.AsSpan(HEADER_SIZE, 4).SequenceEqual(_infoId);
    }

    /// <inheritdoc cref="Aaru.CommonTypes.Interfaces.IBaseImage.Open" />
    public ErrorNumber Open(IFilter imageFilter)
    {
        Stream stream = imageFilter.GetDataForkStream();

        if(stream.Length < HEADER_SIZE + CHUNK_HEADER_SIZE + INFO_SIZE || stream.Length > int.MaxValue)
            return ErrorNumber.InvalidArgument;

        byte[] file = new byte[stream.Length];
        stream.Seek(0, SeekOrigin.Begin);
        stream.EnsureRead(file, 0, file.Length);

        if(!IsSignature(file)) return ErrorNumber.InvalidArgument;

        _version = Family == ApplesauceFamily.Woz && file[3] == (byte)'1' ? 1 : 2;

        if(Family == ApplesauceFamily.Moof) _version = 1;

        uint crc = BitConverter.ToUInt32(file, 8);
        _crcOk = crc == 0 ? null : Crc(file, HEADER_SIZE, file.Length - HEADER_SIZE) == crc;

        if(_crcOk == false) AaruLogging.Debug(ModuleName, "The CRC32 of the image does not match its contents");

        int infoAt = -1, infoSize = 0, tmapAt = -1, trksAt = -1, trksSize = 0, fluxAt = -1, writAt = -1;
        int writSize = 0, metaAt = -1, metaSize = 0;
        long position = HEADER_SIZE;

        while(position + CHUNK_HEADER_SIZE <= file.Length)
        {
            ReadOnlySpan<byte> id   = file.AsSpan((int)position, 4);
            long               size = BitConverter.ToUInt32(file, (int)position + 4);
            int                data = (int)position + CHUNK_HEADER_SIZE;

            // A chunk cut short by the end of the file is taken as far as it goes
            if(data + size > file.Length)
            {
                AaruLogging.Debug(ModuleName, "Chunk {0} at {1} runs past the end of the file",
                                  Encoding.ASCII.GetString(id), position);

                size = file.Length - data;
            }

            if(id.SequenceEqual(_infoId))
            {
                infoAt   = data;
                infoSize = (int)size;
            }
            else if(id.SequenceEqual(_tmapId))
                tmapAt = size >= MAP_ENTRIES ? data : -1;
            else if(id.SequenceEqual(_trksId))
            {
                trksAt   = data;
                trksSize = (int)size;
            }
            else if(id.SequenceEqual(_fluxId))
                fluxAt = size >= MAP_ENTRIES ? data : -1;
            else if(id.SequenceEqual(_writId))
            {
                writAt   = data;
                writSize = (int)size;
            }
            else if(id.SequenceEqual(_metaId))
            {
                metaAt   = data;
                metaSize = (int)size;
            }

            position = data + size;
        }

        if(infoAt != HEADER_SIZE + CHUNK_HEADER_SIZE || infoSize < 37 || tmapAt < 0 || trksAt < 0)
        {
            AaruLogging.Debug(ModuleName, "The image has no INFO chunk first, or no TMAP or TRKS chunk");

            return ErrorNumber.InvalidArgument;
        }

        _info = ReadInfo(file, infoAt, infoSize);

        AaruLogging.Debug(ModuleName,
                          "INFO version {0}, disk type {1}, write protected {2}, synchronized {3}, creator \"{4}\", " +
                          "bit timing {5}, flux block {6}",
                          _info.Version,
                          _info.DiskType,
                          _info.WriteProtected,
                          _info.Synchronized,
                          _info.Creator,
                          _info.OptimalBitTiming,
                          _info.FluxBlock);

        bool quarterTracks;

        if(Family == ApplesauceFamily.Woz)
        {
            switch((WozDiskType)_info.DiskType)
            {
                case WozDiskType.Disk525:
                    quarterTracks = true;

                    break;

                // Version 1 tracks are too short for 3.5" disks, and the order of its map for them is not known
                case WozDiskType.Disk35 when _version >= 2:
                    quarterTracks = false;

                    break;
                default:
                    AaruLogging.Debug(ModuleName, "Unknown disk type {0}", _info.DiskType);

                    return ErrorNumber.NotSupported;
            }
        }
        else
        {
            if(_info.DiskType is < (byte)MoofDiskType.SsddGcr or > (byte)MoofDiskType.Twiggy)
            {
                AaruLogging.Debug(ModuleName, "Unknown disk type {0}", _info.DiskType);

                return ErrorNumber.NotSupported;
            }

            quarterTracks = false;
        }

        byte timing = _info.OptimalBitTiming;

        if(timing == 0)
        {
            timing = Family == ApplesauceFamily.Woz
                         ? quarterTracks ? TIMING_525 : TIMING_35
                         : _info.DiskType == (byte)MoofDiskType.DshdMfm
                             ? TIMING_MFM
                             : TIMING_35;
        }

        ulong cellTime = timing * TICK_PICOSECONDS;

        // Where the data of each TRKS entry is, how long it is, and the version 1 splice
        List<(int offset, int capacity, uint count, int splice, int spliceNibble)> entries = [];

        if(Family == ApplesauceFamily.Woz && _version == 1)
        {
            for(int t = 0; (t + 1) * WOZ1_TRACK_SIZE <= trksSize; t++)
            {
                int    at          = trksAt + t * WOZ1_TRACK_SIZE;
                ushort bitCount    = BitConverter.ToUInt16(file, at + WOZ1_BITS_SIZE + 2);
                ushort splicePoint = BitConverter.ToUInt16(file, at + WOZ1_BITS_SIZE + 4);
                int    nibble      = file[at + WOZ1_BITS_SIZE + 6] | file[at + WOZ1_BITS_SIZE + 7] << 8;

                entries.Add((at, WOZ1_BITS_SIZE, bitCount, splicePoint == WOZ1_NO_SPLICE ? -1 : splicePoint,
                             splicePoint == WOZ1_NO_SPLICE ? -1 : nibble));
            }
        }
        else
        {
            for(int t = 0; t < MAP_ENTRIES && (t + 1) * TRK_SIZE <= trksSize; t++)
            {
                int    at         = trksAt + t * TRK_SIZE;
                ushort startBlock = BitConverter.ToUInt16(file, at);
                ushort blockCount = BitConverter.ToUInt16(file, at + 2);
                uint   bitCount   = BitConverter.ToUInt32(file, at + 4);
                long   start      = (long)startBlock * BLOCK_SIZE;
                long   capacity   = (long)blockCount * BLOCK_SIZE;

                if(startBlock == 0 || blockCount == 0 || start + capacity > file.Length) capacity = 0;

                entries.Add(((int)start, (int)capacity, bitCount, -1, -1));
            }
        }

        // A FLUX chunk only counts when INFO says the image has one
        bool hasFlux = (Family == ApplesauceFamily.Moof || _info.Version >= 3) &&
                       _info.FluxBlock != 0                                     &&
                       _info.LargestFluxTrack != 0;

        if(hasFlux && fluxAt < 0)
        {
            long at = (long)_info.FluxBlock * BLOCK_SIZE;

            if(at + CHUNK_HEADER_SIZE + MAP_ENTRIES <= file.Length && file.AsSpan((int)at, 4).SequenceEqual(_fluxId))
                fluxAt = (int)at + CHUNK_HEADER_SIZE;
        }

        if(!hasFlux) fluxAt = -1;

        // The entries each map points to, and where
        Dictionary<int, List<int>> bitPositions  = [];
        Dictionary<int, List<int>> fluxPositions = [];

        for(int p = 0; p < MAP_ENTRIES; p++)
        {
            // The flux of a track mapped both ways is the one to use
            if(fluxAt >= 0 && Mapped(file[fluxAt + p], entries, true, out int flux))
            {
                if(!fluxPositions.TryGetValue(flux, out List<int> list)) fluxPositions[flux] = list = [];

                list.Add(p);

                continue;
            }

            if(!Mapped(file[tmapAt + p], entries, false, out int bits)) continue;

            if(!bitPositions.TryGetValue(bits, out List<int> listed)) bitPositions[bits] = listed = [];

            listed.Add(p);
        }

        Dictionary<int, byte[]> writs = writAt >= 0 ? ReadWrit(file, writAt, writSize) : [];

        _tracks.Clear();
        _aliases.Clear();
        _fluxTracks.Clear();
        _fluxAliases.Clear();

        _imageInfo.Version = Family == ApplesauceFamily.Moof ? "1" : _version == 1 ? "1.0" : hasFlux ? "2.1" : "2.0";

        // MFM tracks start at the index; the others where imaging started, at the index if synchronised
        bool indexed = _info.Synchronized ||
                       Family == ApplesauceFamily.Moof && _info.DiskType == (byte)MoofDiskType.DshdMfm;

        foreach((int entry, List<int> positions) in bitPositions)
        {
            (int offset, _, uint count, int splice, int spliceNibble) = entries[entry];

            byte[] bits = file.AsSpan(offset, (int)((count + 7) / 8)).ToArray();

            FloppyEncoding encoding = Family == ApplesauceFamily.Moof
                                          ? _info.DiskType switch
                                            {
                                                (byte)MoofDiskType.DshdMfm => FloppyEncoding.Mfm,
                                                (byte)MoofDiskType.Twiggy  => FloppyEncoding.Unknown,
                                                _                          => FloppyEncoding.SonyGcr
                                            }
                                          : quarterTracks
                                              ? DetectApple2Encoding(bits, count)
                                              : FloppyEncoding.SonyGcr;

            foreach((int home, int[] run) in Places(positions, quarterTracks))
            {
                (uint head, ushort track, byte subTrack) key = FromPosition(home, quarterTracks);

                // Where to start writing the track, from version 1's splice or the first write of WRIT
                byte[] writ = run.Select(p => writs.GetValueOrDefault(p)).FirstOrDefault(static w => w is not null);
                uint   writeSplice = 0;
                bool   hasSplice   = false;

                if(splice >= 0 && splice < count)
                {
                    writeSplice = (uint)splice;
                    hasSplice   = true;
                }
                else if(writ is { Length: >= WTRK_HEADER_SIZE + WCMD_SIZE } && writ[1] > 0)
                {
                    uint first = BitConverter.ToUInt32(writ, WTRK_HEADER_SIZE);

                    if(first < count)
                    {
                        writeSplice = first;
                        hasSplice   = true;
                    }
                }

                _tracks[key] = new Track
                {
                    Info = new BitstreamInfo
                    {
                        Head            = key.head,
                        Track           = key.track,
                        SubTrack        = key.subTrack,
                        Construction    = BitstreamConstruction.Imported,
                        Encoding        = encoding,
                        Flags           = hasSplice ? BitstreamFlags.HasWriteSplice : BitstreamFlags.None,
                        BitLength       = count,
                        NominalCellTime = cellTime,
                        WriteSplice     = writeSplice,
                        IndexCount      = (ushort)(indexed ? 1 : 0),
                        Agreement       = 0xFFFF
                    },
                    Bits       = bits,
                    Indexed    = indexed,
                    Provenance = MakeProvenance(run, entry, writ, spliceNibble)
                };

                foreach(int alias in run.Where(p => p != home)) _aliases[FromPosition(alias, quarterTracks)] = key;
            }
        }

        foreach((int entry, List<int> positions) in fluxPositions)
        {
            (int offset, _, uint count, _, _) = entries[entry];

            byte[] data = file.AsSpan(offset, (int)count).ToArray();

            foreach((int home, int[] run) in Places(positions, quarterTracks))
            {
                (uint head, ushort track, byte subTrack) key = FromPosition(home, quarterTracks);

                _fluxTracks[key] = new StoredFlux
                {
                    Data      = data,
                    Positions = run
                };

                foreach(int alias in run.Where(p => p != home)) _fluxAliases[FromPosition(alias, quarterTracks)] = key;
            }
        }

        if(_tracks.Count == 0 && _fluxTracks.Count == 0)
        {
            AaruLogging.Debug(ModuleName, "The image maps no tracks");

            return ErrorNumber.InvalidArgument;
        }

        List<(uint head, ushort track, byte subTrack)> keys = _tracks.Keys.Concat(_fluxTracks.Keys).ToList();

        _imageInfo.ImageSize            = (ulong)file.Length;
        _imageInfo.CreationTime         = imageFilter.CreationTime;
        _imageInfo.LastModificationTime = imageFilter.LastWriteTime;
        _imageInfo.MediaTitle           = Path.GetFileNameWithoutExtension(imageFilter.Filename);
        _imageInfo.MetadataMediaType    = MetadataMediaType.BlockMedia;
        _imageInfo.Cylinders            = (uint)keys.Max(static k => k.track) + 1;
        _imageInfo.Heads = Math.Max((uint)keys.Max(static k => k.head) + 1, quarterTracks ? 1u : _info.Sides);
        _imageInfo.Sectors              = 0;
        _imageInfo.SectorSize           = 0;
        _imageInfo.MediaType            = MediaTypeOf(quarterTracks);

        // "Applesauce v1.88.4"
        int versionAt = _info.Creator.LastIndexOf(" v", StringComparison.Ordinal);

        _imageInfo.Application        = versionAt > 0 ? _info.Creator[..versionAt] : _info.Creator;
        _imageInfo.ApplicationVersion = versionAt > 0 ? _info.Creator[(versionAt + 2)..] : null;

        _metadata = null;

        if(metaAt >= 0) ApplyMeta(ParseMeta(file, metaAt, metaSize));

        return ErrorNumber.NoError;
    }

    /// <summary>Whether a map entry points to a TRKS entry that holds a track</summary>
    bool Mapped(byte value, List<(int offset, int capacity, uint count, int splice, int spliceNibble)> entries,
                bool flux, out int entry)
    {
        entry = value;

        if(value == NO_TRACK) return false;

        if(value >= entries.Count || entries[value].count == 0)
        {
            AaruLogging.Debug(ModuleName, "A map entry points to TRKS entry {0}, which holds no track", value);

            return false;
        }

        long bytes = flux ? entries[value].count : (entries[value].count + 7) / 8;

        if(bytes <= entries[value].capacity) return true;

        AaruLogging.Debug(ModuleName, "TRKS entry {0} holds {1} bytes in room for {2}", value, bytes,
                          entries[value].capacity);

        return false;
    }

    /// <summary>The fields of the INFO chunk</summary>
    InfoChunk ReadInfo(byte[] file, int at, int size)
    {
        byte[] info = new byte[INFO_SIZE];
        Array.Copy(file, at, info, 0, Math.Min(size, INFO_SIZE));

        InfoChunk read = new()
        {
            Version        = info[0],
            DiskType       = info[1],
            WriteProtected = info[2] == 1,
            Synchronized   = info[3] == 1,
            Creator        = Encoding.UTF8.GetString(info, 5, CREATOR_SIZE).TrimEnd(' ', '\0')
        };

        if(Family == ApplesauceFamily.Moof)
        {
            read.OptimalBitTiming = info[4];
            read.Sides            = (byte)(read.DiskType is (byte)MoofDiskType.SsddGcr ? 1 : 2);
            read.LargestTrack     = BitConverter.ToUInt16(info, 38);
            read.FluxBlock        = BitConverter.ToUInt16(info, 40);
            read.LargestFluxTrack = BitConverter.ToUInt16(info, 42);

            return read;
        }

        read.Cleaned = info[4] == 1;
        read.Sides   = 1;

        if(read.Version >= 2)
        {
            read.Sides              = info[37];
            read.BootSectorFormat   = info[38];
            read.OptimalBitTiming   = info[39];
            read.CompatibleHardware = BitConverter.ToUInt16(info, 40);
            read.RequiredRam        = BitConverter.ToUInt16(info, 42);
            read.LargestTrack       = BitConverter.ToUInt16(info, 44);
        }

        if(read.Version < 3) return read;

        read.FluxBlock        = BitConverter.ToUInt16(info, 46);
        read.LargestFluxTrack = BitConverter.ToUInt16(info, 48);

        return read;
    }

    /// <summary>The WTRK entries of a WRIT chunk, by the map entry each writes</summary>
    Dictionary<int, byte[]> ReadWrit(byte[] file, int at, int size)
    {
        Dictionary<int, byte[]> writs = [];
        int                     end   = at + size;

        while(at + WTRK_HEADER_SIZE <= end)
        {
            int length = WTRK_HEADER_SIZE + file[at + 1] * WCMD_SIZE;

            if(at + length > end)
            {
                AaruLogging.Debug(ModuleName, "The WRIT chunk ends in the middle of an entry");

                break;
            }

            writs.TryAdd(file[at], file.AsSpan(at, length).ToArray());
            at += length;
        }

        return writs;
    }

    /// <summary>The media type the INFO chunk and the tracks tell</summary>
    MediaType MediaTypeOf(bool quarterTracks)
    {
        if(Family == ApplesauceFamily.Moof)
        {
            return _info.DiskType switch
                   {
                       (byte)MoofDiskType.SsddGcr => MediaType.AppleSonySS,
                       (byte)MoofDiskType.DsddGcr => MediaType.AppleSonyDS,
                       (byte)MoofDiskType.DshdMfm => MediaType.DOS_35_HD,
                       (byte)MoofDiskType.Twiggy  => MediaType.AppleFileWare,
                       _                          => MediaType.Unknown
                   };
        }

        if(!quarterTracks)
        {
            return _info.Sides == 2 || _tracks.Keys.Any(static k => k.head > 0)
                       ? MediaType.AppleSonyDS
                       : MediaType.AppleSonySS;
        }

        if(_tracks.Values.Any(static t => t.Info.Encoding == FloppyEncoding.AppleGcr62)) return MediaType.Apple33SS;

        if(_tracks.Values.Any(static t => t.Info.Encoding == FloppyEncoding.AppleGcr53)) return MediaType.Apple32SS;

        return _info.BootSectorFormat == 2 ? MediaType.Apple32SS : MediaType.Apple33SS;
    }

    /// <summary>The bitstream read at a position: its own, or the one of the track it is an alias of</summary>
    bool FindTrack(uint head, ushort track, byte subTrack, out Track stored)
    {
        if(_tracks.TryGetValue((head, track, subTrack), out stored)) return true;

        return _aliases.TryGetValue((head, track, subTrack), out (uint head, ushort track, byte subTrack) home) &&
               _tracks.TryGetValue(home, out stored);
    }

    /// <summary>The flux track read at a position: its own, or the one of the track it is an alias of</summary>
    bool FindFlux(uint head, ushort track, byte subTrack, out StoredFlux stored)
    {
        if(_fluxTracks.TryGetValue((head, track, subTrack), out stored)) return true;

        return _fluxAliases.TryGetValue((head, track, subTrack), out (uint head, ushort track, byte subTrack) home) &&
               _fluxTracks.TryGetValue(home, out stored);
    }

    /// <inheritdoc cref="Aaru.CommonTypes.Interfaces.IBitstreamImage.GetAllBitstreams" />
    /// <remarks>
    ///     Each track once, where it is listed; the bitstream is read at the quarter tracks around it too
    /// </remarks>
    public ErrorNumber GetAllBitstreams(out List<BitstreamInfo> bitstreams)
    {
        bitstreams = _tracks.Values.Select(static t => t.Info).ToList();

        return ErrorNumber.NoError;
    }

    /// <inheritdoc cref="Aaru.CommonTypes.Interfaces.IBitstreamImage.ReadBitstream" />
    public ErrorNumber ReadBitstream(uint head, ushort track, byte subTrack, out BitstreamInfo info, out byte[] bits,
                                     out uint[] indexOffsets)
    {
        info         = default(BitstreamInfo);
        bits         = null;
        indexOffsets = null;

        if(!FindTrack(head, track, subTrack, out Track stored)) return ErrorNumber.SectorNotFound;

        info          = stored.Info;
        info.Head     = head;
        info.Track    = track;
        info.SubTrack = subTrack;
        bits          = (byte[])stored.Bits.Clone();
        indexOffsets  = stored.Indexed ? [0] : [];

        return ErrorNumber.NoError;
    }

    /// <inheritdoc cref="Aaru.CommonTypes.Interfaces.IBitstreamImage.ReadBitstreamWeakMask" />
    public ErrorNumber ReadBitstreamWeakMask(uint head, ushort track, byte subTrack, out byte[] mask)
    {
        mask = null;

        return FindTrack(head, track, subTrack, out _) ? ErrorNumber.NoData : ErrorNumber.SectorNotFound;
    }

    /// <inheritdoc cref="Aaru.CommonTypes.Interfaces.IBitstreamImage.ReadBitstreamCellTimes" />
    public ErrorNumber ReadBitstreamCellTimes(uint head, ushort track, byte subTrack, out BitstreamCellRun[] runs)
    {
        runs = null;

        return FindTrack(head, track, subTrack, out _) ? ErrorNumber.NoData : ErrorNumber.SectorNotFound;
    }

    /// <inheritdoc cref="Aaru.CommonTypes.Interfaces.IBitstreamImage.ReadBitstreamSources" />
    public ErrorNumber ReadBitstreamSources(uint head, ushort track, byte subTrack, out BitstreamSource[] sources)
    {
        sources = null;

        return FindTrack(head, track, subTrack, out _) ? ErrorNumber.NoData : ErrorNumber.SectorNotFound;
    }

    /// <inheritdoc cref="Aaru.CommonTypes.Interfaces.IBitstreamImage.ReadBitstreamProvenance" />
    public ErrorNumber ReadBitstreamProvenance(uint head, ushort track, byte subTrack, out string provenance)
    {
        provenance = null;

        if(!FindTrack(head, track, subTrack, out Track stored)) return ErrorNumber.SectorNotFound;

        provenance = stored.Provenance;

        return provenance is null ? ErrorNumber.NoData : ErrorNumber.NoError;
    }

    /// <inheritdoc cref="Aaru.CommonTypes.Interfaces.IFluxImage.CapturesLength" />
    /// <remarks>A flux track is one revolution, so one capture</remarks>
    public ErrorNumber CapturesLength(uint head, ushort track, byte subTrack, out uint length)
    {
        length = FindFlux(head, track, subTrack, out _) ? 1u : 0u;

        return ErrorNumber.NoError;
    }

    /// <inheritdoc cref="Aaru.CommonTypes.Interfaces.IFluxImage.ReadFluxIndexResolution" />
    public ErrorNumber ReadFluxIndexResolution(uint head, ushort track, byte subTrack, uint captureIndex,
                                               out ulong resolution)
    {
        resolution = 0;

        if(captureIndex != 0 || !FindFlux(head, track, subTrack, out _)) return ErrorNumber.SectorNotFound;

        resolution = TICK_PICOSECONDS;

        return ErrorNumber.NoError;
    }

    /// <inheritdoc cref="Aaru.CommonTypes.Interfaces.IFluxImage.ReadFluxDataResolution" />
    public ErrorNumber ReadFluxDataResolution(uint head, ushort track, byte subTrack, uint captureIndex,
                                              out ulong resolution)
    {
        return ReadFluxIndexResolution(head, track, subTrack, captureIndex, out resolution);
    }

    /// <inheritdoc cref="Aaru.CommonTypes.Interfaces.IFluxImage.ReadFluxResolution" />
    public ErrorNumber ReadFluxResolution(uint head, ushort track, byte subTrack, uint captureIndex,
                                          out ulong indexResolution, out ulong dataResolution)
    {
        ErrorNumber errno = ReadFluxIndexResolution(head, track, subTrack, captureIndex, out indexResolution);
        dataResolution = indexResolution;

        return errno;
    }

    /// <inheritdoc cref="Aaru.CommonTypes.Interfaces.IFluxImage.ReadFluxCapture" />
    public ErrorNumber ReadFluxCapture(uint head, ushort track, byte subTrack, uint captureIndex,
                                       out ulong indexResolution, out ulong dataResolution, out byte[] indexBuffer,
                                       out byte[] dataBuffer)
    {
        indexBuffer = dataBuffer = null;

        ErrorNumber errno = ReadFluxResolution(head, track, subTrack, captureIndex, out indexResolution,
                                               out dataResolution);

        if(errno != ErrorNumber.NoError) return errno;

        errno = ReadFluxDataCapture(head, track, subTrack, captureIndex, out dataBuffer);

        return errno != ErrorNumber.NoError
                   ? errno
                   : ReadFluxIndexCapture(head, track, subTrack, captureIndex, out indexBuffer);
    }

    /// <inheritdoc cref="Aaru.CommonTypes.Interfaces.IFluxImage.ReadFluxIndexCapture" />
    /// <remarks>
    ///     The track is one revolution, looped: an index pulse where it starts and one where it ends. The image does
    ///     not say where the real index was.
    /// </remarks>
    public ErrorNumber ReadFluxIndexCapture(uint head, ushort track, byte subTrack, uint captureIndex,
                                            out byte[] buffer)
    {
        buffer = null;

        if(captureIndex != 0 || !FindFlux(head, track, subTrack, out StoredFlux stored))
            return ErrorNumber.SectorNotFound;

        ulong total = 0;

        foreach(uint ticks in FluxCodec.Decode(stored.Data)) total += ticks;

        buffer = FluxCodec.Encode([0, (uint)Math.Min(total, uint.MaxValue)]);

        return ErrorNumber.NoError;
    }

    /// <inheritdoc cref="Aaru.CommonTypes.Interfaces.IFluxImage.ReadFluxDataCapture" />
    public ErrorNumber ReadFluxDataCapture(uint head, ushort track, byte subTrack, uint captureIndex, out byte[] buffer)
    {
        buffer = null;

        if(captureIndex != 0 || !FindFlux(head, track, subTrack, out StoredFlux stored))
            return ErrorNumber.SectorNotFound;

        // The flux is stored as Aaru keeps it: a byte per transition, 255 adding to the next
        buffer = (byte[])stored.Data.Clone();

        return ErrorNumber.NoError;
    }

    /// <inheritdoc cref="Aaru.CommonTypes.Interfaces.IFluxImage.SubTrackLength" />
    public ErrorNumber SubTrackLength(uint head, ushort track, out byte length)
    {
        length = 0;

        List<byte> subTracks = _fluxTracks.Keys.Concat(_tracks.Keys)
                                          .Concat(_aliases.Keys)
                                          .Concat(_fluxAliases.Keys)
                                          .Where(k => k.head == head && k.track == track)
                                          .Select(static k => k.subTrack)
                                          .ToList();

        if(subTracks.Count == 0) return ErrorNumber.OutOfRange;

        length = (byte)(subTracks.Max() + 1);

        return ErrorNumber.NoError;
    }

    /// <inheritdoc cref="Aaru.CommonTypes.Interfaces.IFluxImage.GetAllFluxCaptures" />
    public ErrorNumber GetAllFluxCaptures(out List<FluxCapture> captures)
    {
        captures = _fluxTracks.Keys.Select(static k => new FluxCapture
                                   {
                                       Head            = k.head,
                                       Track           = k.track,
                                       SubTrack        = k.subTrack,
                                       CaptureIndex    = 0,
                                       IndexResolution = TICK_PICOSECONDS,
                                       DataResolution  = TICK_PICOSECONDS
                                   })
                              .ToList();

        return ErrorNumber.NoError;
    }

    /// <inheritdoc cref="Aaru.CommonTypes.Interfaces.IVerifiableImage.VerifyMediaImage" />
    public bool? VerifyMediaImage()
    {
        return _crcOk;
    }
}