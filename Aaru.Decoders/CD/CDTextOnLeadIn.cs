// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : CDTextOnLeadIn.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Device structures decoders.
//
// --[ Description ] ----------------------------------------------------------
//
//     Decodes CD-TEXT on Lead-In.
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
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Text;
using Aaru.Checksums;
using Aaru.Helpers;
using Aaru.Logging;
using Spectre.Console;

namespace Aaru.Decoders.CD;

// Information from the following standards:
// ANSI X3.304-1997
// T10/1048-D revision 9.0
// T10/1048-D revision 10a
// T10/1228-D revision 7.0c
// T10/1228-D revision 11a
// T10/1363-D revision 10g
// T10/1545-D revision 1d
// T10/1545-D revision 5
// T10/1545-D revision 5a
// T10/1675-D revision 2c
// T10/1675-D revision 4
// T10/1836-D revision 2g
// IEC 61866:1997 (CD-Text)
// EBU Tech 3258 (language codes)
[SuppressMessage("ReSharper", "InconsistentNaming")]
[SuppressMessage("ReSharper", "MemberCanBeInternal")]
[SuppressMessage("ReSharper", "MemberCanBePrivate.Global")]
[SuppressMessage("ReSharper", "NotAccessedField.Global")]
[SuppressMessage("ReSharper", "UnusedMember.Global")]
[SuppressMessage("ReSharper", "UnusedType.Global")]
public static class CDTextOnLeadIn
{
#region CharacterCode enum

    /// <summary>Character code used by the text of a CD-Text block</summary>
    public enum CharacterCode : byte
    {
        /// <summary>ISO 8859-1 (Latin-1)</summary>
        Iso8859_1 = 0x00,
        /// <summary>ISO 646 (ASCII)</summary>
        Iso646    = 0x01,
        /// <summary>MS-JIS (Shift-JIS), double byte</summary>
        MsJis     = 0x80,
        /// <summary>Korean (KS C 5601), double byte</summary>
        Korean    = 0x81,
        /// <summary>Mandarin Chinese (GB 2312), double byte</summary>
        Mandarin  = 0x82
    }

#endregion

#region Genre enum

    /// <summary>Genre codes stored in CD-Text</summary>
    public enum Genre : ushort
    {
        /// <summary>No genre</summary>
        NotUsed               = 0,
        /// <summary>Genre not defined</summary>
        NotDefined            = 1,
        /// <summary>Adult contemporary</summary>
        AdultContemporary     = 2,
        /// <summary>Alternative rock</summary>
        AlternativeRock       = 3,
        /// <summary>Children's music</summary>
        ChildrensMusic        = 4,
        /// <summary>Classical</summary>
        Classical             = 5,
        /// <summary>Contemporary christian</summary>
        ContemporaryChristian = 6,
        /// <summary>Country</summary>
        Country               = 7,
        /// <summary>Dance</summary>
        Dance                 = 8,
        /// <summary>Easy listening</summary>
        EasyListening         = 9,
        /// <summary>Erotic</summary>
        Erotic                = 10,
        /// <summary>Folk</summary>
        Folk                  = 11,
        /// <summary>Gospel</summary>
        Gospel                = 12,
        /// <summary>Hip hop</summary>
        HipHop                = 13,
        /// <summary>Jazz</summary>
        Jazz                  = 14,
        /// <summary>Latin</summary>
        Latin                 = 15,
        /// <summary>Musical</summary>
        Musical               = 16,
        /// <summary>New age</summary>
        NewAge                = 17,
        /// <summary>Opera</summary>
        Opera                 = 18,
        /// <summary>Operetta</summary>
        Operetta              = 19,
        /// <summary>Pop music</summary>
        Pop                   = 20,
        /// <summary>Rap</summary>
        Rap                   = 21,
        /// <summary>Reggae</summary>
        Reggae                = 22,
        /// <summary>Rock music</summary>
        Rock                  = 23,
        /// <summary>Rhythm and blues</summary>
        RhythmAndBlues        = 24,
        /// <summary>Sound effects</summary>
        SoundEffects          = 25,
        /// <summary>Spoken word</summary>
        SpokenWord            = 26,
        /// <summary>World music</summary>
        WorldMusic            = 27
    }

#endregion

#region PackTypeIndicator enum

    public enum PackTypeIndicator : byte
    {
        /// <summary>Title of the track (or album if track == 0)</summary>
        Title                      = 0x80,
        /// <summary>Performer</summary>
        Performer                  = 0x81,
        /// <summary>Songwriter</summary>
        Songwriter                 = 0x82,
        /// <summary>Composer</summary>
        Composer                   = 0x83,
        /// <summary>Arranger</summary>
        Arranger                   = 0x84,
        /// <summary>Message from the content provider or artist</summary>
        Message                    = 0x85,
        /// <summary>Disc identification information</summary>
        DiscIdentification         = 0x86,
        /// <summary>Genre identification</summary>
        GenreIdentification        = 0x87,
        /// <summary>Table of content information</summary>
        TOCInformation             = 0x88,
        /// <summary>Second table of content information</summary>
        SecondTOCInformation       = 0x89,
        /// <summary>Reserved</summary>
        Reserved1                  = 0x8A,
        /// <summary>Reserved</summary>
        Reserved2                  = 0x8B,
        /// <summary>Reserved</summary>
        Reserved3                  = 0x8C,
        /// <summary>Reserved for content provider only</summary>
        ReservedForContentProvider = 0x8D,
        /// <summary>UPC of album or ISRC of track</summary>
        UPCorISRC                  = 0x8E,
        /// <summary>Size information of the block</summary>
        BlockSizeInformation       = 0x8F
    }

#endregion

    const string MODULE_NAME = "CD-TEXT decoder";
    const int    HEADER_SIZE = 4;
    const int    PACK_SIZE   = 18;
    const int    TEXT_SIZE   = 12;
    const int    MAX_TRACK   = 99;
    const int    SIZE_INFO   = 36;
    const byte   TAB         = 0x09;

    /// <summary>ISO 639 code for each EBU Tech 3258 language code, <c>null</c> if unassigned</summary>
    static readonly string[] _languages =
    [
        null, "sq", "br", "ca", "hr", "cy", "cs", "da", "de", "en", "es", "eo", "et", "eu", "fo", "fr", "fy", "ga",
        "gd", "gl", "is", "it", "se", "la", "lv", "lb", "lt", "hu", "mt", "nl", "no", "oc", "pl", "pt", "ro", "rm",
        "sr", "sk", "sl", "fi", "sv", "tr", "nl-BE", "wa", null, null, null, null, null, null, null, null, null,
        null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, "zu", "vi",
        "uz", "ur", "uk", "th", "te", "tt", "ta", "tg", "sw", "srn", "so", "si", "sn", "sh", "rue", "ru", "qu",
        "ps", "pa", "fa", "pap", "or", "ne", "nd", "mr", "ro-MD", "ms", "mg", "mk", "lo", "ko", "km", "kk", "kn",
        "ja", "id", "hi", "he", "ha", "gn", "gu", "el", "ka", "ff", "prs", "cv", "zh", "my", "bg", "bn", "be", "bm",
        "az", "as", "hy", "ar", "am"
    ];

    /// <summary>Decodes the CD-Text packs, as returned by READ TOC/PMA/ATIP or as stored in an image</summary>
    /// <param name="CDTextResponse">CD-Text, with or without the 4 bytes header returned by the drive</param>
    /// <returns>Decoded CD-Text packs, <c>null</c> if there are none or the data is not CD-Text</returns>
    public static CDText? Decode(byte[] CDTextResponse)
    {
        if(CDTextResponse is not { Length: >= PACK_SIZE }) return null;

        int    offset;
        int    packs;
        ushort dataLength = BigEndianBitConverter.ToUInt16(CDTextResponse, 0);

        // Images store the packs without the header the drive returns, and packs always start with a byte >= 0x80,
        // what would be an impossibly long header
        if(dataLength                           > 2                      &&
           (dataLength - 2) % PACK_SIZE         == 0                     &&
           dataLength + 2                       <= CDTextResponse.Length &&
           (CDTextResponse[HEADER_SIZE] & 0x80) == 0x80)
        {
            offset = HEADER_SIZE;
            packs  = (dataLength - 2) / PACK_SIZE;

            if(dataLength + 2 != CDTextResponse.Length)
            {
                AaruLogging.Debug(MODULE_NAME,
                                  Localization.Expected_CD_TEXT_size_0_bytes_is_not_received_size_1_bytes,
                                  dataLength + 2,
                                  CDTextResponse.Length);
            }
        }
        else if(CDTextResponse.Length % PACK_SIZE == 0 && (CDTextResponse[0] & 0x80) == 0x80)
        {
            offset     = 0;
            packs      = CDTextResponse.Length / PACK_SIZE;
            dataLength = (ushort)Math.Min(packs * PACK_SIZE + 2, ushort.MaxValue);
        }
        else
        {
            AaruLogging.Debug(MODULE_NAME,
                              Localization.Expected_CD_TEXT_size_0_bytes_is_not_received_size_1_bytes,
                              dataLength + 2,
                              CDTextResponse.Length);

            return null;
        }

        var decoded = new CDText
        {
            DataLength = dataLength,
            Reserved1  = offset > 0 ? CDTextResponse[2] : (byte)0,
            Reserved2  = offset > 0 ? CDTextResponse[3] : (byte)0,
            DataPacks  = new CDTextPack[packs]
        };

        for(int i = 0; i < packs; i++)
        {
            int position = offset + i * PACK_SIZE;

            decoded.DataPacks[i].HeaderID1         = CDTextResponse[position];
            decoded.DataPacks[i].HeaderID2         = CDTextResponse[position + 1];
            decoded.DataPacks[i].HeaderID3         = CDTextResponse[position + 2];
            decoded.DataPacks[i].DBCC              = (CDTextResponse[position + 3] & 0x80) == 0x80;
            decoded.DataPacks[i].BlockNumber       = (byte)((CDTextResponse[position + 3] & 0x70) >> 4);
            decoded.DataPacks[i].CharacterPosition = (byte)(CDTextResponse[position + 3] & 0x0F);
            decoded.DataPacks[i].TextDataField     = new byte[TEXT_SIZE];
            Array.Copy(CDTextResponse, position + 4, decoded.DataPacks[i].TextDataField, 0, TEXT_SIZE);
            decoded.DataPacks[i].CRC = BigEndianBitConverter.ToUInt16(CDTextResponse, position + 16);
        }

        return decoded;
    }

    /// <summary>Checks the CRC of a CD-Text pack</summary>
    /// <param name="pack">CD-Text pack</param>
    /// <returns><c>true</c> if the CRC is correct, or if the drive did not return it</returns>
    public static bool IsCrcCorrect(CDTextPack pack)
    {
        // Some drives do not return the CRC at all
        if(pack.CRC == 0) return true;

        var buffer = new byte[16];
        buffer[0] = pack.HeaderID1;
        buffer[1] = pack.HeaderID2;
        buffer[2] = pack.HeaderID3;

        buffer[3] = (byte)((pack.DBCC ? 0x80 : 0x00) | (pack.BlockNumber & 0x07) << 4 | pack.CharacterPosition & 0x0F);

        Array.Copy(pack.TextDataField, 0, buffer, 4, Math.Min(pack.TextDataField?.Length ?? 0, TEXT_SIZE));

        return CRC16CcittContext.Calculate(buffer) == pack.CRC;
    }

    /// <summary>Parses CD-Text into the album and track information it contains</summary>
    /// <param name="CDTextResponse">CD-Text, with or without the 4 bytes header returned by the drive</param>
    /// <returns>Parsed CD-Text, <c>null</c> if there is none</returns>
    public static CdTextInfo? Parse(byte[] CDTextResponse) => Parse(Decode(CDTextResponse));

    /// <summary>Parses decoded CD-Text packs into the album and track information they contain</summary>
    /// <param name="CDTextResponse">Decoded CD-Text packs</param>
    /// <returns>Parsed CD-Text, <c>null</c> if there is none</returns>
    public static CdTextInfo? Parse(CDText? CDTextResponse)
    {
        if(CDTextResponse?.DataPacks is not { Length: > 0 } packs) return null;

        int crcErrors = 0;

        // Packs may be repeated, keep one of each, preferring those with a correct CRC
        Dictionary<(byte block, byte sequence), CDTextPack> unique = new();

        foreach(CDTextPack pack in packs)
        {
            if((pack.HeaderID1 & 0x80) != 0x80 || pack.TextDataField is not { Length: TEXT_SIZE }) continue;

            bool correct = IsCrcCorrect(pack);

            if(!correct) crcErrors++;

            (byte BlockNumber, byte HeaderID3) key = (pack.BlockNumber, pack.HeaderID3);

            if(!unique.TryGetValue(key, out CDTextPack existing) || correct && !IsCrcCorrect(existing))
                unique[key] = pack;
        }

        if(unique.Count == 0) return null;

        List<CdTextBlock> blocks = [];

        foreach(IGrouping<byte, CDTextPack> blockPacks in unique.Values.GroupBy(static p => p.BlockNumber)
                                                                .OrderBy(static g => g.Key))
        {
            List<CDTextPack> sorted = blockPacks.OrderBy(static p => p.HeaderID3).ToList();

            blocks.Add(ParseBlock(blockPacks.Key, sorted));
        }

        return new CdTextInfo
        {
            Blocks    = blocks.ToArray(),
            CrcErrors = crcErrors
        };
    }

    static CdTextBlock ParseBlock(byte number, List<CDTextPack> packs)
    {
        var block = new CdTextBlock
        {
            Number  = number,
            Packs   = packs.Count,
            Entries = new CdTextEntry[MAX_TRACK + 1]
        };

        byte[] sizeInformation = Concatenate(packs, PackTypeIndicator.BlockSizeInformation);

        if(sizeInformation.Length >= SIZE_INFO)
        {
            block.HasSizeInformation = true;
            block.CharacterCode      = sizeInformation[0];
            block.FirstTrack         = sizeInformation[1];
            block.LastTrack          = sizeInformation[2];
            block.Copyright          = sizeInformation[3];
            block.Language           = sizeInformation[28 + number];
        }

        Encoding encoding = GetEncoding(block.CharacterCode);

        string[] titles      = ReadStrings(packs, PackTypeIndicator.Title,              encoding);
        string[] performers  = ReadStrings(packs, PackTypeIndicator.Performer,          encoding);
        string[] songwriters = ReadStrings(packs, PackTypeIndicator.Songwriter,         encoding);
        string[] composers   = ReadStrings(packs, PackTypeIndicator.Composer,           encoding);
        string[] arrangers   = ReadStrings(packs, PackTypeIndicator.Arranger,           encoding);
        string[] messages    = ReadStrings(packs, PackTypeIndicator.Message,            encoding);
        string[] codes       = ReadStrings(packs, PackTypeIndicator.UPCorISRC,          encoding);
        string[] discIds     = ReadStrings(packs, PackTypeIndicator.DiscIdentification, encoding);

        // Text past the last track is just padding
        int lastTrack = block.HasSizeInformation && block.LastTrack is > 0 and <= MAX_TRACK
                            ? block.LastTrack
                            : MAX_TRACK;

        for(int track = 0; track <= lastTrack; track++)
        {
            block.Entries[track] = new CdTextEntry
            {
                Title      = titles[track],
                Performer  = performers[track],
                Songwriter = songwriters[track],
                Composer   = composers[track],
                Arranger   = arrangers[track],
                Message    = messages[track],
                Code       = codes[track]
            };
        }

        block.DiscIdentification = discIds[0];

        byte[] genre = Concatenate(packs, PackTypeIndicator.GenreIdentification);

        if(genre.Length >= 2)
        {
            block.Genre = BigEndianBitConverter.ToUInt16(genre, 0);

            int end = Array.IndexOf(genre, (byte)0, 2);

            if(end < 0) end = genre.Length;

            block.GenreText = Sanitize(Encoding.Latin1.GetString(genre, 2, end - 2));
        }

        block.TocInformation       = NullIfEmpty(Concatenate(packs, PackTypeIndicator.TOCInformation));
        block.SecondTocInformation = NullIfEmpty(Concatenate(packs, PackTypeIndicator.SecondTOCInformation));

        block.ContentProviderData = NullIfEmpty(Concatenate(packs, PackTypeIndicator.ReservedForContentProvider));

        return block;
    }

    static byte[] NullIfEmpty(byte[] data) => data.Length > 0 ? data : null;

    /// <summary>Concatenates the data of all the packs of a type, in sequence order</summary>
    static byte[] Concatenate(List<CDTextPack> packs, PackTypeIndicator type) => packs
       .Where(p => p.HeaderID1 == (byte)type)
       .SelectMany(static p => p.TextDataField)
       .ToArray();

    /// <summary>Reads the strings of a text pack type, one per track, the album being track 0</summary>
    /// <remarks>
    ///     Strings are null terminated and continue across packs. Each pack tells which track the first character
    ///     belongs to and how many characters of it came in previous packs, which allows to recover when packs are
    ///     missing.
    /// </remarks>
    static string[] ReadStrings(List<CDTextPack> packs, PackTypeIndicator type, Encoding encoding)
    {
        var        strings = new string[MAX_TRACK + 1];
        List<byte> buffer  = [];
        int        track   = -1;
        bool       skip    = false;

        foreach(CDTextPack pack in packs.Where(p => p.HeaderID1 == (byte)type))
        {
            int packTrack = pack.HeaderID2 & 0x7F;
            int step      = pack.DBCC ? 2 : 1;

            if(packTrack != track || pack.CharacterPosition == 0 && buffer.Count > 0)
            {
                // Out of sync, a string started in a pack that is missing is discarded
                buffer.Clear();
                track = packTrack;
                skip  = pack.CharacterPosition != 0;
            }

            for(int i = 0; i + step <= TEXT_SIZE; i += step)
            {
                bool terminator = pack.TextDataField[i] == 0 && (step == 1 || pack.TextDataField[i + 1] == 0);

                if(!terminator)
                {
                    if(skip) continue;

                    buffer.Add(pack.TextDataField[i]);

                    if(step == 2) buffer.Add(pack.TextDataField[i + 1]);

                    continue;
                }

                if(!skip && track <= MAX_TRACK)
                {
                    // A single tab means the same text as the previous track
                    if(buffer.All(static b => b == TAB) && buffer.Count is 1 or 2)
                        strings[track] = track > 0 ? strings[track - 1] : null;
                    else
                        strings[track] = Sanitize((pack.DBCC ? encoding : Encoding.Latin1).GetString([.. buffer]));
                }

                buffer.Clear();
                skip = false;
                track++;
            }
        }

        return strings;
    }

    /// <summary>Removes control characters, and surrounding whitespace, that some discs contain</summary>
    static string Sanitize(string text)
    {
        if(string.IsNullOrEmpty(text)) return null;

        var sb = new StringBuilder(text.Length);

        foreach(char c in text) sb.Append(char.IsControl(c) ? ' ' : c);

        string sanitized = sb.ToString().Trim();

        return sanitized.Length > 0 ? sanitized : null;
    }

    static Encoding GetEncoding(byte characterCode)
    {
        int codepage = (CharacterCode)characterCode switch
                       {
                           CharacterCode.MsJis    => 932,
                           CharacterCode.Korean   => 949,
                           CharacterCode.Mandarin => 936,
                           _                      => 0
                       };

        if(codepage == 0) return Encoding.Latin1;

        try
        {
            return Encoding.GetEncoding(codepage);
        }
        catch(Exception ex) when(ex is ArgumentException or NotSupportedException)
        {
            return Encoding.Latin1;
        }
    }

    /// <summary>Gets the name of a CD-Text language code, in the current language</summary>
    /// <param name="language">EBU Tech 3258 language code</param>
    /// <returns>Language name</returns>
    public static string GetLanguageName(byte language)
    {
        string iso = language < _languages.Length ? _languages[language] : null;

        if(iso is null) return string.Format(Localization.CD_Text_unknown_0, language);

        try
        {
            return CultureInfo.GetCultureInfo(iso).DisplayName;
        }
        catch(CultureNotFoundException)
        {
            return iso;
        }
    }

    /// <summary>Gets the name of a CD-Text character code</summary>
    /// <param name="characterCode">Character code</param>
    /// <returns>Character code name</returns>
    public static string GetCharacterCodeName(byte characterCode) => (CharacterCode)characterCode switch
                                                                     {
                                                                         CharacterCode.Iso8859_1 => Localization
                                                                            .CD_Text_character_code_ISO_8859_1,
                                                                         CharacterCode.Iso646 => Localization
                                                                            .CD_Text_character_code_ISO_646,
                                                                         CharacterCode.MsJis => Localization
                                                                            .CD_Text_character_code_MS_JIS,
                                                                         CharacterCode.Korean => Localization
                                                                            .CD_Text_character_code_Korean,
                                                                         CharacterCode.Mandarin => Localization
                                                                            .CD_Text_character_code_Mandarin,
                                                                         _ => string.Format(Localization
                                                                                .CD_Text_unknown_0,
                                                                             characterCode)
                                                                     };

    /// <summary>Gets the name of a CD-Text genre code</summary>
    /// <param name="genre">Genre code</param>
    /// <returns>Genre name, <c>null</c> for no genre</returns>
    public static string GetGenreName(ushort genre) => (Genre)genre switch
                                                       {
                                                           Genre.NotUsed or Genre.NotDefined => null,
                                                           Genre.AdultContemporary => Localization
                                                              .CD_Text_genre_adult_contemporary,
                                                           Genre.AlternativeRock => Localization
                                                              .CD_Text_genre_alternative_rock,
                                                           Genre.ChildrensMusic => Localization
                                                              .CD_Text_genre_childrens_music,
                                                           Genre.Classical => Localization.CD_Text_genre_classical,
                                                           Genre.ContemporaryChristian => Localization
                                                              .CD_Text_genre_contemporary_christian,
                                                           Genre.Country => Localization.CD_Text_genre_country,
                                                           Genre.Dance   => Localization.CD_Text_genre_dance,
                                                           Genre.EasyListening => Localization
                                                              .CD_Text_genre_easy_listening,
                                                           Genre.Erotic   => Localization.CD_Text_genre_erotic,
                                                           Genre.Folk     => Localization.CD_Text_genre_folk,
                                                           Genre.Gospel   => Localization.CD_Text_genre_gospel,
                                                           Genre.HipHop   => Localization.CD_Text_genre_hip_hop,
                                                           Genre.Jazz     => Localization.CD_Text_genre_jazz,
                                                           Genre.Latin    => Localization.CD_Text_genre_latin,
                                                           Genre.Musical  => Localization.CD_Text_genre_musical,
                                                           Genre.NewAge   => Localization.CD_Text_genre_new_age,
                                                           Genre.Opera    => Localization.CD_Text_genre_opera,
                                                           Genre.Operetta => Localization.CD_Text_genre_operetta,
                                                           Genre.Pop      => Localization.CD_Text_genre_pop,
                                                           Genre.Rap      => Localization.CD_Text_genre_rap,
                                                           Genre.Reggae   => Localization.CD_Text_genre_reggae,
                                                           Genre.Rock     => Localization.CD_Text_genre_rock,
                                                           Genre.RhythmAndBlues => Localization
                                                              .CD_Text_genre_rhythm_and_blues,
                                                           Genre.SoundEffects => Localization
                                                              .CD_Text_genre_sound_effects,
                                                           Genre.SpokenWord => Localization.CD_Text_genre_spoken_word,
                                                           Genre.WorldMusic => Localization.CD_Text_genre_world_music,
                                                           _ => string.Format(Localization.CD_Text_unknown_0, genre)
                                                       };

    /// <summary>Describes decoded CD-Text packs in a human readable way</summary>
    /// <param name="CDTextResponse">Decoded CD-Text packs</param>
    /// <returns>Description, <c>null</c> if there is no CD-Text</returns>
    public static string Prettify(CDText? CDTextResponse) => Prettify(Parse(CDTextResponse));

    /// <summary>Describes CD-Text in a human readable way</summary>
    /// <param name="CDTextResponse">CD-Text, with or without the 4 bytes header returned by the drive</param>
    /// <returns>Description, <c>null</c> if there is no CD-Text</returns>
    public static string Prettify(byte[] CDTextResponse) => Prettify(Parse(CDTextResponse));

    /// <summary>Describes parsed CD-Text in a human readable way</summary>
    /// <param name="cdText">Parsed CD-Text</param>
    /// <returns>Description, with Spectre.Console markup, <c>null</c> if there is no CD-Text</returns>
    public static string Prettify(CdTextInfo? cdText)
    {
        if(cdText is null) return null;

        var sb = new StringBuilder();

        foreach(CdTextBlock block in cdText.Value.Blocks)
        {
            if(sb.Length > 0) sb.AppendLine();

            if(block.HasSizeInformation)
            {
                sb.AppendFormat($"[bold][blue]{Localization.CD_Text_block_0_language_1_character_code_2}[/][/]",
                                $"[teal]{block.Number}[/]",
                                $"[teal]{Markup.Escape(GetLanguageName(block.Language))}[/]",
                                $"[teal]{Markup.Escape(GetCharacterCodeName(block.CharacterCode))}[/]")
                  .AppendLine();

                sb.AppendFormat($"\t[slateblue1]{Localization.CD_Text_tracks_0_to_1}[/]",
                                $"[teal]{block.FirstTrack}[/]",
                                $"[teal]{block.LastTrack}[/]")
                  .AppendLine();

                if(block.Copyright != 0)
                {
                    sb.AppendFormat($"\t[slateblue1]{Localization.CD_Text_copyright_flags_0}[/]",
                                    $"[teal]{block.Copyright:X2}[/]")
                      .AppendLine();
                }
            }
            else
                sb.AppendFormat($"[bold][blue]{Localization.CD_Text_block_0}[/][/]", block.Number).AppendLine();

            CdTextEntry album       = block.Entries[0];
            var         albumFields = new StringBuilder();

            AppendEntry(albumFields, album, Localization.CD_Text_UPC_EAN_0);
            AppendField(albumFields, Localization.CD_Text_disc_identification_0, block.DiscIdentification);

            string genre = block.Genre is null ? null : GetGenreName(block.Genre.Value);

            if(genre is not null && block.GenreText is not null)
            {
                albumFields.AppendFormat($"\t\t[slateblue1]{Localization.CD_Text_genre_0_1}[/]",
                                         $"[italic][purple]{Markup.Escape(genre)}[/][/]",
                                         $"[italic][purple]{Markup.Escape(block.GenreText)}[/][/]")
                           .AppendLine();
            }
            else
                AppendField(albumFields, Localization.CD_Text_genre_0, genre ?? block.GenreText);

            if(albumFields.Length > 0)
            {
                sb.AppendLine($"\t[bold][blue]{Localization.CD_Text_album}[/][/]");
                sb.Append(albumFields);
            }

            for(int track = 1; track < block.Entries.Length; track++)
            {
                var trackFields = new StringBuilder();

                AppendEntry(trackFields, block.Entries[track], Localization.CD_Text_ISRC_0);

                if(trackFields.Length == 0) continue;

                sb.AppendFormat($"\t[bold][blue]{Localization.CD_Text_track_0}[/][/]", track).AppendLine();
                sb.Append(trackFields);
            }

            AppendBinary(sb, Localization.CD_Text_TOC_information_0,         block.TocInformation);
            AppendBinary(sb, Localization.CD_Text_second_TOC_information_0,  block.SecondTocInformation);
            AppendBinary(sb, Localization.CD_Text_content_provider_data_0,   block.ContentProviderData);
        }

        if(cdText.Value.CrcErrors > 0)
        {
            sb.AppendLine();

            sb.AppendFormat($"[red]{Localization.CD_Text_0_packs_incorrect_CRC}[/]", cdText.Value.CrcErrors)
              .AppendLine();
        }

        return sb.ToString();
    }

    static void AppendEntry(StringBuilder sb, CdTextEntry entry, string codeFormat)
    {
        AppendField(sb, Localization.CD_Text_title_0,      entry.Title);
        AppendField(sb, Localization.CD_Text_performer_0,  entry.Performer);
        AppendField(sb, Localization.CD_Text_songwriter_0, entry.Songwriter);
        AppendField(sb, Localization.CD_Text_composer_0,   entry.Composer);
        AppendField(sb, Localization.CD_Text_arranger_0,   entry.Arranger);
        AppendField(sb, Localization.CD_Text_message_0,    entry.Message);
        AppendField(sb, codeFormat,                        entry.Code);
    }

    static void AppendField(StringBuilder sb, string format, string value)
    {
        if(value is null) return;

        sb.AppendFormat($"\t\t[slateblue1]{format}[/]", $"[italic][purple]{Markup.Escape(value)}[/][/]")
          .AppendLine();
    }

    static void AppendBinary(StringBuilder sb, string format, byte[] data)
    {
        if(data is null) return;

        sb.AppendFormat($"\t[slateblue1]{format}[/]",
                        $"[teal]{Markup.Escape(PrintHex.ByteArrayToHexArrayString(data, 0))}[/]")
          .AppendLine();
    }

#region Nested type: CDText

    public struct CDText
    {
        /// <summary>Total size of returned CD-Text information minus this field</summary>
        public ushort       DataLength;
        /// <summary>Reserved</summary>
        public byte         Reserved1;
        /// <summary>Reserved</summary>
        public byte         Reserved2;
        /// <summary>CD-Text data packs</summary>
        public CDTextPack[] DataPacks;
    }

#endregion

#region Nested type: CDTextPack

    public struct CDTextPack
    {
        /// <summary>Byte 0 Pack ID1 (Pack Type)</summary>
        public byte   HeaderID1;
        /// <summary>Byte 1 Pack ID2 (Track number)</summary>
        public byte   HeaderID2;
        /// <summary>Byte 2 Pack ID3</summary>
        public byte   HeaderID3;
        /// <summary>Byte 3, bit 7 Double Byte Character Code</summary>
        public bool   DBCC;
        /// <summary>Byte 3, bits 6 to 4 Block number</summary>
        public byte   BlockNumber;
        /// <summary>Byte 3, bits 3 to 0 Character position</summary>
        public byte   CharacterPosition;
        /// <summary>Bytes 4 to 15 Text data</summary>
        public byte[] TextDataField;
        /// <summary>Bytes 16 to 17 CRC16</summary>
        public ushort CRC;
    }

#endregion

#region Nested type: CdTextEntry

    /// <summary>CD-Text of the album or of a track</summary>
    public struct CdTextEntry
    {
        /// <summary>Title</summary>
        public string Title;
        /// <summary>Performer</summary>
        public string Performer;
        /// <summary>Songwriter</summary>
        public string Songwriter;
        /// <summary>Composer</summary>
        public string Composer;
        /// <summary>Arranger</summary>
        public string Arranger;
        /// <summary>Message from the content provider or artist</summary>
        public string Message;
        /// <summary>UPC/EAN for the album, ISRC for a track</summary>
        public string Code;
    }

#endregion

#region Nested type: CdTextBlock

    /// <summary>CD-Text block, each one containing the text in one language</summary>
    public struct CdTextBlock
    {
        /// <summary>Block number</summary>
        public byte          Number;
        /// <summary>Number of packs in the block</summary>
        public int           Packs;
        /// <summary>Whether the block contains size information, without it the following fields are not set</summary>
        public bool          HasSizeInformation;
        /// <summary>Character code, see <see cref="CDTextOnLeadIn.CharacterCode" /></summary>
        public byte          CharacterCode;
        /// <summary>First track number</summary>
        public byte          FirstTrack;
        /// <summary>Last track number</summary>
        public byte          LastTrack;
        /// <summary>Copyright flags</summary>
        public byte          Copyright;
        /// <summary>Language code, as defined in EBU Tech 3258</summary>
        public byte          Language;
        /// <summary>Text for the album (index 0) and each track (index is track number)</summary>
        public CdTextEntry[] Entries;
        /// <summary>Disc identification</summary>
        public string        DiscIdentification;
        /// <summary>Genre code, see <see cref="CDTextOnLeadIn.Genre" /></summary>
        public ushort?       Genre;
        /// <summary>Supplementary genre text</summary>
        public string        GenreText;
        /// <summary>Table of contents information</summary>
        public byte[]        TocInformation;
        /// <summary>Second table of contents information</summary>
        public byte[]        SecondTocInformation;
        /// <summary>Data reserved for the content provider</summary>
        public byte[]        ContentProviderData;
    }

#endregion

#region Nested type: CdTextInfo

    /// <summary>Parsed CD-Text</summary>
    public struct CdTextInfo
    {
        /// <summary>Blocks, ordered by block number</summary>
        public CdTextBlock[] Blocks;
        /// <summary>Number of packs whose CRC is incorrect</summary>
        public int           CrcErrors;
    }

#endregion
}