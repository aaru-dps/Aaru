using System;
using System.Threading;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;

namespace Aaru.Images;

public sealed partial class AaruFormat
{
    // AARU_EXPORT int32_t AARU_CALL aaruf_set_floppy_mappings(void *context, const TrackLayoutMapping *mappings, size_t
    // count)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_set_floppy_mappings", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_set_floppy_mappings(IntPtr context, [In] byte[] mappings, nuint count);

    // AARU_EXPORT int32_t AARU_CALL aaruf_get_floppy_mappings(const void *context, TrackLayoutMapping *mappings, size_t
    // *count)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_get_floppy_mappings", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_get_floppy_mappings(IntPtr context, [Out] byte[] mappings, ref nuint count);

    // AARU_EXPORT int32_t AARU_CALL aaruf_set_floppy_skew_table(void *context, uint8_t table, const uint16_t *entries,
    // size_t count)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_set_floppy_skew_table", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_set_floppy_skew_table(IntPtr context, byte table, [In] ushort[] entries,
                                                              nuint count);

    // AARU_EXPORT int32_t AARU_CALL aaruf_get_floppy_skew_table(const void *context, uint8_t table, uint16_t *entries,
    // size_t *count)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_get_floppy_skew_table", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_get_floppy_skew_table(IntPtr context, byte table, [Out] ushort[] entries,
                                                              ref nuint count);

    // AARU_EXPORT int32_t AARU_CALL aaruf_set_floppy_piece_table(void *context, uint8_t table, const TrackLayoutPiece
    // *pieces, size_t count)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_set_floppy_piece_table", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_set_floppy_piece_table(IntPtr context, byte table, [In] byte[] pieces,
                                                               nuint count);

    // AARU_EXPORT int32_t AARU_CALL aaruf_get_floppy_piece_table(const void *context, uint8_t table, TrackLayoutPiece
    // *pieces, size_t *count)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_get_floppy_piece_table", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_get_floppy_piece_table(IntPtr context, byte table, [Out] byte[] pieces,
                                                               ref nuint count);

    // AARU_EXPORT int32_t AARU_CALL aaruf_write_floppy_track(void *context, const FloppyTrackInfo *info, const
    // FloppySectorInfo *sectors, size_t count, const uint8_t *data, size_t length)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_write_floppy_track", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_write_floppy_track(IntPtr context, [In] byte[] info, [In] byte[] sectors,
                                                           nuint count, [In] byte[] data, nuint length);

    // AARU_EXPORT int32_t AARU_CALL aaruf_write_floppy_track_long(void *context, const FloppyTrackInfo *info, const
    // FloppySectorInfo *sectors, size_t count, const uint8_t *data, size_t length)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_write_floppy_track_long", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_write_floppy_track_long(IntPtr context, [In] byte[] info, [In] byte[] sectors,
                                                                nuint count, [In] byte[] data, nuint length);

    // AARU_EXPORT int32_t AARU_CALL aaruf_write_floppy_sector(void *context, uint32_t head, uint16_t track, uint8_t
    // subtrack, uint32_t slot, const FloppySectorInfo *info, const uint8_t *data, uint32_t length)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_write_floppy_sector", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_write_floppy_sector(IntPtr context, uint head, ushort track, byte subTrack,
                                                            uint slot, [In] byte[] info, [In] byte[] data, uint length);

    // AARU_EXPORT int32_t AARU_CALL aaruf_write_floppy_sector_long(void *context, uint32_t head, uint16_t track,
    // uint8_t subtrack, uint32_t slot, const FloppySectorInfo *info, const uint8_t *data, uint32_t length)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_write_floppy_sector_long", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_write_floppy_sector_long(IntPtr context, uint head, ushort track, byte subTrack,
                                                                 uint slot, [In] byte[] info, [In] byte[] data,
                                                                 uint length);

    // AARU_EXPORT int32_t AARU_CALL aaruf_write_floppy_sector_tag(void *context, uint32_t head, uint16_t track, uint8_t
    // subtrack, uint32_t slot, int32_t tag, const uint8_t *data, uint32_t length)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_write_floppy_sector_tag", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_write_floppy_sector_tag(IntPtr context, uint head, ushort track, byte subTrack,
                                                                uint slot, SectorTagType tag, [In] byte[] data,
                                                                uint length);

    // AARU_EXPORT int32_t AARU_CALL aaruf_get_floppy_tracks(const void *context, FloppyTrackInfo *tracks, size_t
    // *count)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_get_floppy_tracks", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_get_floppy_tracks(IntPtr context, [Out] byte[] tracks, ref nuint count);

    // AARU_EXPORT int32_t AARU_CALL aaruf_get_floppy_track_layout(const void *context, uint32_t head, uint16_t track,
    // uint8_t subtrack, FloppyTrackInfo *info, FloppySectorInfo *sectors, size_t *count)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_get_floppy_track_layout", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_get_floppy_track_layout(IntPtr context, uint head, ushort track, byte subTrack,
                                                                [Out] byte[] info, [Out] byte[] sectors,
                                                                ref nuint count);

    // AARU_EXPORT int32_t AARU_CALL aaruf_find_floppy_sector(const void *context, uint32_t head, uint16_t track,
    // uint8_t subtrack, uint16_t id_sector, uint32_t occurrence, uint32_t *slot)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_find_floppy_sector", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_find_floppy_sector(IntPtr context, uint head, ushort track, byte subTrack,
                                                           ushort idSector, uint occurrence, out uint slot);

    // AARU_EXPORT int32_t AARU_CALL aaruf_read_floppy_sector(void *context, uint32_t head, uint16_t track, uint8_t
    // subtrack, uint32_t slot, uint8_t *data, uint32_t *length, FloppySectorInfo *info)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_read_floppy_sector", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_read_floppy_sector(IntPtr context, uint head, ushort track, byte subTrack,
                                                           uint slot, [Out] byte[] data, ref uint length,
                                                           [Out] byte[] info);

    // AARU_EXPORT int32_t AARU_CALL aaruf_read_floppy_sector_long(void *context, uint32_t head, uint16_t track, uint8_t
    // subtrack, uint32_t slot, uint8_t *data, uint32_t *length, FloppySectorInfo *info)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_read_floppy_sector_long", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_read_floppy_sector_long(IntPtr context, uint head, ushort track, byte subTrack,
                                                                uint slot, [Out] byte[] data, ref uint length,
                                                                [Out] byte[] info);

    // AARU_EXPORT int32_t AARU_CALL aaruf_read_floppy_sector_tag(void *context, uint32_t head, uint16_t track, uint8_t
    // subtrack, uint32_t slot, int32_t tag, uint8_t *data, uint32_t *length)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_read_floppy_sector_tag", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_read_floppy_sector_tag(IntPtr context, uint head, ushort track, byte subTrack,
                                                               uint slot, SectorTagType tag, [Out] byte[] data,
                                                               ref uint length);

    // AARU_EXPORT int32_t AARU_CALL aaruf_read_floppy_track(void *context, uint32_t head, uint16_t track, uint8_t
    // subtrack, uint8_t *data, size_t *length, FloppySectorInfo *sectors, size_t *count)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_read_floppy_track", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_read_floppy_track(IntPtr context, uint head, ushort track, byte subTrack,
                                                          [Out] byte[] data, ref nuint length, [Out] byte[] sectors,
                                                          ref nuint count);

    // AARU_EXPORT int32_t AARU_CALL aaruf_read_floppy_track_long(void *context, uint32_t head, uint16_t track, uint8_t
    // subtrack, uint8_t *data, size_t *length, FloppySectorInfo *sectors, size_t *count)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_read_floppy_track_long", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_read_floppy_track_long(IntPtr context, uint head, ushort track, byte subTrack,
                                                               [Out] byte[] data, ref nuint length,
                                                               [Out] byte[] sectors, ref nuint count);

    // AARU_EXPORT int32_t AARU_CALL aaruf_floppy_address_to_slot(const void *context, uint64_t address, uint8_t
    // negative, uint32_t twin_index, uint32_t *head, uint16_t *track, uint8_t *subtrack, uint32_t *slot)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_floppy_address_to_slot", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_floppy_address_to_slot(IntPtr context, ulong address, byte negative,
                                                               uint twinIndex, out uint head, out ushort track,
                                                               out byte subTrack, out uint slot);

    // AARU_EXPORT int32_t AARU_CALL aaruf_set_floppy_track_info(void *context, const FloppyTrackInfo *info)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_set_floppy_track_info", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_set_floppy_track_info(IntPtr context, [In] byte[] info);

    // AARU_EXPORT int32_t AARU_CALL aaruf_clear_floppy_track(void *context, uint32_t head, uint16_t track, uint8_t
    // subtrack)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_clear_floppy_track", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_clear_floppy_track(IntPtr context, uint head, ushort track, byte subTrack);

    /// <summary>The bytes of a packed structure, as the library takes it</summary>
    static byte[] StructBytes<T>(T value) where T : unmanaged
    {
        return MemoryMarshal.AsBytes(new ReadOnlySpan<T>(in value)).ToArray();
    }

    /// <summary>The bytes of an array of packed structures, as the library takes it</summary>
    static byte[] StructBytes<T>(T[] values) where T : unmanaged
    {
        return values is null ? null : MemoryMarshal.AsBytes(values.AsSpan()).ToArray();
    }

    /// <summary>The packed structures in the bytes the library gave</summary>
    static T[] FromStructBytes<T>(byte[] bytes, nuint count) where T : unmanaged
    {
        return MemoryMarshal.Cast<byte, T>(bytes)[..(int)count].ToArray();
    }

    /// <summary>Reads a slot of a track, in user data or long form, as the floppy image interface does</summary>
    ErrorNumber ReadFloppySlot(uint       head, ushort track, byte subTrack, uint slot, bool raw, out byte[] buffer,
                               out FloppySectorInfo info)
    {
        buffer = null;
        info   = default(FloppySectorInfo);
        uint length    = 0;
        var  infoBytes = new byte[Unsafe.SizeOf<FloppySectorInfo>()];

        Status res = raw
                         ? aaruf_read_floppy_sector_long(_context, head, track, subTrack, slot, null, ref length,
                                                         infoBytes)
                         : aaruf_read_floppy_sector(_context, head, track, subTrack, slot, null, ref length, infoBytes);

        info = MemoryMarshal.Read<FloppySectorInfo>(infoBytes);

        // No data field, or not imaged: the record has no data
        if(res == Status.SectorNotDumped) return ErrorNumber.NoData;

        if(res != Status.BufferTooSmall) return StatusToErrorNumber(res);

        buffer = new byte[length];

        res = raw
                  ? aaruf_read_floppy_sector_long(_context, head, track, subTrack, slot, buffer, ref length, infoBytes)
                  : aaruf_read_floppy_sector(_context, head, track, subTrack, slot, buffer, ref length, infoBytes);

        info = MemoryMarshal.Read<FloppySectorInfo>(infoBytes);

        if(res == Status.SectorNotDumped)
        {
            buffer = null;

            return ErrorNumber.NoData;
        }

        if(length < buffer.Length) Array.Resize(ref buffer, (int)length);

        return StatusToErrorNumber(res);
    }

    /// <summary>Reads every sector of a track and its records, as the floppy image interface does</summary>
    ErrorNumber ReadWholeFloppyTrack(uint head, ushort track, byte subTrack, bool raw, out byte[] buffer,
                                     out FloppySectorInfo[] sectors)
    {
        buffer  = null;
        sectors = null;
        nuint length = 0;
        nuint count  = 0;

        Status res = raw
                         ? aaruf_read_floppy_track_long(_context, head, track, subTrack, null, ref length, null,
                                                        ref count)
                         : aaruf_read_floppy_track(_context, head, track, subTrack, null, ref length, null, ref count);

        if(res != Status.BufferTooSmall && res != Status.Ok) return StatusToErrorNumber(res);

        buffer = new byte[length];
        var sectorBytes = new byte[count * (nuint)Unsafe.SizeOf<FloppySectorInfo>()];

        res = raw
                  ? aaruf_read_floppy_track_long(_context, head, track, subTrack, buffer, ref length, sectorBytes,
                                                 ref count)
                  : aaruf_read_floppy_track(_context, head, track, subTrack, buffer, ref length, sectorBytes,
                                            ref count);

        if(res != Status.Ok) return StatusToErrorNumber(res);

        sectors = FromStructBytes<FloppySectorInfo>(sectorBytes, count);

        return ErrorNumber.NoError;
    }

    /// <summary>Records a native write's status, for the writing interface's error message</summary>
    bool FloppyWriteResult(Status res)
    {
        if(res == Status.Ok) return true;

        ErrorMessage = StatusToErrorMessage(res);

        return false;
    }

#region IFloppyImage Members

    /// <inheritdoc />
    public IReadOnlyList<FloppyMapping> FloppyMappings
    {
        get
        {
            using Lock.Scope nativeGuard = _nativeLock.EnterScope();
            nuint count = 0;

            if(aaruf_get_floppy_mappings(_context, null, ref count) != Status.BufferTooSmall || count == 0) return [];

            var bytes = new byte[count * (nuint)Unsafe.SizeOf<FloppyMapping>()];

            return aaruf_get_floppy_mappings(_context, bytes, ref count) == Status.Ok
                       ? FromStructBytes<FloppyMapping>(bytes, count)
                       : [];
        }
    }

    /// <inheritdoc />
    public IReadOnlyDictionary<byte, ushort[]> FloppySkewTables
    {
        get
        {
            using Lock.Scope nativeGuard = _nativeLock.EnterScope();
            var tables = new Dictionary<byte, ushort[]>();

            // Only the tables the mappings name exist; a mapping with pieces names a piece table instead, and a
            // stream mapping its stream
            foreach(FloppyMapping mapping in FloppyMappings)
            {
                if(mapping.SkewTable == 0                                                         ||
                   (mapping.Flags & (FloppyMappingFlags.Pieces | FloppyMappingFlags.Stream)) != 0 ||
                   tables.ContainsKey(mapping.SkewTable))
                    continue;

                nuint count = 0;

                if(aaruf_get_floppy_skew_table(_context, mapping.SkewTable, null, ref count) != Status.BufferTooSmall ||
                   count == 0)
                    continue;

                var entries = new ushort[count];

                if(aaruf_get_floppy_skew_table(_context, mapping.SkewTable, entries, ref count) == Status.Ok)
                    tables[mapping.SkewTable] = entries;
            }

            return tables;
        }
    }

    /// <inheritdoc />
    public IReadOnlyDictionary<byte, FloppyPiece[]> FloppyPieceTables
    {
        get
        {
            using Lock.Scope nativeGuard = _nativeLock.EnterScope();
            var tables = new Dictionary<byte, FloppyPiece[]>();

            // Only the tables the mappings with pieces name exist. Without such mappings the library is not asked, so
            // one without piece tables still opens every other image
            foreach(FloppyMapping mapping in FloppyMappings)
            {
                if((mapping.Flags & FloppyMappingFlags.Pieces) == 0 || tables.ContainsKey(mapping.SkewTable)) continue;

                nuint count = 0;

                Status res = aaruf_get_floppy_piece_table(_context, mapping.SkewTable, null, ref count);

                if(res != Status.BufferTooSmall || count == 0)
                    continue;

                var bytes = new byte[count * (nuint)Unsafe.SizeOf<FloppyPiece>()];

                if(aaruf_get_floppy_piece_table(_context, mapping.SkewTable, bytes, ref count) == Status.Ok)
                    tables[mapping.SkewTable] = FromStructBytes<FloppyPiece>(bytes, count);
            }

            return tables;
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<FloppyTrackInfo> FloppyTracks
    {
        get
        {
            using Lock.Scope nativeGuard = _nativeLock.EnterScope();
            nuint count = 0;

            if(aaruf_get_floppy_tracks(_context, null, ref count) != Status.BufferTooSmall || count == 0) return [];

            var bytes = new byte[count * (nuint)Unsafe.SizeOf<FloppyTrackInfo>()];

            return aaruf_get_floppy_tracks(_context, bytes, ref count) == Status.Ok
                       ? FromStructBytes<FloppyTrackInfo>(bytes, count)
                       : [];
        }
    }

    /// <inheritdoc />
    public ErrorNumber GetFloppyTrackLayout(uint                   head, ushort track, byte subTrack, out FloppyTrackInfo info,
                                            out FloppySectorInfo[] sectors)
    {
        using Lock.Scope nativeGuard = _nativeLock.EnterScope();
        sectors = null;
        nuint count     = 0;
        var   infoBytes = new byte[Unsafe.SizeOf<FloppyTrackInfo>()];

        Status res = aaruf_get_floppy_track_layout(_context, head, track, subTrack, infoBytes, null, ref count);

        info = MemoryMarshal.Read<FloppyTrackInfo>(infoBytes);

        if(res == Status.Ok)
        {
            sectors = [];

            return ErrorNumber.NoError;
        }

        if(res != Status.BufferTooSmall) return StatusToErrorNumber(res);

        var sectorBytes = new byte[count * (nuint)Unsafe.SizeOf<FloppySectorInfo>()];
        res = aaruf_get_floppy_track_layout(_context, head, track, subTrack, infoBytes, sectorBytes, ref count);

        if(res != Status.Ok) return StatusToErrorNumber(res);

        info    = MemoryMarshal.Read<FloppyTrackInfo>(infoBytes);
        sectors = FromStructBytes<FloppySectorInfo>(sectorBytes, count);

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber FindFloppySector(uint head, ushort track, byte subTrack, ushort idSector, uint occurrence,
                                        out uint slot)
    {
        using Lock.Scope nativeGuard = _nativeLock.EnterScope();
        return StatusToErrorNumber(aaruf_find_floppy_sector(_context, head, track, subTrack, idSector, occurrence,
                                                            out slot));
    }

    /// <inheritdoc />
    public ErrorNumber ReadFloppySector(uint                 head, ushort track, byte subTrack, uint slot, out byte[] buffer,
                                        out FloppySectorInfo info)
    {
        using Lock.Scope nativeGuard = _nativeLock.EnterScope();
        return ReadFloppySlot(head, track, subTrack, slot, false, out buffer, out info);
    }

    /// <inheritdoc />
    public ErrorNumber ReadFloppySectorLong(uint                 head, ushort track, byte subTrack, uint slot,
                                            out byte[]           buffer, out FloppySectorInfo info)
    {
        using Lock.Scope nativeGuard = _nativeLock.EnterScope();
        return ReadFloppySlot(head, track, subTrack, slot, true, out buffer, out info);
    }

    /// <inheritdoc />
    public ErrorNumber ReadFloppySectorTag(uint       head, ushort track, byte subTrack, uint slot, SectorTagType tag,
                                           out byte[] buffer)
    {
        using Lock.Scope nativeGuard = _nativeLock.EnterScope();
        buffer = null;
        uint   length = 0;
        Status res    = aaruf_read_floppy_sector_tag(_context, head, track, subTrack, slot, tag, null, ref length);

        if(res != Status.BufferTooSmall && res != Status.IncorrectDataSize) return StatusToErrorNumber(res);

        buffer = new byte[length];
        res    = aaruf_read_floppy_sector_tag(_context, head, track, subTrack, slot, tag, buffer, ref length);

        if(length < buffer.Length && length > 0) Array.Resize(ref buffer, (int)length);

        return StatusToErrorNumber(res);
    }

    /// <inheritdoc />
    public ErrorNumber ReadFloppyTrack(uint head, ushort track, byte subTrack, out byte[] buffer,
                                       out FloppySectorInfo[] sectors)
    {
        using Lock.Scope nativeGuard = _nativeLock.EnterScope();
        return ReadWholeFloppyTrack(head, track, subTrack, false, out buffer, out sectors);
    }

    /// <inheritdoc />
    public ErrorNumber ReadFloppyTrackLong(uint head, ushort track, byte subTrack, out byte[] buffer,
                                           out FloppySectorInfo[] sectors)
    {
        using Lock.Scope nativeGuard = _nativeLock.EnterScope();
        return ReadWholeFloppyTrack(head, track, subTrack, true, out buffer, out sectors);
    }

    /// <inheritdoc />
    public ErrorNumber FloppyAddressToSlot(ulong sectorAddress, bool negative, uint twinIndex, out uint head,
                                           out ushort track, out byte subTrack, out uint slot)
    {
        using Lock.Scope nativeGuard = _nativeLock.EnterScope();
        return StatusToErrorNumber(aaruf_floppy_address_to_slot(_context,
                                                                sectorAddress,
                                                                negative ? (byte)1 : (byte)0,
                                                                twinIndex,
                                                                out head,
                                                                out track,
                                                                out subTrack,
                                                                out slot));
    }

#endregion

#region IWritableFloppyImage Members

    /// <inheritdoc />
    public bool SetFloppyMappings(FloppyMapping[] mappings)
    {
        using Lock.Scope nativeGuard = _nativeLock.EnterScope();
        return FloppyWriteResult(aaruf_set_floppy_mappings(_context, StructBytes(mappings),
                                                           (nuint)(mappings?.Length ?? 0)));
    }

    /// <inheritdoc />
    public bool SetFloppySkewTable(byte table, ushort[] entries)
    {
        using Lock.Scope nativeGuard = _nativeLock.EnterScope();
        return FloppyWriteResult(aaruf_set_floppy_skew_table(_context, table, entries, (nuint)(entries?.Length ?? 0)));
    }

    /// <inheritdoc />
    public bool SetFloppyPieceTable(byte table, FloppyPiece[] pieces)
    {
        using Lock.Scope nativeGuard = _nativeLock.EnterScope();
        return FloppyWriteResult(aaruf_set_floppy_piece_table(_context, table, StructBytes(pieces),
                                                              (nuint)(pieces?.Length ?? 0)));
    }

    /// <inheritdoc />
    public bool WriteFloppyTrack(FloppyTrackInfo info, FloppySectorInfo[] sectors, byte[] data)
    {
        using Lock.Scope nativeGuard = _nativeLock.EnterScope();
        return FloppyWriteResult(aaruf_write_floppy_track(_context,
                                                          StructBytes(info),
                                                          StructBytes(sectors),
                                                          (nuint)(sectors?.Length ?? 0),
                                                          data,
                                                          (nuint)(data?.Length ?? 0)));
    }

    /// <inheritdoc />
    public bool WriteFloppyTrackLong(FloppyTrackInfo info, FloppySectorInfo[] sectors, byte[] data)
    {
        using Lock.Scope nativeGuard = _nativeLock.EnterScope();
        return FloppyWriteResult(aaruf_write_floppy_track_long(_context,
                                                               StructBytes(info),
                                                               StructBytes(sectors),
                                                               (nuint)(sectors?.Length ?? 0),
                                                               data,
                                                               (nuint)(data?.Length ?? 0)));
    }

    /// <inheritdoc />
    public bool WriteFloppySector(uint head, ushort track, byte subTrack, uint slot, FloppySectorInfo info, byte[] data)
    {
        using Lock.Scope nativeGuard = _nativeLock.EnterScope();
        return FloppyWriteResult(aaruf_write_floppy_sector(_context,
                                                           head,
                                                           track,
                                                           subTrack,
                                                           slot,
                                                           StructBytes(info),
                                                           data,
                                                           (uint)(data?.Length ?? 0)));
    }

    /// <inheritdoc />
    public bool WriteFloppySectorLong(uint head, ushort track, byte subTrack, uint slot, FloppySectorInfo info,
                                      byte[] data)
    {
        using Lock.Scope nativeGuard = _nativeLock.EnterScope();
        return FloppyWriteResult(aaruf_write_floppy_sector_long(_context,
                                                                head,
                                                                track,
                                                                subTrack,
                                                                slot,
                                                                StructBytes(info),
                                                                data,
                                                                (uint)(data?.Length ?? 0)));
    }

    /// <inheritdoc />
    public bool WriteFloppySectorTag(uint head, ushort track, byte subTrack, uint slot, SectorTagType tag, byte[] data)
    {
        using Lock.Scope nativeGuard = _nativeLock.EnterScope();
        return FloppyWriteResult(aaruf_write_floppy_sector_tag(_context,
                                                               head,
                                                               track,
                                                               subTrack,
                                                               slot,
                                                               tag,
                                                               data,
                                                               (uint)(data?.Length ?? 0)));
    }

    /// <inheritdoc />
    public bool SetFloppyTrackInfo(FloppyTrackInfo info)
    {
        using Lock.Scope nativeGuard = _nativeLock.EnterScope();
        return FloppyWriteResult(aaruf_set_floppy_track_info(_context, StructBytes(info)));
    }

    /// <inheritdoc />
    public bool ClearFloppyTrack(uint head, ushort track, byte subTrack)
    {
        using Lock.Scope nativeGuard = _nativeLock.EnterScope();
        return FloppyWriteResult(aaruf_clear_floppy_track(_context, head, track, subTrack));
    }

#endregion
}