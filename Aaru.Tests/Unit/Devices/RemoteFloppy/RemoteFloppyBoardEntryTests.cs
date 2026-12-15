// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : RemoteFloppyBoardEntryTests.cs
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

using System.Collections.Generic;
using System.Linq;
using System.Text;
using Aaru.CommonTypes.Enums;
using Aaru.Devices.Remote;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Devices.RemoteFloppy;

/// <summary>Floppy board entries are read as the protocol writes them, and anything else is refused</summary>
[TestFixture]
public class RemoteFloppyBoardEntryTests
{
    /// <summary>A block of pairs, written by hand so that it can break the rules</summary>
    static byte[] Block(int count, params (byte[] Key, byte[] Value)[] pairs)
    {
        List<byte> block = [(byte)count, (byte)(count >> 8)];

        foreach((byte[] key, byte[] value) in pairs)
        {
            block.Add((byte)key.Length);
            block.AddRange(key);
            block.Add((byte)value.Length);
            block.Add((byte)(value.Length >> 8));
            block.AddRange(value);
        }

        return block.ToArray();
    }

    static (byte[] Key, byte[] Value) Pair(string key, string value) =>
        (Encoding.ASCII.GetBytes(key), Encoding.UTF8.GetBytes(value));

    [Test]
    public void Pairs_keep_their_order()
    {
        byte[] block = RemoteFloppyBoardEntry.EncodeKeyValues([
            new KeyValuePair<string, string>("usb.serial", "0123456789ABCDEF"),
            new KeyValuePair<string, string>("firmware.name", "Ma'at"),
            new KeyValuePair<string, string>("zz.unknown", ""),
            new KeyValuePair<string, string>("firmware.version", "1.0")
        ]);

        RemoteFloppyBoardEntry.ParseKeyValues(block, out List<KeyValuePair<string, string>> values).Should()
                              .Be(ErrorNumber.NoError);

        values.Select(static p => p.Key).Should()
              .Equal("usb.serial", "firmware.name", "zz.unknown", "firmware.version");

        RemoteFloppyBoardEntry entry = new(default(AaruFloppyBoardFixed), values);

        entry.Get(RemoteFloppyBoardEntry.KEY_FIRMWARE_NAME).Should().Be("Ma'at");
        entry.TryGet("zz.unknown", out string empty).Should().BeTrue();
        empty.Should().BeEmpty();
        entry.TryGet(RemoteFloppyBoardEntry.KEY_ERROR, out _).Should().BeFalse();
    }

    [Test]
    public void Values_are_utf8()
    {
        byte[] block = Block(1, Pair("usb.product", "Ñandú ドライブ"));

        RemoteFloppyBoardEntry.ParseKeyValues(block, out List<KeyValuePair<string, string>> values).Should()
                              .Be(ErrorNumber.NoError);

        values[0].Value.Should().Be("Ñandú ドライブ");
    }

    [Test]
    public void No_pairs_is_valid()
    {
        RemoteFloppyBoardEntry.ParseKeyValues(Block(0), out List<KeyValuePair<string, string>> values).Should()
                              .Be(ErrorNumber.NoError);

        values.Should().BeEmpty();
    }

    [Test]
    public void A_repeated_key_is_refused() =>
        RemoteFloppyBoardEntry.ParseKeyValues(Block(2, Pair("usb.serial", "a"), Pair("usb.serial", "b")), out _)
                              .Should().Be(ErrorNumber.InOutError);

    [TestCase("Usb.serial")]
    [TestCase("1usb")]
    [TestCase(".usb")]
    [TestCase("usb serial")]
    [TestCase("usb/serial")]
    [TestCase("")]
    public void A_bad_key_is_refused(string key) =>
        RemoteFloppyBoardEntry.ParseKeyValues(Block(1, Pair(key, "x")), out _).Should().Be(ErrorNumber.InOutError);

    [Test]
    public void Key_lengths_are_bounded()
    {
        RemoteFloppyBoardEntry.ParseKeyValues(Block(1, Pair(new string('a', 63), "x")), out _).Should()
                              .Be(ErrorNumber.NoError);

        RemoteFloppyBoardEntry.ParseKeyValues(Block(1, Pair(new string('a', 64), "x")), out _).Should()
                              .Be(ErrorNumber.InOutError);
    }

    [Test]
    public void Value_lengths_are_bounded()
    {
        RemoteFloppyBoardEntry.ParseKeyValues(Block(1, Pair("a", new string('x', 1024))), out _).Should()
                              .Be(ErrorNumber.NoError);

        RemoteFloppyBoardEntry.ParseKeyValues(Block(1, Pair("a", new string('x', 1025))), out _).Should()
                              .Be(ErrorNumber.InOutError);
    }

    [Test]
    public void Lengths_that_do_not_match_are_refused()
    {
        byte[] block = Block(1, Pair("usb.serial", "abc"));

        // A byte more than the pairs take
        RemoteFloppyBoardEntry.ParseKeyValues([..block, 0], out _).Should().Be(ErrorNumber.InOutError);

        // A pair less than said
        RemoteFloppyBoardEntry.ParseKeyValues(Block(2, Pair("usb.serial", "abc")), out _).Should()
                              .Be(ErrorNumber.InOutError);

        // The value cut short
        RemoteFloppyBoardEntry.ParseKeyValues(block[..^1], out _).Should().Be(ErrorNumber.InOutError);

        // Not even the count
        RemoteFloppyBoardEntry.ParseKeyValues([0], out _).Should().Be(ErrorNumber.InOutError);
    }

    [Test]
    public void More_than_256_pairs_are_refused()
    {
        (byte[] Key, byte[] Value)[] pairs = Enumerable.Range(0, 257).Select(static i => Pair($"k{i}", "")).ToArray();

        RemoteFloppyBoardEntry.ParseKeyValues(Block(257, pairs), out _).Should().Be(ErrorNumber.InOutError);
        RemoteFloppyBoardEntry.ParseKeyValues(Block(256, pairs[..256]), out _).Should().Be(ErrorNumber.NoError);
    }

    [Test]
    public void Blocks_over_16_KiB_are_refused()
    {
        (byte[] Key, byte[] Value)[] pairs =
            Enumerable.Range(0, 17).Select(static i => Pair($"k{i:D2}", new string('x', 1000))).ToArray();

        RemoteFloppyBoardEntry.ParseKeyValues(Block(17, pairs), out _).Should().Be(ErrorNumber.InOutError);
    }

    [Test]
    public void Values_that_are_not_text_are_refused()
    {
        RemoteFloppyBoardEntry.ParseKeyValues(Block(1, (Encoding.ASCII.GetBytes("a"), [0xC3, 0x28])), out _).Should()
                              .Be(ErrorNumber.InOutError);

        RemoteFloppyBoardEntry.ParseKeyValues(Block(1, Pair("a", "x\0y")), out _).Should().Be(ErrorNumber.InOutError);
        RemoteFloppyBoardEntry.ParseKeyValues(Block(1, Pair("a", "x\ny")), out _).Should().Be(ErrorNumber.InOutError);
    }

    [Test]
    public void An_entry_is_read_back_as_written()
    {
        RemoteFloppyBoardEntry written = new(new AaruFloppyBoardFixed
                                             {
                                                 path             = "/dev/ttyACM0",
                                                 usb_port         = "1-1.2",
                                                 board_type       = AaruFloppyBoardType.KryoFlux,
                                                 state            = AaruFloppyBoardState.Ready,
                                                 queried          = 1,
                                                 capabilities     = AaruFloppyCapabilities.PackedEncoding,
                                                 sample_frequency = 24000000,
                                                 packed_widths    = 0x70
                                             },
                                             [
                                                 new KeyValuePair<string, string>("firmware.name", "Ma'at"),
                                                 new KeyValuePair<string, string>("firmware.version", "1.0")
                                             ]);

        byte[] bytes = [..written.ToBytes(), 0xEE];

        RemoteFloppyBoardEntry.Parse(bytes, out RemoteFloppyBoardEntry read, out int length).Should()
                              .Be(ErrorNumber.NoError);

        length.Should().Be(bytes.Length - 1);
        read.Fixed.path.Should().Be("/dev/ttyACM0");
        read.Fixed.usb_port.Should().Be("1-1.2");
        read.Fixed.board_type.Should().Be(AaruFloppyBoardType.KryoFlux);
        read.Fixed.sample_frequency.Should().Be(24000000);
        read.Values.Should().Equal(written.Values);

        // An entry whose block runs past the data
        RemoteFloppyBoardEntry.Parse(bytes[..^2], out _, out _).Should().Be(ErrorNumber.InOutError);
    }
}