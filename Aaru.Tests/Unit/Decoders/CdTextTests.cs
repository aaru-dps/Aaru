// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : CdTextTests.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Aaru unit testing.
//
// --[ License ] --------------------------------------------------------------
//
//     This program is free software: you can redistribute it and/or modify
//     it under the terms of the GNU General Public License as
//     published by the Free Software Foundation, either version 3 of the
//     License, or (at your option) any later version.
//
//     This program is distributed in the hope that it will be useful,
//     but WITHOUT ANY WARRANTY; without even the implied warranty of
//     MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
//     GNU General Public License for more details.
//
//     You should have received a copy of the GNU General Public License
//     along with this program.  If not, see <http://www.gnu.org/licenses/>.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Aaru.Checksums;
using Aaru.Decoders.CD;
using FluentAssertions;
using NUnit.Framework;
using Spectre.Console;

namespace Aaru.Tests.Unit.Decoders;

/// <summary>CD-Text decoding and parsing, from synthetic packs</summary>
[TestFixture]
[Category("Unit")]
public class CdTextTests
{
    const byte TITLE     = 0x80;
    const byte PERFORMER = 0x81;
    const byte COMPOSER  = 0x83;
    const byte GENRE     = 0x87;
    const byte ISRC      = 0x8E;
    const byte SIZE_INFO = 0x8F;

    /// <summary>Builds a CD-Text pack, with its CRC</summary>
    internal static byte[] Pack(byte type, byte track, byte sequence, bool dbcc, byte block, byte position,
                                byte[] text)
    {
        var pack = new byte[18];
        pack[0] = type;
        pack[1] = track;
        pack[2] = sequence;
        pack[3] = (byte)((dbcc ? 0x80 : 0) | block << 4 | Math.Min(position, (byte)15));
        Array.Copy(text, 0, pack, 4, 12);

        ushort crc = CRC16CcittContext.Calculate(pack[..16]);
        pack[16] = (byte)(crc >> 8);
        pack[17] = (byte)(crc & 0xFF);

        return pack;
    }

    /// <summary>Builds the packs of a text type, the first string being the album and then one per track</summary>
    internal static List<byte[]> TextPacks(byte type, byte block, ref byte sequence, Encoding encoding, bool dbcc,
                                           params string[] strings)
    {
        int        unit   = dbcc ? 2 : 1;
        List<byte> stream = [];

        // Track and character position of each byte
        List<(byte track, byte position)> owners = [];

        for(int track = 0; track < strings.Length; track++)
        {
            byte[] encoded = encoding.GetBytes(strings[track]);

            for(int i = 0; i < encoded.Length; i++)
            {
                stream.Add(encoded[i]);
                owners.Add(((byte)track, (byte)Math.Min(i / unit, 15)));
            }

            for(int i = 0; i < unit; i++)
            {
                stream.Add(0);
                owners.Add(((byte)track, (byte)Math.Min(encoded.Length / unit, 15)));
            }
        }

        while(stream.Count % 12 != 0)
        {
            stream.Add(0);
            owners.Add(((byte)strings.Length, 0));
        }

        List<byte[]> packs = [];

        for(int i = 0; i < stream.Count; i += 12)
        {
            packs.Add(Pack(type,
                           owners[i].track,
                           sequence++,
                           dbcc,
                           block,
                           owners[i].position,
                           stream.GetRange(i, 12).ToArray()));
        }

        return packs;
    }

    /// <summary>Builds the size information packs of a block</summary>
    internal static List<byte[]> SizeInfoPacks(byte block, ref byte sequence, byte characterCode, byte firstTrack,
                                               byte lastTrack, byte language)
    {
        var info = new byte[36];
        info[0]          = characterCode;
        info[1]          = firstTrack;
        info[2]          = lastTrack;
        info[20 + block] = (byte)(sequence + 2);
        info[28 + block] = language;

        List<byte[]> packs = [];

        for(byte i = 0; i < 3; i++)
            packs.Add(Pack(SIZE_INFO, i, sequence++, false, block, 0, info[(i * 12)..(i * 12 + 12)]));

        return packs;
    }

    static byte[] Join(IEnumerable<byte[]> packs) => packs.SelectMany(static p => p).ToArray();

    static byte[] WithHeader(byte[] packs)
    {
        var data = new byte[packs.Length + 4];
        data[0] = (byte)(packs.Length + 2 >> 8);
        data[1] = (byte)(packs.Length + 2 & 0xFF);
        packs.CopyTo(data, 4);

        return data;
    }

    /// <summary>Album with two tracks, strings spanning several packs</summary>
    static byte[] SimpleAlbum()
    {
        byte         sequence = 0;
        List<byte[]> packs    = [];

        packs.AddRange(TextPacks(TITLE,
                                 0,
                                 ref sequence,
                                 Encoding.Latin1,
                                 false,
                                 "A rather long album title",
                                 "First track",
                                 "Second tráck"));

        // Second track has the same performer as the first, the tab and the control characters come from real discs
        packs.AddRange(TextPacks(PERFORMER, 0, ref sequence, Encoding.Latin1, false, "\tSome band", "Singer\r", "\t"));
        packs.AddRange(SizeInfoPacks(0, ref sequence, 0x00, 1, 2, 0x09));

        return Join(packs);
    }

    [Test]
    public void DecodesWithAndWithoutHeader()
    {
        byte[] packs = SimpleAlbum();

        CDTextOnLeadIn.CDText? raw    = CDTextOnLeadIn.Decode(packs);
        CDTextOnLeadIn.CDText? header = CDTextOnLeadIn.Decode(WithHeader(packs));

        raw.Should().NotBeNull();
        header.Should().NotBeNull();
        raw.Value.DataPacks.Length.Should().Be(packs.Length / 18);
        header.Value.DataPacks.Length.Should().Be(packs.Length / 18);

        CDTextOnLeadIn.Prettify(packs).Should().Be(CDTextOnLeadIn.Prettify(WithHeader(packs)));
    }

    [Test]
    public void RejectsWhatIsNotCdText()
    {
        CDTextOnLeadIn.Decode(null).Should().BeNull();
        CDTextOnLeadIn.Decode(new byte[4]).Should().BeNull();
        CDTextOnLeadIn.Decode(new byte[18]).Should().BeNull();
        CDTextOnLeadIn.Decode([0x00, 0x02, 0x00, 0x00]).Should().BeNull();
        CDTextOnLeadIn.Parse(new byte[37]).Should().BeNull();
    }

    [Test]
    public void ParsesAlbumAndTracks()
    {
        CDTextOnLeadIn.CdTextInfo? parsed = CDTextOnLeadIn.Parse(SimpleAlbum());

        parsed.Should().NotBeNull();
        parsed.Value.CrcErrors.Should().Be(0);
        parsed.Value.Blocks.Should().HaveCount(1);

        CDTextOnLeadIn.CdTextBlock block = parsed.Value.Blocks[0];

        block.HasSizeInformation.Should().BeTrue();
        block.FirstTrack.Should().Be(1);
        block.LastTrack.Should().Be(2);
        block.Language.Should().Be(0x09);

        block.Entries[0].Title.Should().Be("A rather long album title");
        block.Entries[0].Performer.Should().Be("Some band");
        block.Entries[1].Title.Should().Be("First track");
        block.Entries[1].Performer.Should().Be("Singer");
        block.Entries[2].Title.Should().Be("Second tráck");
        block.Entries[2].Performer.Should().Be("Singer");
        block.Entries[3].Title.Should().BeNull();
    }

    [Test]
    public void DiscardsStringStartedInMissingPack()
    {
        byte         sequence = 0;
        List<byte[]> packs    = TextPacks(TITLE, 0, ref sequence, Encoding.Latin1, false, "Album", "Lost track title!",
                                          "Kept");

        // First pack holds the album and the start of track 1, the second one the rest of it, the third one track 2
        packs.Should().HaveCount(3);
        packs.RemoveAt(1);

        CDTextOnLeadIn.CdTextBlock block = CDTextOnLeadIn.Parse(Join(packs)).Value.Blocks[0];

        block.Entries[0].Title.Should().Be("Album");
        block.Entries[1].Title.Should().BeNull();
        block.Entries[2].Title.Should().Be("Kept");
    }

    [Test]
    public void CountsAndPrefersPacksWithCorrectCrc()
    {
        byte         sequence = 0;
        List<byte[]> packs    = TextPacks(TITLE, 0, ref sequence, Encoding.Latin1, false, "Album", "Track");

        byte[] corrupted = (byte[])packs[0].Clone();
        corrupted[5] = (byte)'X';

        List<byte[]> withCorrupted = [corrupted, .. packs];

        CDTextOnLeadIn.CdTextInfo parsed = CDTextOnLeadIn.Parse(Join(withCorrupted)).Value;

        parsed.CrcErrors.Should().Be(1);
        parsed.Blocks[0].Entries[0].Title.Should().Be("Album");

        CDTextOnLeadIn.Parse(Join([corrupted, .. packs.Skip(1)])).Value.CrcErrors.Should().Be(1);

        CDTextOnLeadIn.Prettify(Join(withCorrupted)).Should().Contain("CRC");
    }

    [Test]
    public void ParsesGenreAndIsrc()
    {
        byte         sequence = 0;
        List<byte[]> packs    = [];

        byte[] genre = new byte[12];
        genre[1] = 23;
        Encoding.Latin1.GetBytes("Prog rock").CopyTo(genre, 2);
        packs.Add(Pack(GENRE, 0, sequence++, false, 0, 0, genre));
        packs.AddRange(TextPacks(ISRC, 0, ref sequence, Encoding.Latin1, false, "1234567890123", "XXYYY0000001"));
        packs.AddRange(TextPacks(COMPOSER, 0, ref sequence, Encoding.Latin1, false, "", "[Someone]"));

        CDTextOnLeadIn.CdTextBlock block = CDTextOnLeadIn.Parse(Join(packs)).Value.Blocks[0];

        block.HasSizeInformation.Should().BeFalse();
        block.Genre.Should().Be((ushort)CDTextOnLeadIn.Genre.Rock);
        block.GenreText.Should().Be("Prog rock");
        block.Entries[0].Code.Should().Be("1234567890123");
        block.Entries[1].Code.Should().Be("XXYYY0000001");
        block.Entries[0].Composer.Should().BeNull();
        block.Entries[1].Composer.Should().Be("[Someone]");

        // Text from the disc must not be taken as markup
        string text = CDTextOnLeadIn.Prettify(Join(packs));
        Markup.Remove(text).Should().Contain("[Someone]").And.Contain("Prog rock");
    }

    [Test]
    public void ParsesDoubleByteBlocks()
    {
        Encoding shiftJis = Encoding.GetEncoding(932);

        byte         sequence = 0;
        List<byte[]> packs    = [];
        packs.AddRange(TextPacks(TITLE, 0, ref sequence, shiftJis, true, "アルバム", "最初の曲です", "二曲目"));
        packs.AddRange(SizeInfoPacks(0, ref sequence, 0x80, 1, 2, 0x69));

        CDTextOnLeadIn.CdTextBlock block = CDTextOnLeadIn.Parse(Join(packs)).Value.Blocks[0];

        block.CharacterCode.Should().Be((byte)CDTextOnLeadIn.CharacterCode.MsJis);
        block.Entries[0].Title.Should().Be("アルバム");
        block.Entries[1].Title.Should().Be("最初の曲です");
        block.Entries[2].Title.Should().Be("二曲目");
    }

    [Test]
    public void SeparatesBlocks()
    {
        byte         sequence = 0;
        List<byte[]> packs    = [];
        packs.AddRange(TextPacks(TITLE, 0, ref sequence, Encoding.Latin1, false, "Album", "Track"));
        packs.AddRange(SizeInfoPacks(0, ref sequence, 0x00, 1, 1, 0x09));

        sequence = 0;
        packs.AddRange(TextPacks(TITLE, 1, ref sequence, Encoding.Latin1, false, "Álbum", "Pista"));
        packs.AddRange(SizeInfoPacks(1, ref sequence, 0x00, 1, 1, 0x0A));

        CDTextOnLeadIn.CdTextInfo parsed = CDTextOnLeadIn.Parse(Join(packs)).Value;

        parsed.Blocks.Should().HaveCount(2);
        parsed.Blocks[0].Entries[1].Title.Should().Be("Track");
        parsed.Blocks[1].Number.Should().Be(1);
        parsed.Blocks[1].Language.Should().Be(0x0A);
        parsed.Blocks[1].Entries[0].Title.Should().Be("Álbum");
        parsed.Blocks[1].Entries[1].Title.Should().Be("Pista");
    }

    [Test]
    public void PrettifiesAsValidMarkup()
    {
        string text = CDTextOnLeadIn.Prettify(SimpleAlbum());

        string plain = Markup.Remove(text);

        plain.Should().Contain("A rather long album title");
        plain.Should().Contain("Second tráck");
        plain.Should().NotContain("\r");
    }
}