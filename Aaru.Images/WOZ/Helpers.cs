// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Helpers.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disc image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Contains helpers for Applesauce WOZ and MOOF bitstream images.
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
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using Aaru.Checksums;
using Aaru.CommonTypes.AaruMetadata;
using Aaru.CommonTypes.Enums;
using Aaru.Helpers;

namespace Aaru.Images;

public abstract partial class ApplesauceBitstreamImage
{
    /// <summary>Metadata languages of the specification, and their ISO 639-3 codes</summary>
    static readonly (string name, string code)[] _languages =
    [
        ("English", "eng"), ("Spanish", "spa"), ("French", "fra"), ("German", "deu"), ("Chinese", "zho"),
        ("Japanese", "jpn"), ("Italian", "ita"), ("Dutch", "nld"), ("Portuguese", "por"), ("Danish", "dan"),
        ("Finnish", "fin"), ("Norwegian", "nor"), ("Swedish", "swe"), ("Russian", "rus"), ("Polish", "pol"),
        ("Turkish", "tur"), ("Arabic", "ara"), ("Thai", "tha"), ("Czech", "ces"), ("Hungarian", "hun"),
        ("Catalan", "cat"), ("Croatian", "hrv"), ("Greek", "ell"), ("Hebrew", "heb"), ("Romanian", "ron"),
        ("Slovak", "slk"), ("Ukrainian", "ukr"), ("Indonesian", "ind"), ("Malay", "msa"), ("Vietnamese", "vie")
    ];

    /// <summary>The CRC32 the header holds, of everything after it</summary>
    static uint Crc(byte[] file, int start, int length)
    {
        Crc32Context context = new();
        context.Update(file.AsSpan(start, length).ToArray());

        return BigEndianBitConverter.ToUInt32(context.Final(), 0);
    }

    /// <summary>The head, track and sub-track a track map entry stands for</summary>
    /// <param name="position">Index of the entry</param>
    /// <param name="quarterTracks">Whether the map is by quarter track (5.25") or by track and side (3.5")</param>
    static (uint head, ushort track, byte subTrack) FromPosition(int position, bool quarterTracks)
    {
        return quarterTracks
                   ? (0u, (ushort)(position / 4), (byte)(position % 4))
                   : ((uint)(position % 2), (ushort)(position / 2), (byte)0);
    }

    /// <summary>The track map entry of a head, track and sub-track</summary>
    static int ToPosition(uint head, ushort track, byte subTrack, bool quarterTracks)
    {
        return quarterTracks ? track * 4 + subTrack : track * 2 + (int)head;
    }

    /// <summary>
    ///     Splits the map entries of one track into the places it is read at: runs of neighbouring quarter tracks on
    ///     5.25" disks, each entry on 3.5" ones; and picks where each is listed: its whole track, else its half track,
    ///     else the middle of the run
    /// </summary>
    static List<(int home, int[] positions)> Places(List<int> positions, bool quarterTracks)
    {
        List<(int home, int[] positions)> places = [];

        if(!quarterTracks)
        {
            places.AddRange(positions.Select(static p => (p, new[] { p })));

            return places;
        }

        List<int> run = [];

        foreach(int position in positions.Order())
        {
            if(run.Count > 0 && position != run[^1] + 1)
            {
                places.Add((Home(run), run.ToArray()));
                run.Clear();
            }

            run.Add(position);
        }

        if(run.Count > 0) places.Add((Home(run), run.ToArray()));

        return places;
    }

    /// <summary>The quarter track a run of them is listed at</summary>
    static int Home(List<int> run)
    {
        int whole = run.FindIndex(static p => p % 4 == 0);

        if(whole >= 0) return run[whole];

        int half = run.FindIndex(static p => p % 4 == 2);

        return half >= 0 ? run[half] : run[run.Count / 2];
    }

    /// <summary>
    ///     Which Apple II encoding a 5.25" track holds, by the prologues of its address fields read through a nibble
    ///     sequencer: D5 AA 96 for 16 sectors, D5 AA B5 for 13
    /// </summary>
    static FloppyEncoding DetectApple2Encoding(byte[] bits, uint bitLength)
    {
        if(bitLength == 0) return FloppyEncoding.Unknown;

        int  sixAndTwo   = 0;
        int  fiveAndThree = 0;
        int  shift       = 0;
        byte previous1   = 0;
        byte previous2   = 0;

        // Twice around the track, so a prologue across its end is read
        for(ulong cell = 0; cell < 2UL * bitLength; cell++)
        {
            uint at = (uint)(cell % bitLength);
            shift = shift << 1 | bits[at >> 3] >> 7 - (int)(at & 7) & 1;

            if((shift & 0x80) == 0) continue;

            byte nibble = (byte)shift;
            shift = 0;

            if(previous2 == 0xD5 && previous1 == 0xAA)
            {
                if(nibble == 0x96)
                    sixAndTwo++;
                else if(nibble == 0xB5) fiveAndThree++;
            }

            previous2 = previous1;
            previous1 = nibble;
        }

        if(sixAndTwo == 0 && fiveAndThree == 0) return FloppyEncoding.Unknown;

        return sixAndTwo >= fiveAndThree ? FloppyEncoding.AppleGcr62 : FloppyEncoding.AppleGcr53;
    }

    /// <summary>Cells rotated to start at a cell</summary>
    static byte[] Rotate(byte[] bits, uint bitLength, uint first)
    {
        byte[] rotated = new byte[(bitLength + 7) / 8];

        for(uint i = 0; i < bitLength; i++)
        {
            uint from = (first + i) % bitLength;

            if((bits[from >> 3] & 0x80 >> (int)(from & 7)) != 0) rotated[i >> 3] |= (byte)(0x80 >> (int)(i & 7));
        }

        return rotated;
    }

    /// <summary>The keys and values of a META chunk</summary>
    static Dictionary<string, string> ParseMeta(byte[] file, int start, int length)
    {
        Dictionary<string, string> meta = [];

        foreach(string line in Encoding.UTF8.GetString(file, start, length).Split('\n'))
        {
            int tab = line.IndexOf('\t');

            if(tab <= 0) continue;

            meta.TryAdd(line[..tab], line[(tab + 1)..].TrimEnd('\r'));
        }

        return meta;
    }

    /// <summary>Takes what the metadata says into the image information and Aaru's metadata</summary>
    void ApplyMeta(Dictionary<string, string> meta)
    {
        if(meta.TryGetValue("title", out string title) && title != "") _imageInfo.MediaTitle = title;

        if(meta.TryGetValue("notes", out string notes) && notes != "") _imageInfo.Comments = notes;

        if(meta.TryGetValue("contributor", out string contributor) && contributor != "")
            _imageInfo.Creator = contributor;

        if(meta.TryGetValue("image_date", out string date) &&
           DateTime.TryParse(date, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out DateTime when))
            _imageInfo.CreationTime = when;

        // "Disk 1, Side A" in WOZ, "Disk 1" in MOOF
        if((meta.TryGetValue("side", out string side) || meta.TryGetValue("disk_number", out side)) &&
           side.StartsWith("Disk ", StringComparison.Ordinal))
        {
            string number = new(side[5..].TakeWhile(char.IsDigit).ToArray());

            if(uint.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out uint sequence))
                _imageInfo.MediaSequence = (int)sequence;
        }

        Metadata metadata = new();
        bool     any      = false;

        if(title is not null && title != "")
        {
            metadata.Name = meta.TryGetValue("subtitle", out string subtitle) && subtitle != ""
                                ? title + ": " + subtitle
                                : title;

            any = true;
        }

        if(meta.TryGetValue("version", out string version) && version != "")
        {
            metadata.Version = version;
            any              = true;
        }

        if(meta.TryGetValue("developer", out string developers) && developers != "")
        {
            metadata.Developers = developers.Split('|').Where(static d => d != "").ToList();
            any                 = true;
        }

        if(meta.TryGetValue("publisher", out string publishers) && publishers != "")
        {
            metadata.Publishers = publishers.Split('|').Where(static p => p != "").ToList();
            any                 = true;
        }

        if(meta.TryGetValue("language", out string languages) && languages != "")
        {
            List<Language> found = [];

            foreach(string name in languages.Split('|'))
            {
                string code = _languages.FirstOrDefault(l => l.name == name).code;

                if(code is not null && Enum.TryParse(code, out Language language)) found.Add(language);
            }

            if(found.Count > 0)
            {
                metadata.Languages = found;
                any                = true;
            }
        }

        if(meta.TryGetValue("requires_machine", out string machines) && machines != "")
        {
            metadata.Systems = machines.Split('|').Where(static m => m != "").ToList();
            any              = true;
        }

        _metadata = any ? metadata : null;
    }

    /// <summary>The META chunk's text from the image information and Aaru's metadata given, or null for none</summary>
    string BuildMeta()
    {
        List<(string key, string value)> rows = [];

        string title = _metadata?.Name ?? _imageInfo.MediaTitle;

        if(!string.IsNullOrEmpty(title)) rows.Add(("title", Clean(title)));

        if(!string.IsNullOrEmpty(_metadata?.Version)) rows.Add(("version", Clean(_metadata.Version)));

        if(_metadata?.Developers?.Count > 0)
            rows.Add(("developer", string.Join('|', _metadata.Developers.Select(Clean))));

        if(_metadata?.Publishers?.Count > 0)
            rows.Add(("publisher", string.Join('|', _metadata.Publishers.Select(Clean))));

        if(_metadata?.Languages?.Count > 0)
        {
            List<string> names = _metadata.Languages
                                          .Select(l => _languages.FirstOrDefault(n => n.code == l.ToString()).name)
                                          .Where(static n => n is not null)
                                          .ToList();

            if(names.Count > 0) rows.Add(("language", string.Join('|', names)));
        }

        if(!string.IsNullOrEmpty(_imageInfo.Comments)) rows.Add(("notes", Clean(_imageInfo.Comments)));

        if(!string.IsNullOrEmpty(_imageInfo.Creator)) rows.Add(("contributor", Clean(_imageInfo.Creator)));

        // WOZ's side needs the side of the disk too, which is not known
        if(_imageInfo.MediaSequence > 0 && Family == ApplesauceFamily.Moof)
        {
            rows.Add(("disk_number",
                      string.Format(CultureInfo.InvariantCulture, "Disk {0}", _imageInfo.MediaSequence)));
        }

        if(rows.Count == 0) return null;

        StringBuilder text = new();

        foreach((string key, string value) in rows) text.Append(key).Append('\t').Append(value).Append('\n');

        return text.ToString();
    }

    /// <summary>A metadata value, or one of a list, without the characters the format reserves</summary>
    static string Clean(string value)
    {
        return value.Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' ').Replace('|', '/');
    }

    /// <summary>How a bitstream or the image it is in was described by it, for writing it back as it was</summary>
    /// <param name="positions">Track map entries the track was mapped to at the place it is listed</param>
    /// <param name="trackIndex">Its entry in TRKS</param>
    /// <param name="writ">Its WTRK entry of the WRIT chunk, or null</param>
    /// <param name="woz1Splice">Version 1 splice nibble in the low byte and its cells above, or -1 for none</param>
    string MakeProvenance(int[] positions, int trackIndex, byte[] writ, int woz1Splice)
    {
        using MemoryStream   buffer = new();
        using Utf8JsonWriter json   = new(buffer);

        json.WriteStartObject();
        json.WriteString("format", Family == ApplesauceFamily.Woz ? "WOZ" : "MOOF");
        json.WriteString("version", _imageInfo.Version);
        json.WriteNumber("diskType", _info.DiskType);
        json.WriteBoolean("writeProtected", _info.WriteProtected);
        json.WriteBoolean("synchronized", _info.Synchronized);
        json.WriteBoolean("cleaned", _info.Cleaned);
        json.WriteString("creator", _info.Creator);
        json.WriteNumber("bootSectorFormat", _info.BootSectorFormat);
        json.WriteNumber("optimalBitTiming", _info.OptimalBitTiming);
        json.WriteNumber("compatibleHardware", _info.CompatibleHardware);
        json.WriteNumber("requiredRam", _info.RequiredRam);
        json.WriteNumber("trackIndex", trackIndex);
        json.WriteStartArray("positions");

        foreach(int position in positions) json.WriteNumberValue(position);

        json.WriteEndArray();

        if(woz1Splice >= 0)
        {
            json.WriteNumber("spliceNibble", woz1Splice & 0xFF);
            json.WriteNumber("spliceBits", woz1Splice >> 8);
        }

        if(writ is not null) json.WriteString("writ", Convert.ToHexString(writ));

        json.WriteEndObject();
        json.Flush();

        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    /// <summary>What a provenance string of this format says, or null when it is not from this format</summary>
    JsonDocument ParseProvenance(string provenance)
    {
        if(string.IsNullOrEmpty(provenance)) return null;

        try
        {
            JsonDocument document = JsonDocument.Parse(provenance);

            if(document.RootElement.ValueKind == JsonValueKind.Object                          &&
               document.RootElement.TryGetProperty("format", out JsonElement format)           &&
               format.ValueKind == JsonValueKind.String                                        &&
               format.GetString() == (Family == ApplesauceFamily.Woz ? "WOZ" : "MOOF"))
                return document;

            document.Dispose();
        }
        catch(JsonException) {}

        return null;
    }

    /// <summary>A number a provenance holds, or a default</summary>
    static int Number(JsonDocument provenance, string name, int @default)
    {
        return provenance?.RootElement.TryGetProperty(name, out JsonElement value) == true &&
               value.TryGetInt32(out int number)
                   ? number
                   : @default;
    }

    /// <summary>A truth value a provenance holds, or a default</summary>
    static bool Boolean(JsonDocument provenance, string name, bool @default)
    {
        return provenance?.RootElement.TryGetProperty(name, out JsonElement value) == true &&
               value.ValueKind is JsonValueKind.True or JsonValueKind.False
                   ? value.GetBoolean()
                   : @default;
    }
}