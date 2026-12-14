using System;
using System.Threading;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;

namespace Aaru.Images;

public sealed partial class AaruFormat
{
#region IWritableBitstreamImage Members

    /// <inheritdoc />
    public BitstreamImageCapabilities BitstreamCapabilities => BitstreamImageCapabilities.CanStoreWeakMasks          |
                                                               BitstreamImageCapabilities.CanStoreCellTimes          |
                                                               BitstreamImageCapabilities.CanStoreSources            |
                                                               BitstreamImageCapabilities.CanStoreProvenance         |
                                                               BitstreamImageCapabilities.CanStoreSubTracks          |
                                                               BitstreamImageCapabilities.CanStoreSectorHoles        |
                                                               BitstreamImageCapabilities.CanStoreTracksWithoutIndex |
                                                               BitstreamImageCapabilities.CanStoreWriteSplice;

    /// <inheritdoc />
    public ErrorNumber GetAllBitstreams(out List<BitstreamInfo> bitstreams)
    {
        using Lock.Scope nativeGuard = _nativeLock.EnterScope();
        bitstreams = [];

        nuint  count = 0;
        Status res   = aaruf_get_bitstreams(_context, null, ref count);

        // An image without bitstreams has none to list
        if(res == Status.BitstreamNotFound) return ErrorNumber.NoError;

        if(res != Status.BufferTooSmall)
        {
            ErrorMessage = StatusToErrorMessage(res);

            return StatusToErrorNumber(res);
        }

        byte[] buffer = new byte[(int)count * Unsafe.SizeOf<BitstreamInfo>()];
        res = aaruf_get_bitstreams(_context, buffer, ref count);

        if(res != Status.Ok)
        {
            ErrorMessage = StatusToErrorMessage(res);

            return StatusToErrorNumber(res);
        }

        bitstreams.AddRange(FromStructBytes<BitstreamInfo>(buffer, count));

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadBitstream(uint head, ushort track, byte subTrack, out BitstreamInfo info, out byte[] bits,
                                     out uint[] indexOffsets)
    {
        using Lock.Scope nativeGuard = _nativeLock.EnterScope();
        bits         = null;
        indexOffsets = null;

        info = default(BitstreamInfo);

        byte[] infoBytes  = new byte[Unsafe.SizeOf<BitstreamInfo>()];
        nuint  bitsLength = 0, indexCount = 0, weakLength = 0;
        Status res = aaruf_read_bitstream(_context, head, track, subTrack, infoBytes, null, ref bitsLength, null,
                                          ref indexCount, null, ref weakLength);

        if(res != Status.Ok)
        {
            ErrorMessage = StatusToErrorMessage(res);

            return StatusToErrorNumber(res);
        }

        bits         = new byte[(int)bitsLength];
        indexOffsets = new uint[(int)indexCount];

        res = aaruf_read_bitstream(_context, head, track, subTrack, infoBytes, bits, ref bitsLength, indexOffsets,
                                   ref indexCount, null, ref weakLength);

        if(res == Status.Ok)
        {
            info = MemoryMarshal.Read<BitstreamInfo>(infoBytes);

            return ErrorNumber.NoError;
        }

        bits         = null;
        indexOffsets = null;
        ErrorMessage = StatusToErrorMessage(res);

        return StatusToErrorNumber(res);
    }

    /// <inheritdoc />
    public ErrorNumber ReadBitstreamWeakMask(uint head, ushort track, byte subTrack, out byte[] mask)
    {
        using Lock.Scope nativeGuard = _nativeLock.EnterScope();
        mask = null;

        nuint  bitsLength = 0, indexCount = 0, weakLength = 0;
        Status res = aaruf_read_bitstream(_context, head, track, subTrack, null, null, ref bitsLength, null,
                                          ref indexCount, null, ref weakLength);

        if(res != Status.Ok)
        {
            ErrorMessage = StatusToErrorMessage(res);

            return StatusToErrorNumber(res);
        }

        if(weakLength == 0) return ErrorNumber.NoData;

        byte[] weak = new byte[(int)weakLength];
        res = aaruf_read_bitstream(_context, head, track, subTrack, null, null, ref bitsLength, null, ref indexCount,
                                   weak, ref weakLength);

        if(res != Status.Ok)
        {
            ErrorMessage = StatusToErrorMessage(res);

            return StatusToErrorNumber(res);
        }

        mask = weak;

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadBitstreamCellTimes(uint head, ushort track, byte subTrack, out BitstreamCellRun[] runs)
    {
        using Lock.Scope nativeGuard = _nativeLock.EnterScope();
        runs = null;

        nuint  count = 0;
        Status res   = aaruf_read_bitstream_cells(_context, head, track, subTrack, null, ref count);

        if(res == Status.Ok) return ErrorNumber.NoData;

        if(res != Status.BufferTooSmall)
        {
            ErrorMessage = StatusToErrorMessage(res);

            return StatusToErrorNumber(res);
        }

        byte[] buffer = new byte[(int)count * Unsafe.SizeOf<BitstreamCellRun>()];
        res = aaruf_read_bitstream_cells(_context, head, track, subTrack, buffer, ref count);

        if(res != Status.Ok)
        {
            ErrorMessage = StatusToErrorMessage(res);

            return StatusToErrorNumber(res);
        }

        runs = FromStructBytes<BitstreamCellRun>(buffer, count);

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadBitstreamSources(uint head, ushort track, byte subTrack, out BitstreamSource[] sources)
    {
        using Lock.Scope nativeGuard = _nativeLock.EnterScope();
        sources = null;

        nuint  count = 0;
        Status res   = aaruf_read_bitstream_sources(_context, head, track, subTrack, null, ref count);

        if(res == Status.Ok) return ErrorNumber.NoData;

        if(res != Status.BufferTooSmall)
        {
            ErrorMessage = StatusToErrorMessage(res);

            return StatusToErrorNumber(res);
        }

        byte[] buffer = new byte[(int)count * Unsafe.SizeOf<BitstreamSource>()];
        res = aaruf_read_bitstream_sources(_context, head, track, subTrack, buffer, ref count);

        if(res != Status.Ok)
        {
            ErrorMessage = StatusToErrorMessage(res);

            return StatusToErrorNumber(res);
        }

        sources = FromStructBytes<BitstreamSource>(buffer, count);

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadBitstreamProvenance(uint head, ushort track, byte subTrack, out string provenance)
    {
        using Lock.Scope nativeGuard = _nativeLock.EnterScope();
        provenance = null;

        nuint  length = 0;
        Status res    = aaruf_read_bitstream_provenance(_context, head, track, subTrack, null, ref length);

        if(res == Status.Ok) return ErrorNumber.NoData;

        if(res != Status.BufferTooSmall)
        {
            ErrorMessage = StatusToErrorMessage(res);

            return StatusToErrorNumber(res);
        }

        byte[] buffer = new byte[(int)length];
        res = aaruf_read_bitstream_provenance(_context, head, track, subTrack, buffer, ref length);

        if(res != Status.Ok)
        {
            ErrorMessage = StatusToErrorMessage(res);

            return StatusToErrorNumber(res);
        }

        // The length counts the terminating NUL
        provenance = Encoding.UTF8.GetString(buffer, 0, Math.Max(0, (int)length - 1));

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber WriteBitstream(BitstreamInfo info, byte[] bits, uint[] indexOffsets, byte[] weakMask,
                                      BitstreamCellRun[] cellTimes, BitstreamSource[] sources, string provenance)
    {
        using Lock.Scope nativeGuard = _nativeLock.EnterScope();
        // libaaruformat refuses it when the image is not open for writing
        if(bits is null || (ulong)bits.Length * 8 < info.BitLength)
        {
            ErrorMessage = Localization.Bitstream_has_fewer_bytes_than_its_length_needs;

            return ErrorNumber.InvalidArgument;
        }

        if(weakMask is not null && (ulong)weakMask.Length * 8 < info.BitLength)
        {
            ErrorMessage = Localization.Bitstream_has_fewer_bytes_than_its_length_needs;

            return ErrorNumber.InvalidArgument;
        }

        Status res = aaruf_write_bitstream(_context,
                                           StructBytes(info),
                                           bits,
                                           indexOffsets,
                                           (nuint)(indexOffsets?.Length ?? 0),
                                           weakMask,
                                           StructBytes(cellTimes),
                                           (nuint)(cellTimes?.Length ?? 0),
                                           StructBytes(sources),
                                           (nuint)(sources?.Length ?? 0),
                                           provenance);

        if(res == Status.Ok) return ErrorNumber.NoError;

        ErrorMessage = StatusToErrorMessage(res);

        return StatusToErrorNumber(res);
    }

#endregion

    // AARU_EXPORT int32_t AARU_CALL aaruf_get_bitstreams(void *context, BitstreamInfo *buffer, size_t *count)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_get_bitstreams", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_get_bitstreams(IntPtr context, [Out] byte[] buffer, ref nuint count);

    // AARU_EXPORT int32_t AARU_CALL aaruf_read_bitstream(void *context, uint32_t head, uint16_t track, uint8_t subtrack,
    //                                                    BitstreamInfo *info, uint8_t *bits, size_t *bits_len,
    //                                                    uint32_t *index, size_t *index_count, uint8_t *weak,
    //                                                    size_t *weak_len)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_read_bitstream", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_read_bitstream(IntPtr      context, uint head, ushort track, byte subtrack,
                                                       [Out] byte[] info, [Out] byte[] bits, ref nuint bitsLength,
                                                       [Out] uint[] index, ref nuint indexCount, [Out] byte[] weak,
                                                       ref nuint weakLength);

    // AARU_EXPORT int32_t AARU_CALL aaruf_read_bitstream_cells(void *context, uint32_t head, uint16_t track,
    //                                                          uint8_t subtrack, BitstreamCellRun *runs, size_t *count)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_read_bitstream_cells", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_read_bitstream_cells(IntPtr context, uint head, ushort track, byte subtrack,
                                                             [Out] byte[] runs, ref nuint count);

    // AARU_EXPORT int32_t AARU_CALL aaruf_read_bitstream_sources(void *context, uint32_t head, uint16_t track,
    //                                                            uint8_t subtrack, BitstreamSource *sources,
    //                                                            size_t *count)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_read_bitstream_sources", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_read_bitstream_sources(IntPtr context, uint head, ushort track, byte subtrack,
                                                               [Out] byte[] sources, ref nuint count);

    // AARU_EXPORT int32_t AARU_CALL aaruf_read_bitstream_provenance(void *context, uint32_t head, uint16_t track,
    //                                                               uint8_t subtrack, char *provenance, size_t *length)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_read_bitstream_provenance", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_read_bitstream_provenance(IntPtr context, uint head, ushort track, byte subtrack,
                                                                  [Out] byte[] provenance, ref nuint length);

    // AARU_EXPORT int32_t AARU_CALL aaruf_write_bitstream(void *context, const BitstreamInfo *info, const uint8_t *bits,
    //                                                     const uint32_t *index, size_t index_count,
    //                                                     const uint8_t *weak, const BitstreamCellRun *runs,
    //                                                     size_t run_count, const BitstreamSource *sources,
    //                                                     size_t source_count, const char *provenance_json)
    [LibraryImport("libaaruformat",
                   EntryPoint = "aaruf_write_bitstream",
                   SetLastError = true,
                   StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_write_bitstream(IntPtr context, [In] byte[] info, [In] byte[] bits,
                                                        [In] uint[] index, nuint indexCount, [In] byte[] weak,
                                                        [In] byte[] runs, nuint runCount, [In] byte[] sources,
                                                        nuint sourceCount,
                                                        string provenanceJson);
}