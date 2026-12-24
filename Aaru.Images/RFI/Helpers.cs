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
//     Contains helpers for bbc-fdc Raw Flux Images.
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
using System.IO;
using System.Text;
using Aaru.Helpers;

namespace Aaru.Images;

public sealed partial class Rfi
{
    /// <summary>
    ///     Parses a metadata object: a brace, comma separated <c>key:value</c> pairs whose keys and string values may
    ///     be quoted, and a closing brace. Neither keys nor values hold braces, commas or colons.
    /// </summary>
    /// <param name="buffer">Bytes holding the object</param>
    /// <param name="offset">Offset of the opening brace in <paramref name="buffer" /></param>
    /// <param name="count">Bytes available from <paramref name="offset" /></param>
    /// <param name="fields">Gets the values by key, unquoted</param>
    /// <param name="length">Gets the length of the object, braces included</param>
    /// <returns><c>true</c> if the bytes hold a well formed object</returns>
    static bool TryParseMetadata(byte[] buffer, int offset, int count, out Dictionary<string, string> fields,
                                 out int length)
    {
        fields = null;
        length = 0;

        if(count < 2 || buffer[offset] != '{') return false;

        int  limit  = Math.Min(count, MAX_METADATA_LENGTH);
        int  end    = -1;
        bool quoted = false;

        for(int i = 1; i < limit; i++)
        {
            byte b = buffer[offset + i];

            // The metadata is printable ASCII
            if(b is < 0x20 or > 0x7E) return false;

            if(b == '"') quoted = !quoted;

            if(quoted) continue;

            if(b == '{') return false;

            if(b != '}') continue;

            end = i;

            break;
        }

        if(end < 0) return false;

        string text = Encoding.ASCII.GetString(buffer, offset + 1, end - 1);

        fields = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach(string pair in text.Split(','))
        {
            int colon = pair.IndexOf(':');

            if(colon <= 0) return false;

            string key   = Unquote(pair[..colon].Trim());
            string value = Unquote(pair[(colon + 1)..].Trim());

            if(key is null || value is null || key.Length == 0) return false;

            fields[key] = value;
        }

        length = end + 1;

        return true;
    }

    /// <summary>Removes the quotes around a key or value</summary>
    /// <returns>The text without its quotes, null if it is badly quoted</returns>
    static string Unquote(string text)
    {
        int quotes = text.Split('"').Length - 1;

        if(quotes == 0) return text;

        if(quotes != 2 || text.Length < 2 || text[0] != '"' || text[^1] != '"') return null;

        return text[1..^1];
    }

    /// <summary>Gets a whole number from the metadata</summary>
    /// <returns><c>true</c> if the key is there and holds a number not below zero</returns>
    static bool TryGetNumber(Dictionary<string, string> fields, string key, out ulong value)
    {
        value = 0;

        return fields.TryGetValue(key, out string text) &&
               ulong.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value);
    }

    /// <summary>Gets the capture time from the file metadata, in local time as bbc-fdc writes it</summary>
    /// <returns>The time, null if the metadata does not hold a valid one</returns>
    static DateTime? GetCaptureTime(Dictionary<string, string> fields)
    {
        if(!fields.TryGetValue(KEY_DATE, out string date)) return null;

        string text   = date;
        string format = "d/M/yyyy";

        if(fields.TryGetValue(KEY_TIME, out string time))
        {
            text   += " " + time;
            format += " H:m:s";
        }

        return DateTime.TryParseExact(text,
                                      format,
                                      CultureInfo.InvariantCulture,
                                      DateTimeStyles.AssumeLocal,
                                      out DateTime result)
                   ? result
                   : null;
    }

    /// <summary>
    ///     Reads and parses a metadata object from the image
    /// </summary>
    /// <param name="stream">The image</param>
    /// <param name="position">Where the object starts</param>
    /// <param name="fields">Gets the values by key</param>
    /// <param name="length">Gets the length of the object, braces included</param>
    /// <returns><c>true</c> if a well formed object starts there</returns>
    static bool TryReadMetadata(Stream stream, long position, out Dictionary<string, string> fields, out int length)
    {
        fields = null;
        length = 0;

        if(position >= stream.Length) return false;

        byte[] buffer = new byte[(int)Math.Min(MAX_METADATA_LENGTH, stream.Length - position)];
        stream.Position = position;
        stream.EnsureRead(buffer, 0, buffer.Length);

        return TryParseMetadata(buffer, 0, buffer.Length, out fields, out length);
    }

    /// <summary>
    ///     Decodes the samples of a track. A sample is the level of the drive's read data line; a flux transition is
    ///     where it rises from low to high.
    /// </summary>
    /// <param name="data">The track's encoded samples</param>
    /// <param name="rle">
    ///     The samples are run-length encoded: each byte is the length of a run at one level, alternating, the first
    ///     low
    /// </param>
    /// <param name="flux">
    ///     Gets the samples between consecutive transitions, the first from the start of the capture; null to only
    ///     count the samples
    /// </param>
    /// <returns>Length of the capture, in samples</returns>
    static ulong DecodeSamples(byte[] data, bool rle, List<uint> flux)
    {
        ulong position = 0;
        ulong previous = 0;

        // Level of the last sample, -1 before the first one: a capture starting high starts with no transition
        int last = -1;

        if(rle)
        {
            int level = 0;

            foreach(byte run in data)
            {
                if(run > 0)
                {
                    if(level == 1 && last == 0)
                    {
                        flux?.Add((uint)(position - previous));
                        previous = position;
                    }

                    last     =  level;
                    position += run;
                }

                level ^= 1;
            }

            return position;
        }

        if(flux is null) return (ulong)data.Length * 8;

        foreach(byte b in data)
        {
            for(int bit = 7; bit >= 0; bit--)
            {
                int level = (b >> bit) & 1;

                if(level == 1 && last == 0)
                {
                    flux.Add((uint)(position - previous));
                    previous = position;
                }

                last = level;
                position++;
            }
        }

        return position;
    }

    /// <summary>
    ///     The index pulses of a capture. bbc-fdc starts sampling at an index pulse and does not sample the index line,
    ///     so the next ones are placed a revolution apart at the rotation speed the track says, while they fall within
    ///     the capture.
    /// </summary>
    /// <param name="samples">Length of the capture, in samples</param>
    /// <param name="rate">Sample rate, in samples per second</param>
    /// <param name="rpm">Rotation speed, in revolutions per minute</param>
    /// <returns>Times of the index pulses, in samples from the start of the capture</returns>
    static ulong[] IndexPositions(ulong samples, ulong rate, double rpm)
    {
        List<ulong> positions = [0];

        double period = rate * 60.0 / rpm;

        if(period < 1 || double.IsNaN(period) || double.IsInfinity(period)) return positions.ToArray();

        for(int revolution = 1;; revolution++)
        {
            double position = revolution * period;

            if(position > samples + period * REVOLUTION_TOLERANCE) break;

            positions.Add(Math.Min((ulong)Math.Round(position), samples));
        }

        return positions.ToArray();
    }
}