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
//     Reads AFF4 images.
//
// --[ License ] --------------------------------------------------------------
//
//     This library is free software; you can redistribute it and/or modify
//     it under the terms of the GNU Lesser General Public License as
//     published by the Free Software Foundation; either version 2.1 of the
//     License, or (at your option) any later version.
//
//     This library is distributed in the hope that it will be useful, but
//     WITHOUT ANY WARRANTY; without even the implied warranty of
//     MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU
//     Lesser General Public License for more details.
//
//     You should have received a copy of the GNU Lesser General Public
//     License along with this library; if not, see <http://www.gnu.org/licenses/>.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.Logging;

namespace Aaru.Images;

public sealed partial class Aff4
{
#region IMediaImage Members

    /// <inheritdoc />
    public ErrorNumber Open(IFilter imageFilter)
    {
        _stream = imageFilter.GetDataForkStream();

        if(!ReadZipDirectory(_stream, out _members, out string comment)) return ErrorNumber.InvalidArgument;

        _chunkCache           = [];
        _imageStreams         = [];
        _targets              = [];
        _compressedMember     = null;
        _compressedMemberName = null;

        // The volume URN is in the ZIP comment, and in a member for the standard format
        _volumeUrn = comment?.Trim('\0', ' ', '\r', '\n');

        if(string.IsNullOrEmpty(_volumeUrn) || !_volumeUrn.StartsWith("aff4://", StringComparison.Ordinal))
        {
            byte[] description = ReadMember(MEMBER_DESCRIPTION);

            _volumeUrn = description is null ? null : Encoding.UTF8.GetString(description).Trim('\0', ' ', '\r', '\n');
        }

        byte[] information = ReadMember(MEMBER_INFORMATION);

        if(information is null) return ErrorNumber.InvalidArgument;

        _triples = TurtleParser.Parse(Encoding.UTF8.GetString(information));

        if(_triples is null)
        {
            AaruLogging.Error(Localization.Aff4_Cannot_parse_metadata);

            return ErrorNumber.InvalidArgument;
        }

        _legacy = _triples.Values.SelectMany(static p => p.Keys)
                          .Any(static p => p.StartsWith(NAMESPACE_AFF4_LEGACY, StringComparison.Ordinal));

        if(SubjectsOfType("EncryptedStream").Any() ||
           _triples.Values.Any(static p => p.Keys.Any(static k => LocalName(k) == "keyBag")))
        {
            AaruLogging.Error(Localization.Encrypted_images_are_not_yet_supported);

            return ErrorNumber.NotSupported;
        }

        // Disk images first, then any image, then the data itself
        string image = SubjectsOfType("DiskImage").FirstOrDefault() ??
                       SubjectsOfType("Image").FirstOrDefault()     ??
                       SubjectsOfType("Map").FirstOrDefault()       ??
                       SubjectsOfType("ImageStream", "stream").FirstOrDefault();

        if(image is null)
        {
            AaruLogging.Error(Localization.Aff4_Container_does_not_hold_a_disk_image);

            return ErrorNumber.InvalidArgument;
        }

        // Legacy images are the map themselves
        string data = Value(image, "dataStream") ?? image;

        ErrorNumber errno;

        if(HasType(data, "Map"))
            errno = LoadMap(data);
        else
        {
            errno = AddTarget(data, out int target);

            if(errno == ErrorNumber.NoError)
            {
                _map       = [new MapEntry(0, _imageStreams[_targets[target].Stream].Size, 0, target)];
                _gapTarget = AddSymbolicTarget(new Target(TargetKind.Repeat, 0, -1));
            }
        }

        if(errno != ErrorNumber.NoError) return errno;

        _size = NumericValue(image, "size") ??
                NumericValue(data, "size") ?? (_map.Length > 0 ? _map[^1].MappedOffset + _map[^1].Length : 0);

        uint sectorSize = (uint)(NumericValue(image, "blockSize", "sectorSize") ?? 512);

        if(_size == 0 || sectorSize == 0) return ErrorNumber.InvalidArgument;

        _maxCachedChunks = (int)Math.Max(1, MAX_CACHE_SIZE / Math.Max(1, _imageStreams.Select(static s => s.ChunkSize)
                                                                          .DefaultIfEmpty(1u)
                                                                          .Max()));

        _imageInfo.SectorSize           = sectorSize;
        _imageInfo.Sectors              = (_size + sectorSize - 1) / sectorSize;
        _imageInfo.ImageSize            = _size;
        _imageInfo.MediaType            = MediaType.GENERIC_HDD;
        _imageInfo.MetadataMediaType    = MetadataMediaType.BlockMedia;
        _imageInfo.CreationTime         = imageFilter.CreationTime;
        _imageInfo.LastModificationTime = imageFilter.LastWriteTime;

        FillMetadata(image);

        AaruLogging.Debug(MODULE_NAME,
                          "Image {0}, size {1}, sector size {2}, {3} map entries, {4} image streams, legacy {5}",
                          image,
                          _size,
                          sectorSize,
                          _map.Length,
                          _imageStreams.Count,
                          _legacy);

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadSector(ulong sectorAddress, bool negative, out byte[] buffer, out SectorStatus sectorStatus)
    {
        sectorStatus = SectorStatus.NotDumped;

        ErrorNumber errno = ReadSectors(sectorAddress, negative, 1, out buffer, out SectorStatus[] statuses);

        if(errno == ErrorNumber.NoError) sectorStatus = statuses[0];

        return errno;
    }

    /// <inheritdoc />
    public ErrorNumber ReadSectors(ulong              sectorAddress, bool negative, uint length, out byte[] buffer,
                                   out SectorStatus[] sectorStatus)
    {
        buffer       = null;
        sectorStatus = null;

        if(negative) return ErrorNumber.NotSupported;

        if(sectorAddress >= _imageInfo.Sectors || length > _imageInfo.Sectors - sectorAddress)
            return ErrorNumber.OutOfRange;

        uint  sectorSize = _imageInfo.SectorSize;
        ulong start      = sectorAddress * sectorSize;
        ulong end        = Math.Min(start + (ulong)length * sectorSize, _size);

        buffer       = new byte[length * sectorSize];
        sectorStatus = new SectorStatus[length];
        Array.Fill(sectorStatus, SectorStatus.Dumped);

        ulong position = start;

        while(position < end)
        {
            // Last entry starting at or before the position
            int   low  = 0;
            int   high = _map.Length - 1;
            int   found = -1;

            while(low <= high)
            {
                int middle = low + (high - low) / 2;

                if(_map[middle].MappedOffset <= position)
                {
                    found = middle;
                    low   = middle + 1;
                }
                else
                    high = middle - 1;
            }

            int   target;
            ulong targetOffset;
            ulong pieceEnd;

            if(found >= 0 && position < _map[found].MappedOffset + _map[found].Length)
            {
                target       = _map[found].Target;
                targetOffset = _map[found].TargetOffset + (position - _map[found].MappedOffset);
                pieceEnd     = Math.Min(end, _map[found].MappedOffset + _map[found].Length);
            }
            else
            {
                // Not in the map, the gap stream fills it until the next entry
                target       = _gapTarget;
                targetOffset = position;
                pieceEnd     = found + 1 < _map.Length ? Math.Min(end, _map[found + 1].MappedOffset) : end;
            }

            int count = (int)(pieceEnd - position);

            ErrorNumber errno = ReadTarget(target,
                                           targetOffset,
                                           buffer,
                                           (int)(position - start),
                                           count,
                                           out SectorStatus status);

            if(errno != ErrorNumber.NoError) return errno;

            if(status != SectorStatus.Dumped)
            {
                ulong firstSector = (position - start) / sectorSize;
                ulong lastSector  = (pieceEnd  - start - 1) / sectorSize;

                for(ulong s = firstSector; s <= lastSector; s++)
                    if(sectorStatus[s] != SectorStatus.Errored) sectorStatus[s] = status;
            }

            position = pieceEnd;
        }

        return ErrorNumber.NoError;
    }

#endregion

    /// <summary>Loads a map and the targets it refers to</summary>
    ErrorNumber LoadMap(string mapUrn)
    {
        string mapMember   = MemberName(mapUrn, MEMBER_MAP);
        string indexMember = MemberName(mapUrn, MEMBER_MAP_INDEX);

        byte[] mapData   = mapMember   is null ? null : ReadMember(mapMember);
        byte[] indexData = indexMember is null ? null : ReadMember(indexMember);

        if(mapData is null || indexData is null)
        {
            AaruLogging.Error(Localization.Aff4_Cannot_read_map_0, mapUrn);

            return ErrorNumber.InvalidArgument;
        }

        string[] targetUrns = Encoding.UTF8.GetString(indexData)
                                       .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries |
                                                            StringSplitOptions.TrimEntries);

        int[] targets = new int[targetUrns.Length];

        for(int i = 0; i < targetUrns.Length; i++)
        {
            ErrorNumber errno = AddTarget(targetUrns[i], out targets[i]);

            if(errno != ErrorNumber.NoError) return errno;
        }

        string gapUrn = Value(mapUrn, "mapGapDefaultStream");

        if(gapUrn is null)
            _gapTarget = AddSymbolicTarget(new Target(TargetKind.Repeat, 0, -1));
        else
        {
            ErrorNumber errno = AddTarget(gapUrn, out _gapTarget);

            if(errno != ErrorNumber.NoError) return errno;
        }

        List<MapEntry> entries = [];

        for(int i = 0; i + MAP_ENTRY_SIZE <= mapData.Length; i += MAP_ENTRY_SIZE)
        {
            ulong mappedOffset = BitConverter.ToUInt64(mapData, i);
            ulong length       = BitConverter.ToUInt64(mapData, i + 8);
            ulong targetOffset = BitConverter.ToUInt64(mapData, i + 16);
            uint  targetId     = BitConverter.ToUInt32(mapData, i + 24);

            if(length == 0) continue;

            if(targetId >= targets.Length)
            {
                AaruLogging.Error(Localization.Aff4_Cannot_read_map_0, mapUrn);

                return ErrorNumber.InvalidArgument;
            }

            entries.Add(new MapEntry(mappedOffset, length, targetOffset, targets[targetId]));
        }

        _map = entries.OrderBy(static e => e.MappedOffset).ToArray();

        return ErrorNumber.NoError;
    }

    /// <summary>Adds a symbolic target, reusing an identical one</summary>
    int AddSymbolicTarget(Target target)
    {
        int existing = _targets.FindIndex(t => t.Kind == target.Kind && t.Fill == target.Fill && t.Stream < 0);

        if(existing >= 0) return existing;

        _targets.Add(target);

        return _targets.Count - 1;
    }

    /// <summary>Adds a map target from its URN, either a symbolic stream or an image stream in the container</summary>
    ErrorNumber AddTarget(string urn, out int target)
    {
        target = -1;

        string name = LocalName(urn);

        if(name is null && urn.StartsWith(NAMESPACE_SYMBOLIC_LEGACY, StringComparison.Ordinal))
            name = "SymbolicStream" + urn[NAMESPACE_SYMBOLIC_LEGACY.Length..];

        if(name is not null)
        {
            if(name.StartsWith("SymbolicStream", StringComparison.Ordinal)) name = name["SymbolicStream".Length..];

            switch(name)
            {
                case "Zero":
                    target = AddSymbolicTarget(new Target(TargetKind.Repeat, 0, -1));

                    return ErrorNumber.NoError;
                case "UnknownData":
                    target = AddSymbolicTarget(new Target(TargetKind.Unknown, 0, -1));

                    return ErrorNumber.NoError;
                case "UnreadableData":
                    target = AddSymbolicTarget(new Target(TargetKind.Unreadable, 0, -1));

                    return ErrorNumber.NoError;
            }

            if(name.Length == 2 &&
               byte.TryParse(name, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte fill))
            {
                target = AddSymbolicTarget(new Target(TargetKind.Repeat, fill, -1));

                return ErrorNumber.NoError;
            }
        }

        int streamIndex = _imageStreams.FindIndex(s => s.Urn == urn);

        if(streamIndex < 0)
        {
            ErrorNumber errno = LoadImageStream(urn, out streamIndex);

            if(errno != ErrorNumber.NoError) return errno;
        }

        target = _targets.FindIndex(t => t.Kind == TargetKind.Stream && t.Stream == streamIndex);

        if(target >= 0) return ErrorNumber.NoError;

        _targets.Add(new Target(TargetKind.Stream, 0, streamIndex));
        target = _targets.Count - 1;

        return ErrorNumber.NoError;
    }

    /// <summary>Loads the description of an image stream</summary>
    ErrorNumber LoadImageStream(string urn, out int streamIndex)
    {
        streamIndex = -1;

        // Streams stored in another container of a striped image are not here
        if(!HasType(urn, "ImageStream", "stream") ||
           MemberName(urn, 0UL.ToString("D8", CultureInfo.InvariantCulture)) is null)
        {
            AaruLogging.Error(Localization.Aff4_Stream_0_is_not_in_this_container, urn);

            return ErrorNumber.NotSupported;
        }

        string compression = Value(urn, "compressionMethod");
        Codec? codec       = GetCodec(compression);

        if(codec is null)
        {
            AaruLogging.Error(Localization.Aff4_Unknown_compression_method_0, compression);

            return ErrorNumber.NotSupported;
        }

        ImageStream stream = new()
        {
            Urn             = urn,
            ChunkSize       = (uint)(NumericValue(urn, "chunkSize", "chunk_size")              ?? 32768),
            ChunksInSegment = (uint)(NumericValue(urn, "chunksInSegment", "chunks_in_segment") ?? 2048),
            Size            = NumericValue(urn, "size") ?? 0,
            Codec           = codec.Value,
            Hashes          = Values(urn, "hash").ToList()
        };

        if(stream.ChunkSize == 0 || stream.ChunksInSegment == 0) return ErrorNumber.InvalidArgument;

        _imageStreams.Add(stream);
        streamIndex = _imageStreams.Count - 1;

        AaruLogging.Debug(MODULE_NAME,
                          "Image stream {0}: {1} bytes, chunks of {2} bytes, {3} chunks per bevy, {4}",
                          urn,
                          stream.Size,
                          stream.ChunkSize,
                          stream.ChunksInSegment,
                          stream.Codec);

        return ErrorNumber.NoError;
    }

    /// <summary>Reads from a map target</summary>
    /// <param name="targetIndex">Index of the target</param>
    /// <param name="offset">Offset in the target</param>
    /// <param name="buffer">Buffer to read into</param>
    /// <param name="bufferOffset">Offset in the buffer</param>
    /// <param name="count">Bytes to read</param>
    /// <param name="status">Status of the data read</param>
    ErrorNumber ReadTarget(int    targetIndex, ulong offset, byte[] buffer, int bufferOffset, int count,
                           out SectorStatus status)
    {
        Target target = _targets[targetIndex];
        status = SectorStatus.Dumped;

        switch(target.Kind)
        {
            case TargetKind.Repeat:
                if(target.Fill != 0) buffer.AsSpan(bufferOffset, count).Fill(target.Fill);

                return ErrorNumber.NoError;
            case TargetKind.Unknown:
            case TargetKind.Unreadable:
                string text = target.Kind == TargetKind.Unknown ? UNKNOWN_DATA_TEXT : UNREADABLE_DATA_TEXT;

                // The text repeats from the start of each tile
                for(int i = 0; i < count; i++)
                {
                    ulong inTile = (offset + (ulong)i) % SYMBOLIC_TILE_SIZE;
                    buffer[bufferOffset + i] = (byte)text[(int)(inTile % (ulong)text.Length)];
                }

                status = target.Kind == TargetKind.Unknown ? SectorStatus.NotDumped : SectorStatus.Errored;

                return ErrorNumber.NoError;
        }

        ImageStream stream = _imageStreams[target.Stream];

        while(count > 0)
        {
            ulong chunkNumber   = offset / stream.ChunkSize;
            int   offsetInChunk = (int)(offset % stream.ChunkSize);
            int   piece         = Math.Min(count, (int)stream.ChunkSize - offsetInChunk);

            // Past the end of the stream there is nothing
            if(offset < stream.Size)
            {
                ErrorNumber errno = ReadChunk(target.Stream, chunkNumber, out byte[] chunk);

                if(errno != ErrorNumber.NoError) return errno;

                if(chunk is null)
                    status = SectorStatus.NotDumped;
                else
                    Array.Copy(chunk, offsetInChunk, buffer, bufferOffset, piece);
            }

            offset       += (ulong)piece;
            bufferOffset += piece;
            count        -= piece;
        }

        return ErrorNumber.NoError;
    }

    /// <summary>Fills the image information from the container metadata</summary>
    void FillMetadata(string image)
    {
        _imageInfo.DriveManufacturer     = Value(image, "diskMake", "make");
        _imageInfo.DriveModel            = Value(image, "diskModel", "model");
        _imageInfo.DriveSerialNumber     = Value(image, "diskSerial", "serial");
        _imageInfo.DriveFirmwareRevision = Value(image, "diskFirmware", "firmwareString");

        byte[] versionData = ReadMember(MEMBER_VERSION);

        if(versionData is not null)
        {
            Dictionary<string, string> version = Encoding.UTF8.GetString(versionData)
                                                         .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
                                                         .Select(static l => l.Split('=', 2))
                                                         .Where(static p => p.Length == 2)
                                                         .GroupBy(static p => p[0].Trim())
                                                         .ToDictionary(static g => g.Key,
                                                                       static g => g.First()[1].Trim());

            if(version.TryGetValue("major", out string major) && version.TryGetValue("minor", out string minor))
                _imageInfo.Version = major + "." + minor;

            if(version.TryGetValue("tool", out string tool)) _imageInfo.Application = tool;
        }

        string created = SubjectsOfType("ZipVolume", "zip_volume")
                        .Select(s => Value(s, "creationTime"))
                        .Concat(SubjectsOfType("TimeStamps").Select(s => Value(s, "startTime")))
                        .FirstOrDefault(static t => t is not null);

        if(DateTime.TryParse(created,
                             CultureInfo.InvariantCulture,
                             DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
                             out DateTime creationTime))
            _imageInfo.CreationTime = creationTime;

        List<string> comments = [];

        foreach(string details in SubjectsOfType("CaseDetails"))
        {
            AddComment(comments, Localization.Forensic_case_name_0, Value(details, "caseName"));
            AddComment(comments, "{0}",                             Value(details, "caseDescription"));
            AddComment(comments, Localization.Forensic_examiner_0,  Value(details, "examiner"));
        }

        foreach(string notes in SubjectsOfType("CaseNotes"))
        {
            AddComment(comments, Localization.Forensic_case_number_0,     Value(notes, "caseNumber"));
            AddComment(comments, Localization.Forensic_evidence_number_0, Value(notes, "evidenceNumber"));
            AddComment(comments, Localization.Forensic_examiner_0,        Value(notes, "examiner"));
            AddComment(comments, "{0}",                                   Value(notes, "notes"));
        }

        // Legacy images keep the case details in the image
        AddComment(comments, Localization.Forensic_case_name_0, Value(image, "caseName"));
        AddComment(comments, "{0}",                             Value(image, "caseDescription"));

        if(comments.Count > 0) _imageInfo.Comments = string.Join("\n", comments);
    }

    static void AddComment(List<string> comments, string format, string value)
    {
        if(value is null) return;

        string comment = string.Format(format, value);

        if(!comments.Contains(comment)) comments.Add(comment);
    }
}