// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Helpers.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Contains helpers for SuperCardPro flux images.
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
using System.Text;
using Aaru.CommonTypes;
using Aaru.Helpers;

namespace Aaru.Images;

public sealed partial class SuperCardPro
{
    static string ReadPStringUtf8(Stream stream, uint position)
    {
        if(position == 0) return null;

        stream.Position = position;
        var lenB = new byte[2];
        stream.EnsureRead(lenB, 0, 2);
        var len = BitConverter.ToUInt16(lenB, 0);

        if(len == 0 || len + stream.Position >= stream.Length) return null;

        var str = new byte[len];
        stream.EnsureRead(str, 0, len);

        return Encoding.UTF8.GetString(str);
    }

    /// <summary>Gets the SCP disk type for a media type</summary>
    /// <remarks>
    ///     Per SCP spec: programs rely on the disk type, media types without their own are written as the generic
    ///     ("other") type of the same size and density
    /// </remarks>
    static ScpDiskType MediaTypeToScpDiskType(MediaType mediaType)
    {
        switch(mediaType)
        {
            case MediaType.CBM_1540:
            case MediaType.CBM_1540_Ext:
                return ScpDiskType.Commodore64;
            case MediaType.CBM_AMIGA_35_DD:
                return ScpDiskType.CommodoreAmiga;
            case MediaType.CBM_AMIGA_35_HD:
                return ScpDiskType.CommodoreAmigaHD;
            case MediaType.ATARI_525_SD:
                return ScpDiskType.AtariFMSS;
            case MediaType.ATARI_35_SS_DD:
            case MediaType.ATARI_35_SS_DD_11:
                return ScpDiskType.AtariSTSS;
            case MediaType.ATARI_35_DS_DD:
            case MediaType.ATARI_35_DS_DD_11:
                return ScpDiskType.AtariSTDS;
            case MediaType.Apple32SS:
            case MediaType.Apple32DS:
            case MediaType.Apple33SS:
            case MediaType.Apple33DS:
                return ScpDiskType.AppleII;
            case MediaType.AppleSonySS:
                return ScpDiskType.Apple400K;
            case MediaType.AppleSonyDS:
                return ScpDiskType.Apple800K;
            case MediaType.DOS_525_SS_DD_8:
            case MediaType.DOS_525_SS_DD_9:
            case MediaType.DOS_525_DS_DD_8:
            case MediaType.DOS_525_DS_DD_9:
                return ScpDiskType.PC360K;
            case MediaType.DOS_35_SS_DD_8:
            case MediaType.DOS_35_SS_DD_9:
            case MediaType.DOS_35_DS_DD_8:
            case MediaType.DOS_35_DS_DD_9:
                return ScpDiskType.PC720K;
            case MediaType.DOS_525_HD:
                return ScpDiskType.PC12M;
            case MediaType.DOS_35_HD:
            case MediaType.DMF:
            case MediaType.DMF_82:
                return ScpDiskType.PC144M;
            default:
                return ScpDiskType.Generic720K;
        }
    }

    /// <summary>
    ///     Per SCP spec: single sided 40 track disk types (Commodore GCR, Apple II) double the track numbers, an entry
    ///     for each full track and half-track
    /// </summary>
    /// <param name="type">Disk type</param>
    /// <returns><c>true</c> if odd entries of a single sided image are half-tracks</returns>
    static bool IsHalfTrackType(ScpDiskType type) =>
        type is ScpDiskType.Commodore64 or ScpDiskType.AppleII or ScpDiskType.AppleIIPro;

    /// <summary>Gets the head, track and sub-track a track data header entry of the image being read holds</summary>
    /// <param name="entry">Track data header entry</param>
    /// <param name="legacySingleSided">The only side's tracks are numbered 0,1,2... instead of skipping entries</param>
    /// <returns>Head, track and sub-track (<see cref="HALF_TRACK_SUB_TRACK" /> for a half-track)</returns>
    (uint head, ushort track, byte subTrack) ScpTrackToHeadTrackSub(byte entry, bool legacySingleSided)
    {
        uint side = Header.heads == 2 ? 1u : 0;

        if(Header.heads != 0 && IsHalfTrackType(Header.type))
            return (side, (ushort)(entry / 2), (byte)(entry % 2 * HALF_TRACK_SUB_TRACK));

        if(legacySingleSided) return (side, entry, 0);

        return Header.heads == 0
                   ? ((uint)(entry % 2), (ushort)(entry / 2), (byte)0)
                   : (side, (ushort)(entry / 2), (byte)0);
    }

    /// <summary>Gets a version stored as (Version&lt;&lt;4|Revision), <c>null</c> if it is 0 (not given)</summary>
    static string NibbleVersion(byte version) => version == 0 ? null : $"{version >> 4}.{version & 0xF}";

    static byte[] UInt32ToFluxRepresentation(uint ticks)
    {
        uint over = ticks / 255;

        if(over == 0) return [(byte)ticks];

        var expanded = new byte[over + 1];

        Array.Fill(expanded, (byte)255, 0, (int)over);
        expanded[^1] = (byte)(ticks % 255);

        return expanded;
    }

    static byte[] UInt16ToFluxRepresentation(ushort ticks) => UInt32ToFluxRepresentation(ticks);

    static uint CalculateChecksum(Stream stream)
    {
        var  wholeFile = new byte[stream.Length];
        uint sum       = 0;

        stream.Position = 0;
        stream.EnsureRead(wholeFile, 0, wholeFile.Length);

        for(int i = HEADER_OFFSET; i < wholeFile.Length; i++) sum += wholeFile[i];

        return sum;
    }

    /// <summary>
    ///     Reads flux data with overflow handling.
    ///     When a bit cell time is 0x0000, it indicates no flux transition for at least 65536*25ns.
    ///     Multiple consecutive 0x0000 entries accumulate (each adds 65536*25ns).
    /// </summary>
    /// <summary>Reads a big-endian 16-bit flux cell, false at end of stream</summary>
    static bool TryReadFluxCell(BinaryReader reader, out ushort value)
    {
        value = 0;
        byte[] cell = reader.ReadBytes(2);

        if(cell.Length < 2) return false;

        value = BigEndianBitConverter.ToUInt16(cell, 0);

        return true;
    }

    static void ReadFluxDataWithOverflow(BinaryReader reader, ulong trackLength, List<byte> output)
    {
        for(ulong j = 0; j < trackLength; j++)
        {
            if(!TryReadFluxCell(reader, out ushort rawValue)) return;

            // Per SCP spec: 0x0000 indicates overflow (no flux transition for >= 65536*25ns)
            // When this occurs, the next bit cell time will be added to 65536 (or more if multiple 0x0000)
            // e.g., 0x0000, 0x0000, 0x7FFF = 65536 + 65536 + 32767 = 163839
            if(rawValue == 0)
            {
                // Count consecutive 0x0000 entries to accumulate overflow
                ulong overflowCount = 1;

                // Look ahead to find next non-zero value or end of track
                while(j + overflowCount < trackLength)
                {
                    long savedPosition = reader.BaseStream.Position;

                    if(!TryReadFluxCell(reader, out ushort nextValue)) return;

                    if(nextValue == 0)
                        overflowCount++;
                    else
                    {
                        // Found non-zero value - restore position so we can read it again
                        reader.BaseStream.Position = savedPosition;

                        // Per SCP spec: Next non-zero value is added to accumulated overflow
                        // overflowCount * 65536 + nextValue = total bit cell time
                        if(!TryReadFluxCell(reader, out nextValue)) return;

                        uint overflowTotal = (uint)(overflowCount * 65536) + nextValue;
                        output.AddRange(UInt32ToFluxRepresentation(overflowTotal));

                        // We've consumed overflowCount overflow entries (0x0000) plus 1 next value entry
                        // Total entries consumed: overflowCount + 1
                        // j will be incremented by loop, so advance by (overflowCount + 1 - 1) = overflowCount
                        j += overflowCount;

                        goto continueLoop;
                    }
                }

                // End of track reached while in overflow - output just the overflow
                // This shouldn't normally happen in valid SCP files, but handle it gracefully
                uint overflowTotalOnly = (uint)(overflowCount * 65536);
                output.AddRange(UInt32ToFluxRepresentation(overflowTotalOnly));

                // We've consumed overflowCount entries, j will increment, so advance by overflowCount - 1
                j += overflowCount - 1;

                if(j + 1 >= trackLength) break;

            continueLoop:

                continue;
            }

            output.AddRange(UInt16ToFluxRepresentation(rawValue));
        }
    }

    /// <summary>
    ///     Reads ASCII timestamp string between track data and footer.
    ///     Timestamp format varies by locale (e.g., "1/05/2014 5:15:21 PM").
    ///     Valid ASCII range is 0x30-0x5F. Returns null if no valid timestamp found.
    /// </summary>
    static string ReadTimestamp(Stream stream, long afterTrackDataPosition)
    {
        // Per SCP spec: Timestamp appears after track data, before footer
        // Check if we're at a valid position to read timestamp
        if(stream.Position < afterTrackDataPosition) stream.Position = afterTrackDataPosition;

        // Per SCP spec: Timestamp is ASCII, valid range 0x30-0x5F
        // Check if first byte is valid ASCII
        long savedPosition = stream.Position;

        if(stream.Position >= stream.Length) return null;

        int firstByte = stream.ReadByte();

        if(firstByte < 0) return null;

        // Timestamps start with a digit (day or month), anything else is the start of the footer or its strings
        if(firstByte is < 0x30 or > 0x39)
        {
            stream.Position = savedPosition;

            return null;
        }

        stream.Position = savedPosition;

        // Read until we hit invalid ASCII or null terminator or reasonable length limit
        var timestampBytes = new List<byte>();
        int maxLength      = 256; // Reasonable max timestamp length

        for(int i = 0; i < maxLength; i++)
        {
            if(stream.Position >= stream.Length) break;

            int b = stream.ReadByte();

            if(b < 0) break; // EOF

            if(b == 0) break; // Null terminator

            // Per SCP spec: ASCII characters - allow printable range
            if(b is < 0x20 or > 0x7E) // Outside printable ASCII
            {
                stream.Position--; // Unread this byte

                break;
            }

            timestampBytes.Add((byte)b);
        }

        if(timestampBytes.Count == 0) return null;

        return Encoding.ASCII.GetString(timestampBytes.ToArray()).Trim();
    }
}