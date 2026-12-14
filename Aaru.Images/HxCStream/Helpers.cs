// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Helpers.cs
// Author(s)      : Rebecca Wallander <sakcheen+github@gmail.com>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Contains helpers for HxC Stream flux images.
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
// Copyright © 2011-2026 Rebecca Wallander
// ****************************************************************************/

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Aaru.Checksums;
using Aaru.CommonTypes.Structs;

namespace Aaru.Images;

[SuppressMessage("ReSharper", "UnusedType.Global")]
public sealed partial class HxCStream
{
    /// <summary>
    ///     Decodes the variable-length flux values of a flux packet, each the sample clocks since the transition
    ///     before: below 0x80 one byte; 0x80-0xBF two bytes (6 + 8 bits); 0xC0-0xDF three bytes (5 + 16 bits);
    ///     0xE0-0xEF four bytes (4 + 24 bits). As HxC's software, a value of 0 counts but is not a transition.
    /// </summary>
    /// <param name="unpackedData">The unpacked data of the packet</param>
    /// <param name="numberOfPulses">Values the packet holds</param>
    /// <returns>The intervals between transitions, in sample clocks</returns>
    static List<uint> DecodeVariableLengthPulses(byte[] unpackedData, uint numberOfPulses)
    {
        List<uint> pulses = new((int)Math.Min(numberOfPulses, (uint)unpackedData.Length));
        int        k      = 0;
        uint       l      = 0;

        while(l < numberOfPulses && k < unpackedData.Length)
        {
            byte c = unpackedData[k++];

            if((c & 0x80) == 0)
            {
                if(c != 0) pulses.Add(c);
            }
            else if((c & 0xC0) == 0x80)
            {
                if(k >= unpackedData.Length) break;

                pulses.Add((uint)(c & 0x3F) << 8 | unpackedData[k++]);
            }
            else if((c & 0xE0) == 0xC0)
            {
                if(k + 1 >= unpackedData.Length) break;

                pulses.Add((uint)(c & 0x1F) << 16 | (uint)unpackedData[k] << 8 | unpackedData[k + 1]);
                k += 2;
            }
            else if((c & 0xF0) == 0xE0)
            {
                if(k + 2 >= unpackedData.Length) break;

                pulses.Add((uint)(c & 0x0F) << 24 | (uint)unpackedData[k] << 16 | (uint)unpackedData[k + 1] << 8 |
                           unpackedData[k + 2]);

                k += 3;
            }

            // HxC's software counts the bytes it does not know (0xF0-0xFF) as values too
            l++;
        }

        return pulses;
    }

    /// <summary>Encodes a flux value as Pauline does: in as few bytes as it fits, at most 28 bits</summary>
    /// <param name="value">Sample clocks since the transition before</param>
    /// <param name="output">Where to add it</param>
    static void EncodePulse(uint value, List<byte> output)
    {
        if(value < 0x80)
            output.Add((byte)value);
        else if(value < 0x4000)
        {
            output.Add((byte)(0x80 | value >> 8));
            output.Add((byte)value);
        }
        else if(value < 0x200000)
        {
            output.Add((byte)(0xC0 | value >> 16));
            output.Add((byte)(value >> 8));
            output.Add((byte)value);
        }
        else
        {
            value = Math.Min(value, MAX_FLUX_VALUE);

            output.Add((byte)(0xE0 | value >> 24));
            output.Add((byte)(value >> 16));
            output.Add((byte)(value >> 8));
            output.Add((byte)value);
        }
    }

    /// <summary>
    ///     Decodes a raw 16-bit IO stream value into a readable IoStreamState structure.
    ///     This provides named properties for known signals (index, write protect) and
    ///     all 16 IO channels, while preserving the raw value for future extensions.
    /// </summary>
    /// <param name="rawValue">The raw 16-bit IO stream value</param>
    /// <returns>Decoded IO stream state with named properties</returns>
    public static IoStreamState DecodeIoStreamValue(ushort rawValue) => IoStreamState.FromRawValue(rawValue);

    /// <summary>
    ///     Parses the text of a metadata packet: a key and its value per line, separated by the first space. Values in
    ///     quotes lose them. A key given more than once (as <c>io_channel</c>, once per channel) keeps its values, one
    ///     per line.
    /// </summary>
    /// <param name="metadata">The text</param>
    /// <returns>Values by key</returns>
    static Dictionary<string, string> ParseMetadataText(string metadata)
    {
        Dictionary<string, string> fields = [];

        if(string.IsNullOrEmpty(metadata)) return fields;

        foreach(string line in metadata.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            string trimmed    = line.Trim();
            int    spaceIndex = trimmed.IndexOf(' ');

            if(spaceIndex <= 0) continue;

            string key   = trimmed[..spaceIndex].Trim();
            string value = trimmed[(spaceIndex + 1)..].Trim();

            if(value.Length >= 2 && value[0] == '"' && value[^1] == '"') value = value[1..^1];

            fields[key] = fields.TryGetValue(key, out string before) ? before + "\n" + value : value;
        }

        return fields;
    }

    /// <summary>Gives the image information what the metadata of a set says</summary>
    /// <param name="fields">The metadata, by key</param>
    /// <param name="imageInfo">The image information to fill</param>
    static void ApplyMetadata(Dictionary<string, string> fields, ref ImageInfo imageInfo)
    {
        if(fields.TryGetValue("format_version", out string formatVersion)) imageInfo.Version = formatVersion;

        // Pauline writes its own version, then the date of the release ("v1.3.2.1 9 September 2021"); other software
        // names itself
        if(fields.TryGetValue("software_version", out string softwareVersion))
        {
            int versionEnd = softwareVersion.IndexOf(' ', StringComparison.Ordinal);

            imageInfo.ApplicationVersion = versionEnd > 0 ? softwareVersion[..versionEnd] : softwareVersion;
        }

        imageInfo.Application = fields.TryGetValue("software_name", out string softwareName) ? softwareName : "Pauline";

        if(fields.TryGetValue("dump_name", out string dumpName) && dumpName.Length > 0) imageInfo.MediaTitle = dumpName;

        List<string> comments = [];

        if(fields.TryGetValue("dump_comment", out string comment) && comment.Length > 0) comments.Add(comment);

        if(fields.TryGetValue("dump_comment2", out string comment2) && comment2.Length > 0) comments.Add(comment2);

        if(comments.Count > 0) imageInfo.Comments = string.Join("\n", comments);

        if(fields.TryGetValue("operator", out string creator) && creator.Length > 0) imageInfo.Creator = creator;

        // The drive's number, then its description in quotes: 1 "5.25-inch Floppy drive"
        if(fields.TryGetValue("floppy_drive", out string drive))
        {
            int quoteStart = drive.IndexOf('"');
            int quoteEnd   = drive.LastIndexOf('"');

            if(quoteStart >= 0 && quoteEnd > quoteStart + 1)
                imageInfo.DriveModel = drive[(quoteStart + 1)..quoteEnd];
        }

        if(fields.TryGetValue("drive_reference", out string reference) && reference.Length > 0)
            imageInfo.DriveSerialNumber = reference;
    }

    /// <summary>The CRC32 of a chunk as Pauline computes it: the IEEE polynomial, from 0, its result inverted</summary>
    /// <param name="data">Buffer holding the chunk</param>
    /// <param name="offset">Where the chunk starts</param>
    /// <param name="length">Bytes of the chunk before its CRC</param>
    static uint ChunkCrc32(byte[] data, int offset, int length)
    {
        byte[] chunkData = new byte[length];
        Array.Copy(data, offset, chunkData, 0, length);

        Crc32Context crc32Context = new(0xEDB88320, 0x00000000);
        crc32Context.Update(chunkData, (uint)chunkData.Length);
        byte[] crc32Bytes = crc32Context.Final();

        // Final() gives it big-endian
        Array.Reverse(crc32Bytes);

        return BitConverter.ToUInt32(crc32Bytes, 0) ^ 0xFFFFFFFF;
    }
}