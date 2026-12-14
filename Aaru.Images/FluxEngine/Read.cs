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
//     Reads FluxEngine flux files.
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
using System.IO;
using System.IO.Compression;
using System.Linq;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Helpers;
using Aaru.Logging;

namespace Aaru.Images;

public sealed partial class FluxEngine
{
#region IFluxImage Members

    /// <inheritdoc />
    public ErrorNumber Open(IFilter imageFilter)
    {
        Stream stream = imageFilter.GetDataForkStream();

        if(stream.Length < 16) return ErrorNumber.InvalidArgument;

        byte[] start = new byte[16];
        stream.Position = 0;
        stream.EnsureRead(start, 0, 16);

        _captures = new FluxCaptureStore();

        ErrorNumber errno;

        try
        {
            errno = start.AsSpan().SequenceEqual(_sqliteMagic) ? OpenSqlite(stream) : OpenFl2(stream);
        }
        catch(InvalidDataException)
        {
            AaruLogging.Error(Localization.FluxEngine_file_is_damaged);

            errno = ErrorNumber.InvalidArgument;
        }

        if(errno != ErrorNumber.NoError) return errno;

        if(_captures.Count == 0)
        {
            AaruLogging.Error(Localization.FluxEngine_file_has_no_flux);

            return ErrorNumber.NoData;
        }

        _imageInfo.Application          = "FluxEngine";
        _imageInfo.Cylinders            = (uint)(_captures.MaxTrack + 1);
        _imageInfo.Heads                = (uint)(_captures.MaxHead  + 1);
        _imageInfo.MediaType            = MediaType.Unknown;
        _imageInfo.MetadataMediaType    = MetadataMediaType.BlockMedia;
        _imageInfo.CreationTime         = imageFilter.CreationTime;
        _imageInfo.LastModificationTime = imageFilter.LastWriteTime;

        return ErrorNumber.NoError;
    }

    /// <summary>Reads an FL2 file: one protocol buffer message, <c>FluxFileProto</c> of <c>fl2.proto</c></summary>
    ErrorNumber OpenFl2(Stream stream)
    {
        ulong?                            magic   = null;
        ulong?                            version = null;
        List<(long position, int length)> tracks  = [];

        stream.Position = 0;

        while(stream.Position < stream.Length)
        {
            if(!TryReadVarint(stream, out ulong tag)) throw new InvalidDataException();

            int field    = (int)(tag >> 3);
            int wireType = (int)(tag & 7);

            switch(field)
            {
                case FIELD_MAGIC when wireType == WIRE_VARINT:
                    if(!TryReadVarint(stream, out ulong m)) throw new InvalidDataException();

                    magic = m;

                    break;
                case FIELD_VERSION when wireType == WIRE_VARINT:
                    if(!TryReadVarint(stream, out ulong v)) throw new InvalidDataException();

                    version = v;

                    break;
                case FIELD_TRACK when wireType == WIRE_LENGTH_DELIMITED:
                    if(!TryReadVarint(stream, out ulong length) ||
                       length > (ulong)(stream.Length - stream.Position))
                        throw new InvalidDataException();

                    tracks.Add((stream.Position, (int)length));
                    stream.Position += (long)length;

                    break;
                case FIELD_ROTATIONAL_PERIOD_MS when wireType == WIRE_FIXED64:
                    byte[] period = new byte[8];
                    stream.EnsureRead(period, 0, 8);

                    AaruLogging.Debug(MODULE_NAME, "rotational_period_ms = {0}", BitConverter.ToDouble(period, 0));

                    break;
                case FIELD_DRIVE_TYPE when wireType == WIRE_VARINT:
                    if(!TryReadVarint(stream, out ulong driveType)) throw new InvalidDataException();

                    AaruLogging.Debug(MODULE_NAME, "drive_type = {0}", (DriveType)driveType);

                    break;
                case FIELD_FORMAT_TYPE when wireType == WIRE_VARINT:
                    if(!TryReadVarint(stream, out ulong formatType)) throw new InvalidDataException();

                    AaruLogging.Debug(MODULE_NAME, "format_type = {0}", (FormatType)formatType);

                    break;
                default:
                    if(!TrySkipField(stream, wireType)) throw new InvalidDataException();

                    break;
            }
        }

        AaruLogging.Debug(MODULE_NAME, "magic = 0x{0:X8}, version = {1}", magic, version);

        if(magic != FL2_MAGIC) return ErrorNumber.InvalidArgument;

        if(version is not (1 or FL2_VERSION))
        {
            AaruLogging.Error(Localization.FluxEngine_unsupported_version_0, version);

            return ErrorNumber.NotSupported;
        }

        _stream = stream;

        foreach((long position, int length) in tracks) ReadFl2Track(position, length, version == 1);

        _imageInfo.Version = $"FL2 {version}";

        return ErrorNumber.NoError;
    }

    /// <summary>Reads a <c>TrackFluxProto</c> message, adding a capture for each of its reads</summary>
    /// <param name="position">Where the message is</param>
    /// <param name="length">Its length</param>
    /// <param name="desync">The reads are in one field, separated by <see cref="DESYNC" /> (FL2 version 1)</param>
    void ReadFl2Track(long position, int length, bool desync)
    {
        byte[] message = new byte[length];
        _stream.Position = position;
        _stream.EnsureRead(message, 0, length);

        long                          track = 0;
        long                          head  = 0;
        List<(int start, int length)> reads = [];
        int                           p     = 0;

        while(p < message.Length)
        {
            if(!TryReadVarint(message, ref p, out ulong tag)) throw new InvalidDataException();

            int field    = (int)(tag >> 3);
            int wireType = (int)(tag & 7);

            switch(field)
            {
                case FIELD_TRACK_TRACK when wireType == WIRE_VARINT:
                    if(!TryReadVarint(message, ref p, out ulong t)) throw new InvalidDataException();

                    track = (int)t;

                    break;
                case FIELD_TRACK_HEAD when wireType == WIRE_VARINT:
                    if(!TryReadVarint(message, ref p, out ulong h)) throw new InvalidDataException();

                    head = (int)h;

                    break;
                case FIELD_TRACK_FLUX when wireType == WIRE_LENGTH_DELIMITED:
                    if(!TryReadVarint(message, ref p, out ulong fluxLength) ||
                       fluxLength > (ulong)(message.Length - p))
                        throw new InvalidDataException();

                    if(desync)
                    {
                        reads.AddRange(SplitReads(message.AsSpan(p, (int)fluxLength))
                                          .Select(r => (p + r.start, r.length)));
                    }
                    else
                        reads.Add((p, (int)fluxLength));

                    p += (int)fluxLength;

                    break;
                default:
                    if(!TrySkipField(message, ref p, wireType)) throw new InvalidDataException();

                    break;
            }
        }

        if(track is < 0 or > ushort.MaxValue || head < 0) throw new InvalidDataException();

        AaruLogging.Debug(MODULE_NAME, "Track {0}, head {1}: {2} reads", track, head, reads.Count);

        foreach((int start, int readLength) in reads)
        {
            long offset = position + start;

            _captures.Add((uint)head, (ushort)track, TICK_RESOLUTION, () => ReadFl2Flux(offset, readLength));
        }
    }

    /// <summary>Reads the bytecode of a read of an FL2 file</summary>
    CaptureTicks ReadFl2Flux(long offset, int length)
    {
        byte[] bytecode = new byte[length];

        lock(_streamLock)
        {
            _stream.Position = offset;
            _stream.EnsureRead(bytecode, 0, length);
        }

        return DecodeSixBit(bytecode);
    }

    /// <summary>Gets the flux table of a FluxEngine SQLite file: <c>zdata</c>, or <c>rawdata</c> in version 0</summary>
    /// <returns>Its root page and column names, <c>null</c> if the database has none</returns>
    static (long rootPage, List<string> columns)? FindFluxTable(
        List<(string type, string name, string table, long rootPage, string sql)> schema)
    {
        if(schema is null) return null;

        foreach(string name in (string[])["zdata", "rawdata"])
        {
            (string type, string name, string table, long rootPage, string sql) entry =
                schema.FirstOrDefault(e => e.type == "table" && string.Equals(e.name, name,
                                                                   StringComparison.OrdinalIgnoreCase));

            if(entry.sql is null) continue;

            List<string> columns = ColumnNames(entry.sql);

            if(columns.Contains("track") && columns.Contains("side") && columns.Contains("data"))
                return (entry.rootPage, columns);
        }

        return null;
    }

    /// <summary>Gets the column names of a <c>CREATE TABLE</c> statement, in order</summary>
    static List<string> ColumnNames(string sql)
    {
        List<string> columns = [];
        int          open    = sql.IndexOf('(');
        int          close   = sql.LastIndexOf(')');

        if(open < 0 || close < open) return columns;

        // Definitions are separated by commas outside parentheses
        int depth = 0;
        int start = open + 1;

        for(int i = open + 1; i <= close; i++)
        {
            char c = sql[i];

            if(c == '(')
            {
                depth++;

                continue;
            }

            if(c == ')' && depth > 0)
            {
                depth--;

                continue;
            }

            if(c != ',' && i != close) continue;

            string definition = sql[start..i].Trim();
            start = i + 1;

            string first = definition.Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
                                     .FirstOrDefault()
                                    ?.Trim('"', '`', '[', ']')
                                     .ToLowerInvariant();

            if(first is null or "primary" or "unique" or "check" or "foreign" or "constraint") continue;

            columns.Add(first);
        }

        return columns;
    }

    /// <summary>Reads a SQLite flux file, from FluxEngine 2018-10 to 2021-12</summary>
    ErrorNumber OpenSqlite(Stream stream)
    {
        SqliteReader reader = SqliteReader.Open(stream);

        if(reader is null) return ErrorNumber.InvalidArgument;

        List<(string type, string name, string table, long rootPage, string sql)> schema = reader.Schema();

        (long rootPage, List<string> columns)? table = FindFluxTable(schema);

        if(table is null) return ErrorNumber.InvalidArgument;

        // Version 0 has no properties table
        long version = 0;

        (string type, string name, string table, long rootPage, string sql) properties =
            schema.FirstOrDefault(static e => e.type == "table" && e.name == "properties");

        if(properties.sql is not null)
        {
            List<string> columns = ColumnNames(properties.sql);
            int          key     = columns.IndexOf("key");
            int          value   = columns.IndexOf("value");

            foreach(object[] row in reader.Rows(properties.rootPage))
            {
                if(key < 0 || value < 0 || key >= row.Length || value >= row.Length) continue;

                if(row[key] is not "version") continue;

                version = row[value] switch
                          {
                              long number => number,
                              string text when long.TryParse(text, out long number) => number,
                              _ => 0
                          };
            }
        }

        AaruLogging.Debug(MODULE_NAME, "SQLite flux file of version {0}", version);

        Bytecode bytecode;

        switch(version)
        {
            case 0:
            case 1:
                bytecode = Bytecode.Intervals;

                break;
            case 2:
                bytecode = Bytecode.Opcodes;

                break;
            case 3:
                bytecode = Bytecode.SixBit;

                break;
            default:
                AaruLogging.Error(Localization.FluxEngine_unsupported_version_0, version);

                return ErrorNumber.NotSupported;
        }

        int trackColumn       = table.Value.columns.IndexOf("track");
        int sideColumn        = table.Value.columns.IndexOf("side");
        int dataColumn        = table.Value.columns.IndexOf("data");
        int compressionColumn = table.Value.columns.IndexOf("compression");

        // One read per track and side, a read again replacing the one before
        foreach(object[] row in reader.Rows(table.Value.rootPage))
        {
            if(trackColumn >= row.Length || sideColumn >= row.Length || dataColumn >= row.Length) continue;

            if(row[trackColumn] is not long track || row[sideColumn] is not long side ||
               row[dataColumn] is not byte[] data)
                continue;

            if(track is < 0 or > ushort.MaxValue || side < 0) throw new InvalidDataException();

            long compression = compressionColumn >= 0 && compressionColumn < row.Length
                                   ? row[compressionColumn] as long? ?? COMPRESSION_NONE
                                   : COMPRESSION_NONE;

            switch(compression)
            {
                case COMPRESSION_NONE:
                    break;
                case COMPRESSION_ZLIB:
                    data = Inflate(data);

                    break;
                default:
                    AaruLogging.Error(Localization.FluxEngine_unsupported_compression_0, compression);

                    return ErrorNumber.NotSupported;
            }

            CaptureTicks ticks = bytecode switch
                                 {
                                     Bytecode.Intervals => DecodeIntervals(data),
                                     Bytecode.Opcodes   => DecodeOpcodes(data),
                                     _                  => DecodeSixBit(data)
                                 };

            AaruLogging.Debug(MODULE_NAME, "Track {0}, side {1}: {2} bytes, {3} transitions, {4} index pulses", track,
                              side, data.Length, ticks.Data.Length, ticks.Index.Length);

            _captures.Add((uint)side, (ushort)track, TICK_RESOLUTION, () => ticks);
        }

        _imageInfo.Version = $"SQLite {version}";

        return ErrorNumber.NoError;
    }

    /// <summary>Decompresses zlib-compressed flux</summary>
    static byte[] Inflate(byte[] data)
    {
        using MemoryStream compressed = new(data);
        using ZLibStream   zlib       = new(compressed, CompressionMode.Decompress);
        using MemoryStream inflated   = new();

        zlib.CopyTo(inflated);

        return inflated.ToArray();
    }

    /// <inheritdoc />
    public ErrorNumber CapturesLength(uint head, ushort track, byte subTrack, out uint length)
    {
        length = 0;

        return _captures?.CapturesLength(head, track, subTrack, out length) ?? ErrorNumber.NotOpened;
    }

    /// <inheritdoc />
    public ErrorNumber ReadFluxIndexResolution(uint      head, ushort track, byte subTrack, uint captureIndex,
                                               out ulong resolution)
    {
        resolution = 0;

        return _captures?.ReadFluxResolution(head, track, subTrack, captureIndex, out resolution, out _) ??
               ErrorNumber.NotOpened;
    }

    /// <inheritdoc />
    public ErrorNumber ReadFluxDataResolution(uint      head, ushort track, byte subTrack, uint captureIndex,
                                              out ulong resolution)
    {
        resolution = 0;

        return _captures?.ReadFluxResolution(head, track, subTrack, captureIndex, out _, out resolution) ??
               ErrorNumber.NotOpened;
    }

    /// <inheritdoc />
    public ErrorNumber ReadFluxResolution(uint      head,            ushort    track, byte subTrack, uint captureIndex,
                                          out ulong indexResolution, out ulong dataResolution)
    {
        indexResolution = dataResolution = 0;

        return _captures?.ReadFluxResolution(head, track, subTrack, captureIndex, out indexResolution,
                                             out dataResolution) ?? ErrorNumber.NotOpened;
    }

    /// <inheritdoc />
    public ErrorNumber ReadFluxCapture(uint       head,            ushort    track, byte subTrack, uint captureIndex,
                                       out ulong  indexResolution, out ulong dataResolution, out byte[] indexBuffer,
                                       out byte[] dataBuffer)
    {
        indexResolution = dataResolution = 0;
        indexBuffer     = dataBuffer     = null;

        return _captures?.ReadFluxCapture(head, track, subTrack, captureIndex, out indexResolution,
                                          out dataResolution, out indexBuffer, out dataBuffer) ??
               ErrorNumber.NotOpened;
    }

    /// <inheritdoc />
    public ErrorNumber ReadFluxIndexCapture(uint       head, ushort track, byte subTrack, uint captureIndex,
                                            out byte[] buffer)
    {
        buffer = null;

        return _captures?.ReadFluxIndexCapture(head, track, subTrack, captureIndex, out buffer) ??
               ErrorNumber.NotOpened;
    }

    /// <inheritdoc />
    public ErrorNumber ReadFluxDataCapture(uint head, ushort track, byte subTrack, uint captureIndex, out byte[] buffer)
    {
        buffer = null;

        return _captures?.ReadFluxDataCapture(head, track, subTrack, captureIndex, out buffer) ??
               ErrorNumber.NotOpened;
    }

    /// <inheritdoc />
    public ErrorNumber SubTrackLength(uint head, ushort track, out byte length)
    {
        length = 0;

        return _captures?.SubTrackLength(head, track, out length) ?? ErrorNumber.NotOpened;
    }

    /// <inheritdoc />
    public ErrorNumber GetAllFluxCaptures(out List<FluxCapture> captures)
    {
        captures = [];

        return _captures?.GetAllFluxCaptures(out captures) ?? ErrorNumber.NotOpened;
    }

#endregion
}