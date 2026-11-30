// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Log.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Replays the log of Microsoft Hyper-V disk images in memory.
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
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using Aaru.CommonTypes.Enums;
using Aaru.Helpers;
using Aaru.Logging;

namespace Aaru.Images;

public sealed partial class Vhdx
{
    /// <summary>Parses the log entry at <paramref name="start" /> of the log, null when it is not valid</summary>
    /// <remarks>Same validation as QEMU's vhdx_validate_log_entry, including every descriptor and data sector</remarks>
    LogEntry? ReadLogEntry(byte[] log, long start)
    {
        // Entries may wrap around the end of the circular log
        byte[] Bytes(long offset, long length)
        {
            byte[] bytes = new byte[length];

            for(long i = 0; i < length; i++) bytes[i] = log[(start + offset + i) % log.Length];

            return bytes;
        }

        byte[] header = Bytes(0, LOG_ENTRY_HEADER_SIZE);

        uint  signature       = BinaryPrimitives.ReadUInt32LittleEndian(header);
        uint  checksum        = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(4));
        uint  entryLength     = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(8));
        uint  tail            = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(12));
        ulong sequence        = BinaryPrimitives.ReadUInt64LittleEndian(header.AsSpan(16));
        uint  descriptorCount = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(24));
        var   logGuid         = new Guid(header.AsSpan(32, 16));
        ulong flushedOffset   = BinaryPrimitives.ReadUInt64LittleEndian(header.AsSpan(48));
        ulong lastOffset      = BinaryPrimitives.ReadUInt64LittleEndian(header.AsSpan(56));

        if(signature   != LOG_ENTRY_SIG                         ||
           entryLength == 0                                     ||
           entryLength % LOG_SECTOR_SIZE != 0                   ||
           entryLength > log.Length                             ||
           sequence    == 0                                     ||
           logGuid     != _vHdr.LogGuid                         ||
           descriptorCount > entryLength / LOG_DESCRIPTOR_SIZE)
            return null;

        byte[] entry = Bytes(0, entryLength);

        if(Crc32C(entry, 4) != checksum) return null;

        // The first sector has the header and up to 126 descriptors, the following ones up to 128
        long descriptorSectors = (descriptorCount + 2 + 127) / 128;
        long dataSector        = descriptorSectors;
        var  writes            = new List<LogWrite>();

        for(int i = 0; i < descriptorCount; i++)
        {
            ReadOnlySpan<byte> descriptor = entry.AsSpan(LOG_ENTRY_HEADER_SIZE + i * LOG_DESCRIPTOR_SIZE,
                                                         LOG_DESCRIPTOR_SIZE);

            uint  descriptorSig = BinaryPrimitives.ReadUInt32LittleEndian(descriptor);
            ulong lengthOrBytes = BinaryPrimitives.ReadUInt64LittleEndian(descriptor[8..]);
            ulong fileOffset    = BinaryPrimitives.ReadUInt64LittleEndian(descriptor[16..]);
            ulong descriptorSeq = BinaryPrimitives.ReadUInt64LittleEndian(descriptor[24..]);

            if(descriptorSeq != sequence || fileOffset % LOG_SECTOR_SIZE != 0) return null;

            switch(descriptorSig)
            {
                case LOG_ZERO_SIG:
                    if(lengthOrBytes % LOG_SECTOR_SIZE != 0) return null;

                    writes.Add(new LogWrite((long)fileOffset, (long)lengthOrBytes, null));

                    break;
                case LOG_DESCRIPTOR_SIG:
                {
                    if((dataSector + 1) * LOG_SECTOR_SIZE > entryLength) return null;

                    ReadOnlySpan<byte> sector = entry.AsSpan((int)(dataSector * LOG_SECTOR_SIZE), LOG_SECTOR_SIZE);
                    dataSector++;

                    ulong sectorSeq = (ulong)BinaryPrimitives.ReadUInt32LittleEndian(sector[4..]) << 32 |
                                      BinaryPrimitives.ReadUInt32LittleEndian(sector[4092..]);

                    if(BinaryPrimitives.ReadUInt32LittleEndian(sector) != LOG_DATA_SIG || sectorSeq != sequence)
                        return null;

                    // The first 8 and last 4 bytes of the sector are in the descriptor
                    byte[] data = new byte[LOG_SECTOR_SIZE];
                    descriptor.Slice(8, 8).CopyTo(data);
                    sector.Slice(8, 4084).CopyTo(data.AsSpan(8));
                    descriptor.Slice(4, 4).CopyTo(data.AsSpan(4092));

                    writes.Add(new LogWrite((long)fileOffset, LOG_SECTOR_SIZE, data));

                    break;
                }
                default:
                    return null;
            }
        }

        return new LogEntry(entryLength, tail, sequence, (long)flushedOffset, (long)lastOffset, writes);
    }

    /// <summary>
    ///     Replays the log in memory when the current header says it is not empty, the same way QEMU replays it on
    ///     disk:
    ///     the valid sequence of entries with the highest sequence number is applied in order.
    /// </summary>
    ErrorNumber ReplayLog(Stream stream, out Stream replayed)
    {
        replayed = stream;

        // Same as QEMU, if either the log GUID or the log length is zero there is no log
        if(_vHdr.LogGuid == Guid.Empty || _vHdr.LogLength == 0) return ErrorNumber.NoError;

        if(_vHdr.LogVersion != 0                    ||
           _vHdr.LogOffset < 1048576                ||
           _vHdr.LogOffset % 1048576 != 0           ||
           _vHdr.LogLength % 1048576 != 0           ||
           (long)_vHdr.LogOffset + _vHdr.LogLength > stream.Length)
        {
            AaruLogging.Error(string.Format(Localization.VHDX_log_is_invalid_offset_0_length_1_version_2,
                                            _vHdr.LogOffset,
                                            _vHdr.LogLength,
                                            _vHdr.LogVersion));

            return ErrorNumber.InvalidArgument;
        }

        byte[] log = new byte[_vHdr.LogLength];
        stream.Seek((long)_vHdr.LogOffset, SeekOrigin.Begin);
        stream.EnsureRead(log, 0, log.Length);

        // A sequence is a run of valid entries, each with the sequence number following the previous one
        List<LogEntry> candidate = null;

        for(long start = 0; start < log.Length; start += LOG_SECTOR_SIZE)
        {
            List<LogEntry> sequence = [];
            long           position = start;
            long           consumed = 0;

            // Never more than the whole circular log
            while(consumed < log.Length)
            {
                LogEntry? entry = ReadLogEntry(log, position);

                if(entry is null || sequence.Count > 0 && entry.Value.Sequence != sequence[^1].Sequence + 1) break;

                sequence.Add(entry.Value);
                position =  (position + entry.Value.Length) % log.Length;
                consumed += entry.Value.Length;
            }

            if(sequence.Count == 0) continue;

            // Highest sequence number, and from all the sequences ending there, the one that starts first
            if(candidate is null                                    ||
               sequence[^1].Sequence > candidate[^1].Sequence       ||
               sequence[^1].Sequence == candidate[^1].Sequence && sequence.Count > candidate.Count)
                candidate = sequence;
        }

        // Same as QEMU, a log without valid entries has nothing to replay
        if(candidate is null)
        {
            AaruLogging.Debug(MODULE_NAME, Localization.VHDX_log_has_no_valid_entries_nothing_to_replay);

            return ErrorNumber.NoError;
        }

        var overlay = new ReplayedStream(stream);

        foreach(LogEntry entry in candidate)
        {
            // The file was truncated after the log was written
            if(entry.FlushedFileOffset > stream.Length)
            {
                AaruLogging.Error(Localization.VHDX_file_is_shorter_than_its_log_says_it_has_been_truncated);

                return ErrorNumber.InvalidArgument;
            }

            foreach(LogWrite write in entry.Writes)
            {
                if(write.Data is null)
                    overlay.WriteZeroes(write.Offset, write.Length);
                else
                    overlay.WriteSector(write.Offset, write.Data);
            }
        }

        overlay.Extend(candidate[^1].LastFileOffset);

        AaruLogging.Debug(MODULE_NAME,
                          Localization.Replayed_0_VHDX_log_entries_up_to_sequence_1,
                          candidate.Count,
                          candidate[^1].Sequence);

        replayed = overlay;

        return ErrorNumber.NoError;
    }

#region Nested type: LogEntry

    readonly record struct LogEntry(
        uint           Length,
        uint           Tail,
        ulong          Sequence,
        long           FlushedFileOffset,
        long           LastFileOffset,
        List<LogWrite> Writes);

#endregion

#region Nested type: LogWrite

    /// <summary>A data or, when <see cref="Data" /> is null, zero descriptor</summary>
    readonly record struct LogWrite(long Offset, long Length, byte[] Data);

#endregion
}