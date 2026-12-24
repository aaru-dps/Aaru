using System;
using System.Threading;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Aaru.CommonTypes;
using Aaru.CommonTypes.AaruMetadata;
using Aaru.CommonTypes.Structs;
using Aaru.Logging;

namespace Aaru.Images;

public sealed partial class AaruFormat
{
    // AARU_EXPORT int32_t AARU_CALL aaruf_get_image_info(const void *context, ImageInfo *image_info)
    [DllImport("libaaruformat",
               EntryPoint = "aaruf_get_image_info",
               SetLastError = true,
               CallingConvention = CallingConvention.StdCall)]
#pragma warning disable SYSLIB1054
    private static extern Status aaruf_get_image_info(IntPtr context, ref AaruFormatImageInfo imageInfo);
#pragma warning restore SYSLIB1054

    // AARU_EXPORT int32_t AARU_CALL aaruf_get_media_sequence(const void *context, int32_t *sequence, int32_t *last_sequence)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_get_media_sequence", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_get_media_sequence(IntPtr context, out int sequence, out int lastSequence);

    // AARU_EXPORT int32_t AARU_CALL aaruf_get_creator(const void *context, uint8_t *buffer, int32_t *length)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_get_creator", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_get_creator(IntPtr context, byte[] buffer, ref int length);

    // AARU_EXPORT int32_t AARU_CALL aaruf_get_comments(const void *context, uint8_t *buffer, int32_t *length)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_get_comments", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_get_comments(IntPtr context, byte[] buffer, ref int length);

    // AARU_EXPORT int32_t AARU_CALL aaruf_get_media_title(const void *context, uint8_t *buffer, int32_t *length)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_get_media_title", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_get_media_title(IntPtr context, byte[] buffer, ref int length);

    // AARU_EXPORT int32_t AARU_CALL aaruf_get_media_manufacturer(const void *context, uint8_t *buffer, int32_t *length)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_get_media_manufacturer", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_get_media_manufacturer(IntPtr context, byte[] buffer, ref int length);

    // AARU_EXPORT int32_t AARU_CALL aaruf_get_media_model(const void *context, uint8_t *buffer, int32_t *length)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_get_media_model", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_get_media_model(IntPtr context, byte[] buffer, ref int length);

    // AARU_EXPORT int32_t AARU_CALL aaruf_get_media_serial_number(const void *context, uint8_t *buffer, int32_t *length)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_get_media_serial_number", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_get_media_serial_number(IntPtr context, byte[] buffer, ref int length);

    // AARU_EXPORT int32_t AARU_CALL aaruf_get_media_barcode(const void *context, uint8_t *buffer, int32_t *length)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_get_media_barcode", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_get_media_barcode(IntPtr context, byte[] buffer, ref int length);

    // AARU_EXPORT int32_t AARU_CALL aaruf_get_media_part_number(const void *context, uint8_t *buffer, int32_t *length)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_get_media_part_number", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_get_media_part_number(IntPtr context, byte[] buffer, ref int length);

    // AARU_EXPORT int32_t AARU_CALL aaruf_get_drive_manufacturer(const void *context, uint8_t *buffer, int32_t *length)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_get_drive_manufacturer", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_get_drive_manufacturer(IntPtr context, byte[] buffer, ref int length);

    // AARU_EXPORT int32_t AARU_CALL aaruf_get_drive_model(const void *context, uint8_t *buffer, int32_t *length)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_get_drive_model", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_get_drive_model(IntPtr context, byte[] buffer, ref int length);

    // AARU_EXPORT int32_t AARU_CALL aaruf_get_drive_serial_number(const void *context, uint8_t *buffer, int32_t *length)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_get_drive_serial_number", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_get_drive_serial_number(IntPtr context, byte[] buffer, ref int length);

    // AARU_EXPORT int32_t AARU_CALL aaruf_get_drive_firmware_revision(const void *context, uint8_t *buffer, int32_t *length)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_get_drive_firmware_revision", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_get_drive_firmware_revision(IntPtr context, byte[] buffer, ref int length);

    // AARU_EXPORT int32_t AARU_CALL aaruf_get_geometry(const void *context, uint32_t *cylinders, uint32_t *heads,
    // uint32_t *sectors_per_track)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_get_geometry", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_get_geometry(IntPtr   context, out uint cylinders, out uint heads,
                                                     out uint sectorsPerTrack);

    // AARU_EXPORT int32_t AARU_CALL aaruf_set_aaru_json_metadata(void *context, uint8_t *data, size_t length)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_set_aaru_json_metadata", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_set_aaru_json_metadata(IntPtr context, [In] byte[] data, nuint length);

    // AARU_EXPORT int32_t AARU_CALL aaruf_set_geometry(void *context, const uint32_t cylinders, const uint32_t heads,
    // const uint32_t sectors_per_track)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_set_geometry", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_set_geometry(IntPtr context, uint cylinders, uint heads, uint sectorsPerTrack);

    // AARU_EXPORT int32_t AARU_CALL aaruf_set_media_sequence(void *context, const int32_t sequence,
    // const int32_t last_sequence)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_set_media_sequence", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_set_media_sequence(IntPtr context, int sequence, int lastSequence);

    // AARU_EXPORT int32_t AARU_CALL aaruf_set_media_type(void *context, const uint32_t media_type)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_set_media_type", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_set_media_type(IntPtr context, uint mediaType);

    // AARU_EXPORT int32_t AARU_CALL aaruf_set_user_sectors(void *context, uint64_t sectors)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_set_user_sectors", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_set_user_sectors(IntPtr context, ulong sectors);

    // AARU_EXPORT int32_t AARU_CALL aaruf_set_overflow_sectors(void *context, uint32_t sectors)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_set_overflow_sectors", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_set_overflow_sectors(IntPtr context, uint sectors);

    // AARU_EXPORT int32_t AARU_CALL aaruf_set_sector_size(void *context, uint32_t sector_size)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_set_sector_size", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_set_sector_size(IntPtr context, uint sectorSize);

    // AARU_EXPORT int32_t AARU_CALL aaruf_set_creator(void *context, const uint8_t *data, const int32_t length)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_set_creator", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_set_creator(IntPtr context, [In] byte[] data, int length);

    // AARU_EXPORT int32_t AARU_CALL aaruf_set_comments(void *context, const uint8_t *data, const int32_t length)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_set_comments", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_set_comments(IntPtr context, [In] byte[] data, int length);

    // AARU_EXPORT int32_t AARU_CALL aaruf_set_media_title(void *context, const uint8_t *data, const int32_t length)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_set_media_title", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_set_media_title(IntPtr context, [In] byte[] data, int length);

    // AARU_EXPORT int32_t AARU_CALL aaruf_set_media_manufacturer(void *context, const uint8_t *data, const int32_t length)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_set_media_manufacturer", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_set_media_manufacturer(IntPtr context, [In] byte[] data, int length);

    // AARU_EXPORT int32_t AARU_CALL aaruf_set_media_model(void *context, const uint8_t *data, const int32_t length)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_set_media_model", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_set_media_model(IntPtr context, [In] byte[] data, int length);

    // AARU_EXPORT int32_t AARU_CALL aaruf_set_media_serial_number(void *context, const uint8_t *data, const int32_t length)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_set_media_serial_number", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_set_media_serial_number(IntPtr context, [In] byte[] data, int length);

    // AARU_EXPORT int32_t AARU_CALL aaruf_set_media_barcode(void *context, const uint8_t *data, const int32_t length)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_set_media_barcode", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_set_media_barcode(IntPtr context, [In] byte[] data, int length);

    // AARU_EXPORT int32_t AARU_CALL aaruf_set_media_part_number(void *context, const uint8_t *data, const int32_t length)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_set_media_part_number", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_set_media_part_number(IntPtr context, [In] byte[] data, int length);

    // AARU_EXPORT int32_t AARU_CALL aaruf_set_drive_manufacturer(void *context, const uint8_t *data, const int32_t length)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_set_drive_manufacturer", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_set_drive_manufacturer(IntPtr context, [In] byte[] data, int length);

    // AARU_EXPORT int32_t AARU_CALL aaruf_set_drive_model(void *context, const uint8_t *data, const int32_t length)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_set_drive_model", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_set_drive_model(IntPtr context, [In] byte[] data, int length);

    // AARU_EXPORT int32_t AARU_CALL aaruf_set_drive_serial_number(void *context, const uint8_t *data, const int32_t length)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_set_drive_serial_number", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_set_drive_serial_number(IntPtr context, [In] byte[] data, int length);

    // AARU_EXPORT int32_t AARU_CALL aaruf_set_drive_firmware_revision(void *context, const uint8_t *data,
    // const int32_t length)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_set_drive_firmware_revision", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_set_drive_firmware_revision(IntPtr context, [In] byte[] data, int length);

    // AARU_EXPORT int32_t AARU_CALL aaruf_get_aaru_json_metadata(const void *context, uint8_t *buffer, size_t *length)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_get_aaru_json_metadata", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_get_aaru_json_metadata(IntPtr context, byte[] buffer, ref nuint length);

    // AARU_EXPORT int32_t AARU_CALL aaruf_clear_media_sequence(void *context)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_clear_media_sequence", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_clear_media_sequence(IntPtr context);

    // AARU_EXPORT int32_t AARU_CALL aaruf_clear_creator(void *context)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_clear_creator", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_clear_creator(IntPtr context);

    // AARU_EXPORT int32_t AARU_CALL aaruf_clear_comments(void *context)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_clear_comments", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_clear_comments(IntPtr context);

    // AARU_EXPORT int32_t AARU_CALL aaruf_clear_media_title(void *context)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_clear_media_title", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_clear_media_title(IntPtr context);

    // AARU_EXPORT int32_t AARU_CALL aaruf_clear_media_manufacturer(void *context)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_clear_media_manufacturer", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_clear_media_manufacturer(IntPtr context);

    // AARU_EXPORT int32_t AARU_CALL aaruf_clear_media_model(void *context)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_clear_media_model", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_clear_media_model(IntPtr context);

    // AARU_EXPORT int32_t AARU_CALL aaruf_clear_media_serial_number(void *context)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_clear_media_serial_number", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_clear_media_serial_number(IntPtr context);

    // AARU_EXPORT int32_t AARU_CALL aaruf_clear_media_barcode(void *context)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_clear_media_barcode", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_clear_media_barcode(IntPtr context);

    // AARU_EXPORT int32_t AARU_CALL aaruf_clear_media_part_number(void *context)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_clear_media_part_number", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_clear_media_part_number(IntPtr context);

    // AARU_EXPORT int32_t AARU_CALL aaruf_clear_drive_manufacturer(void *context)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_clear_drive_manufacturer", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_clear_drive_manufacturer(IntPtr context);

    // AARU_EXPORT int32_t AARU_CALL aaruf_clear_drive_model(void *context)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_clear_drive_model", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_clear_drive_model(IntPtr context);

    // AARU_EXPORT int32_t AARU_CALL aaruf_clear_drive_serial_number(void *context)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_clear_drive_serial_number", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_clear_drive_serial_number(IntPtr context);

    // AARU_EXPORT int32_t AARU_CALL aaruf_clear_drive_firmware_revision(void *context)
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_clear_drive_firmware_revision", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_clear_drive_firmware_revision(IntPtr context);

    // AARU_EXPORT int32_t AARU_CALL aaruf_get_readable_sector_tags(const void *context, uint8_t *buffer, size_t *length);
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_get_readable_sector_tags", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_get_readable_sector_tags(IntPtr context, byte[] buffer, ref nuint length);

    // AARU_EXPORT int32_t AARU_CALL aaruf_get_readable_media_tags(const void *context, uint8_t *buffer, size_t *length);
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_get_readable_media_tags", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_get_readable_media_tags(IntPtr context, byte[] buffer, ref nuint length);

    // AARU_EXPORT int32_t AARU_CALL aaruf_get_negative_sectors(const void *context, uint32_t *sectors);
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_get_negative_sectors", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_get_negative_sectors(IntPtr context, ref uint sectors);

    // AARU_EXPORT int32_t AARU_CALL aaruf_get_overflow_sectors(const void *context, uint32_t *sectors);
    [LibraryImport("libaaruformat", EntryPoint = "aaruf_get_overflow_sectors", SetLastError = true)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private static partial Status aaruf_get_overflow_sectors(IntPtr context, ref uint sectors);

#region IWritableOpticalImage Members

    /// <inheritdoc />
    public bool SetMetadata(Metadata metadata)
    {
        using Lock.Scope nativeGuard = _nativeLock.EnterScope();
        var jsonMs = new MemoryStream();

        JsonSerializer.Serialize(jsonMs,
                                 new MetadataJson
                                 {
                                     AaruMetadata = metadata
                                 },
                                 typeof(MetadataJson),
                                 MetadataJsonContext.Default);

        byte[] buffer = jsonMs.ToArray();

        return aaruf_set_aaru_json_metadata(_context, buffer, (nuint)buffer.Length) == Status.Ok;
    }

    /// <summary>
    ///     Changes the media type of the image being written, given when it was created: some media are only known
    ///     after they are dumped, as a floppy disk dumped as flux is by the sectors decoded from it
    /// </summary>
    /// <param name="mediaType">Media type</param>
    /// <returns><c>true</c> if it was changed</returns>
    public bool SetMediaType(MediaType mediaType)
    {
        using Lock.Scope nativeGuard = _nativeLock.EnterScope();
        Status res = aaruf_set_media_type(_context, (uint)mediaType);

        if(res != Status.Ok)
        {
            ErrorMessage = StatusToErrorMessage(res);

            return false;
        }

        _imageInfo.MediaType = mediaType;

        return true;
    }

    /// <summary>
    ///     Changes the number of user sectors of the image being written, given when it was created: a floppy disk dumped
    ///     as flux is created with none, and its sectors are known once its tracks are decoded. Once sectors are written
    ///     the same number is accepted, a bigger one only while the overflow area holds nothing, and a smaller one never.
    /// </summary>
    /// <param name="userSectors">Number of user sectors</param>
    /// <returns><c>true</c> if it was changed, or already was that</returns>
    public bool SetUserSectors(ulong userSectors)
    {
        using Lock.Scope nativeGuard = _nativeLock.EnterScope();
        Status res = aaruf_set_user_sectors(_context, userSectors);

        if(res != Status.Ok)
        {
            ErrorMessage = StatusToErrorMessage(res);

            return false;
        }

        _imageInfo.Sectors = userSectors;

        return true;
    }

    /// <summary>
    ///     Changes the number of overflow sectors of the image being written, given when it was created. Once sectors
    ///     are written the same number or a bigger one is accepted, a smaller one never.
    /// </summary>
    /// <param name="overflowSectors">Number of overflow sectors</param>
    /// <returns><c>true</c> if it was changed, or already was that</returns>
    public bool SetOverflowSectors(uint overflowSectors)
    {
        using Lock.Scope nativeGuard = _nativeLock.EnterScope();
        Status res = aaruf_set_overflow_sectors(_context, overflowSectors);

        if(res != Status.Ok)
        {
            ErrorMessage = StatusToErrorMessage(res);

            return false;
        }

        _imageInfo.OverflowSectors = overflowSectors;

        return true;
    }

    /// <summary>
    ///     Changes the sector size of the image being written, given when it was created; once sectors are written it
    ///     can not change
    /// </summary>
    /// <param name="sectorSize">Size of the sectors, in bytes</param>
    /// <returns><c>true</c> if it was changed, or already was that</returns>
    public bool SetSectorSize(uint sectorSize)
    {
        using Lock.Scope nativeGuard = _nativeLock.EnterScope();
        Status res = aaruf_set_sector_size(_context, sectorSize);

        if(res != Status.Ok)
        {
            ErrorMessage = StatusToErrorMessage(res);

            return false;
        }

        _imageInfo.SectorSize = sectorSize;

        return true;
    }

    /// <inheritdoc />
    public bool SetGeometry(uint cylinders, uint heads, uint sectorsPerTrack)
    {
        using Lock.Scope nativeGuard = _nativeLock.EnterScope();
        _imageInfo.Cylinders       = cylinders;
        _imageInfo.Heads           = heads;
        _imageInfo.SectorsPerTrack = sectorsPerTrack;

        return aaruf_set_geometry(_context, cylinders, heads, sectorsPerTrack) == Status.Ok;
    }

    /// <inheritdoc />
    public bool SetImageInfo(ImageInfo imageInfo)
    {
        using Lock.Scope nativeGuard = _nativeLock.EnterScope();
        _imageInfo.MediaSequence         = imageInfo.MediaSequence;
        _imageInfo.LastMediaSequence     = imageInfo.LastMediaSequence;
        _imageInfo.Creator               = imageInfo.Creator;
        _imageInfo.Comments              = imageInfo.Comments;
        _imageInfo.MediaTitle            = imageInfo.MediaTitle;
        _imageInfo.MediaManufacturer     = imageInfo.MediaManufacturer;
        _imageInfo.MediaModel            = imageInfo.MediaModel;
        _imageInfo.MediaSerialNumber     = imageInfo.MediaSerialNumber;
        _imageInfo.MediaBarcode          = imageInfo.MediaBarcode;
        _imageInfo.MediaPartNumber       = imageInfo.MediaPartNumber;
        _imageInfo.DriveManufacturer     = imageInfo.DriveManufacturer;
        _imageInfo.DriveModel            = imageInfo.DriveModel;
        _imageInfo.DriveSerialNumber     = imageInfo.DriveSerialNumber;
        _imageInfo.DriveFirmwareRevision = imageInfo.DriveFirmwareRevision;

        if(_imageInfo.MediaSequence != 0 && _imageInfo.LastMediaSequence != 0)
            aaruf_set_media_sequence(_context, _imageInfo.MediaSequence, _imageInfo.LastMediaSequence);
        else
            aaruf_clear_media_sequence(_context);

        if(!string.IsNullOrEmpty(_imageInfo.Creator))
        {
            byte[] buffer = Encoding.Unicode.GetBytes(_imageInfo.Creator);
            aaruf_set_creator(_context, buffer, buffer.Length);
        }
        else
            aaruf_clear_creator(_context);

        if(!string.IsNullOrEmpty(_imageInfo.Comments))
        {
            byte[] buffer = Encoding.Unicode.GetBytes(_imageInfo.Comments);
            aaruf_set_comments(_context, buffer, buffer.Length);
        }
        else
            aaruf_clear_comments(_context);

        if(!string.IsNullOrEmpty(_imageInfo.MediaTitle))
        {
            byte[] buffer = Encoding.Unicode.GetBytes(_imageInfo.MediaTitle);
            aaruf_set_media_title(_context, buffer, buffer.Length);
        }
        else
            aaruf_clear_media_title(_context);

        if(!string.IsNullOrEmpty(_imageInfo.MediaManufacturer))
        {
            byte[] buffer = Encoding.Unicode.GetBytes(_imageInfo.MediaManufacturer);
            aaruf_set_media_manufacturer(_context, buffer, buffer.Length);
        }
        else
            aaruf_clear_media_manufacturer(_context);

        if(!string.IsNullOrEmpty(_imageInfo.MediaModel))
        {
            byte[] buffer = Encoding.Unicode.GetBytes(_imageInfo.MediaModel);
            aaruf_set_media_model(_context, buffer, buffer.Length);
        }
        else
            aaruf_clear_media_model(_context);

        if(!string.IsNullOrEmpty(_imageInfo.MediaSerialNumber))
        {
            byte[] buffer = Encoding.Unicode.GetBytes(_imageInfo.MediaSerialNumber);
            aaruf_set_media_serial_number(_context, buffer, buffer.Length);
        }
        else
            aaruf_clear_media_serial_number(_context);

        if(!string.IsNullOrEmpty(_imageInfo.MediaBarcode))
        {
            byte[] buffer = Encoding.Unicode.GetBytes(_imageInfo.MediaBarcode);
            aaruf_set_media_barcode(_context, buffer, buffer.Length);
        }
        else
            aaruf_clear_media_barcode(_context);

        if(!string.IsNullOrEmpty(_imageInfo.MediaPartNumber))
        {
            byte[] buffer = Encoding.Unicode.GetBytes(_imageInfo.MediaPartNumber);
            aaruf_set_media_part_number(_context, buffer, buffer.Length);
        }
        else
            aaruf_clear_media_part_number(_context);

        if(!string.IsNullOrEmpty(_imageInfo.DriveManufacturer))
        {
            byte[] buffer = Encoding.Unicode.GetBytes(_imageInfo.DriveManufacturer);
            aaruf_set_drive_manufacturer(_context, buffer, buffer.Length);
        }
        else
            aaruf_clear_drive_manufacturer(_context);

        if(!string.IsNullOrEmpty(_imageInfo.DriveModel))
        {
            byte[] buffer = Encoding.Unicode.GetBytes(_imageInfo.DriveModel);
            aaruf_set_drive_model(_context, buffer, buffer.Length);
        }
        else
            aaruf_clear_drive_model(_context);

        if(!string.IsNullOrEmpty(_imageInfo.DriveSerialNumber))
        {
            byte[] buffer = Encoding.Unicode.GetBytes(_imageInfo.DriveSerialNumber);
            aaruf_set_drive_serial_number(_context, buffer, buffer.Length);
        }
        else
            aaruf_clear_drive_serial_number(_context);

        if(!string.IsNullOrEmpty(_imageInfo.DriveFirmwareRevision))
        {
            byte[] buffer = Encoding.Unicode.GetBytes(_imageInfo.DriveFirmwareRevision);
            aaruf_set_drive_firmware_revision(_context, buffer, buffer.Length);
        }
        else
            aaruf_clear_drive_firmware_revision(_context);

        return true;
    }

    /// <inheritdoc />
    public Metadata AaruMetadata
    {
        get
        {
            using Lock.Scope nativeGuard = _nativeLock.EnterScope();
            nuint  length = 0;
            Status res    = aaruf_get_aaru_json_metadata(_context, null, ref length);

            if(res != Status.Ok && res != Status.BufferTooSmall)
            {
                ErrorMessage = StatusToErrorMessage(res);

                return null;
            }

            var jsonBytes = new byte[length];
            res = aaruf_get_aaru_json_metadata(_context, jsonBytes, ref length);

            if(res != Status.Ok)
            {
                ErrorMessage = StatusToErrorMessage(res);

                return null;
            }

            try
            {
                Metadata metadata =
                    (JsonSerializer.Deserialize(jsonBytes, typeof(MetadataJson), MetadataJsonContext.Default) as
                         MetadataJson)?.AaruMetadata;

                return metadata;
            }
            catch(JsonException ex)
            {
                AaruLogging.Debug(MODULE_NAME, Localization.Exception_0_processing_Aaru_Metadata_block, ex.Message);

                AaruLogging.Exception(ex, Localization.Exception_0_processing_Aaru_Metadata_block, ex.Message);

                return null;
            }
        }
    }

#endregion
}