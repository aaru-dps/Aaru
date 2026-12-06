// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : RwPackCorrectionTests.cs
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
using System.IO;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;
using Aaru.Core.Media;
using Aaru.Decoders.CD;
using Aaru.Images;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Media;

/// <summary>
///     Covers the correction of CD+G, CD+EG and CD+MIDI packs in the subchannels of an image being written, read back
///     from it so packs spread over two chunks of the correction are corrected too.
/// </summary>
[TestFixture]
[Category("Unit")]
public class RwPackCorrectionTests
{
    [SetUp]
    public void SetUp() => _directory = Directory.CreateTempSubdirectory("aaru-rw-").FullName;

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, true);

    const ulong SECTORS = 300;

    /// <summary>First sector with packs, so some packs are spread over sector 256, where the second chunk starts</summary>
    const int FIRST_SECTOR = 250;

    /// <summary>Sectors with packs</summary>
    const int DATA_SECTORS = 8;

    string _directory;

    /// <summary>Builds the raw subchannel of the whole disc, with packs of all modes and P and Q bits set</summary>
    static byte[] BuildSubchannel()
    {
        const int PACKS = (int)SECTORS * CdGraphics.PACKS_PER_SECTOR;
        var       deinterleaved = new byte[PACKS * CdGraphics.PACK_SIZE];
        byte[]    modes = [CdGraphics.MODE_TV_GRAPHICS, CdGraphics.MODE_EXTENDED_GRAPHICS, CdGraphics.MODE_MIDI];

        for(int p = FIRST_SECTOR * CdGraphics.PACKS_PER_SECTOR;
            p < (FIRST_SECTOR + DATA_SECTORS) * CdGraphics.PACKS_PER_SECTOR;
            p++)
        {
            Span<byte> pack = deinterleaved.AsSpan(p * CdGraphics.PACK_SIZE, CdGraphics.PACK_SIZE);
            pack[0] = modes[p % modes.Length];
            pack[1] = 6;

            for(var s = 4; s < 20; s++) pack[s] = (byte)((p * 7 + s * 3) & 0x3F);

            CdGraphics.ComputeParity(pack);
        }

        byte[] raw = CdGraphics.Interleave(deinterleaved);

        // P and Q bits that must survive the correction
        for(var i = 0; i < raw.Length; i++) raw[i] |= (byte)(i * 13 % 4 << 6);

        return raw;
    }

    /// <summary>Changes a symbol of a de-interleaved pack where the interleave stores it in raw subchannel</summary>
    static void Damage(byte[] raw, int pack, int symbol, byte error)
    {
        int interleaved = symbol switch
                          {
                              1  => 18,
                              18 => 1,
                              2  => 5,
                              5  => 2,
                              3  => 23,
                              23 => 3,
                              _  => symbol
                          };

        raw[(pack + interleaved % 8) * CdGraphics.PACK_SIZE + interleaved] ^= error;
    }

    [Test]
    public void PacksAreCorrectedAcrossChunks()
    {
        byte[] expected = BuildSubchannel();
        var    damaged  = (byte[])expected.Clone();

        const int FIRST_PACK = FIRST_SECTOR * CdGraphics.PACKS_PER_SECTOR;

        Damage(damaged, FIRST_PACK,      10, 0x15); // One wrong symbol
        Damage(damaged, FIRST_PACK + 5,  0,  0x01); // Wrong mode
        Damage(damaged, FIRST_PACK + 9,  4,  0x22); // Two wrong symbols
        Damage(damaged, FIRST_PACK + 9,  19, 0x07);
        Damage(damaged, FIRST_PACK + 23, 7,  0x3F); // Spread from sector 255 into sector 257
        Damage(damaged, FIRST_PACK + 25, 21, 0x09); // Starts in sector 256

        var    image = new AaruFormat();
        string path  = Path.Combine(_directory, "rw.aif");

        image.Create(path, MediaType.CDG, new Dictionary<string, string>(), SECTORS, 0, 0, 2352)
             .Should()
             .BeTrue(image.ErrorMessage);

        image.SetTracks([
                            new Track
                            {
                                Sequence          = 1,
                                Session           = 1,
                                StartSector       = 0,
                                EndSector         = SECTORS - 1,
                                Type              = TrackType.Audio,
                                BytesPerSector    = 2352,
                                RawBytesPerSector = 2352,
                                SubchannelType    = TrackSubchannelType.Raw,
                                Indexes = new Dictionary<ushort, int>
                                {
                                    [1] = 0
                                }
                            }
                        ])
             .Should()
             .BeTrue(image.ErrorMessage);

        for(ulong s = 0; s < SECTORS; s++)
        {
            var sub = new byte[CdGraphics.SECTOR_SIZE];
            Array.Copy(damaged, (int)s * CdGraphics.SECTOR_SIZE, sub, 0, CdGraphics.SECTOR_SIZE);
            image.WriteSectorTag(sub, s, false, SectorTagType.CdSectorSubchannel).Should().BeTrue(image.ErrorMessage);
        }

        CompactDisc.HasRwPacks(damaged).Should().BeTrue();

        int corrected = CompactDisc.CorrectRwPacks(image, SECTORS, null, null, null, null);

        corrected.Should().Be(5);

        var actual = new byte[expected.Length];

        for(ulong s = 0; s < SECTORS; s++)
        {
            image.ReadSectorTag(s, false, SectorTagType.CdSectorSubchannel, out byte[] sub)
                 .Should()
                 .Be(ErrorNumber.NoError);

            Array.Copy(sub, 0, actual, (int)s * CdGraphics.SECTOR_SIZE, CdGraphics.SECTOR_SIZE);
        }

        actual.Should().Equal(expected);

        image.Close();
    }

    [Test]
    public void EmptySubchannelHasNoPacks()
    {
        CompactDisc.HasRwPacks(new byte[CdGraphics.SECTOR_SIZE * 4]).Should().BeFalse();
    }
}