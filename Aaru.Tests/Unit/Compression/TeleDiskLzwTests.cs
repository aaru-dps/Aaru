using System.Text;
using Aaru.Compression;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Compression;

[TestFixture]
[Category("Unit")]
public class TeleDiskLzwTests
{
    /// <summary>
    ///     One chunk of 18 codes (216 bits, header 54), including two strings repeated from the dictionary, from the
    ///     test of the TeleDisk 1.x mode of retrocompressor
    /// </summary>
    [Test]
    public void DecompressesOneChunk()
    {
        byte[] compressed =
        [
            0x36, 0x00, 0x54, 0xF0, 0x04, 0x42, 0x50, 0x04, 0x4F, 0x20, 0x05, 0x4E, 0xF0, 0x04, 0x54, 0x00, 0x10, 0x02,
            0x41, 0x10, 0x09, 0x31, 0x10, 0x05, 0x71, 0x10, 0x23, 0xA0, 0x00
        ];

        Encoding.ASCII.GetString(TeleDiskLzw.Decompress(compressed)).Should().Be("TOBEORNOTTOBEORTOBEORNOT#\n");
    }

    /// <summary>A code that is the one about to be added (KwKwK), and a second chunk starting a new dictionary</summary>
    [Test]
    public void DecompressesRepeatsAndChunks()
    {
        // Chunk 1: 'A', then 256 ("AA") before it is added: "AAA". Chunk 2: 'B'. Codes are 12 bits, LSB first.
        // Chunk 1 header 6 (24 bits): codes 0x041, 0x100 -> bytes 06 00 | 41 00 10
        // Chunk 2 header 3 (12 bits): code 0x042 -> bytes 03 00 | 42 0x
        byte[] compressed = [0x06, 0x00, 0x41, 0x00, 0x10, 0x03, 0x00, 0x42, 0x00];

        Encoding.ASCII.GetString(TeleDiskLzw.Decompress(compressed)).Should().Be("AAAB");
    }
}
