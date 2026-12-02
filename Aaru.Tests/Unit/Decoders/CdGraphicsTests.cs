// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : CdGraphicsTests.cs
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
using Aaru.Decoders.CD;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Decoders;

/// <summary>R-W subchannel packs and CD+G rendering, from synthetic packs</summary>
[TestFixture]
[Category("Unit")]
public class CdGraphicsTests
{
    const int TILE_BLOCK_NORMAL = 6;
    const int TILE_BLOCK_XOR    = 38;
    const int MEMORY_PRESET     = 1;
    const int SCROLL_COPY       = 24;
    const int SCROLL_PRESET     = 20;
    const int PRESET_BORDER     = 2;
    const int LOAD_CLUT_LOW     = 30;
    const int MEMORY_CONTROL    = 3;
    const int WRITE_ADDITIONAL  = 6;

    /// <summary>Builds a CD+G pack with correct parity</summary>
    static byte[] Pack(byte instruction, params byte[] data)
    {
        var pack = new byte[CdGraphics.PACK_SIZE];
        pack[0] = CdGraphics.MODE_TV_GRAPHICS;
        pack[1] = instruction;
        Array.Copy(data, 0, pack, 4, Math.Min(data.Length, 16));
        CdGraphics.ComputeParity(pack);

        return pack;
    }

    static byte[] RandomPacks(int count, int seed)
    {
        var random = new Random(seed);
        var packs  = new byte[count * CdGraphics.PACK_SIZE];

        for(var p = 0; p < count; p++)
        {
            Span<byte> pack = packs.AsSpan(p * CdGraphics.PACK_SIZE, CdGraphics.PACK_SIZE);

            for(var i = 0; i < CdGraphics.PACK_SIZE; i++) pack[i] = (byte)random.Next(64);

            CdGraphics.ComputeParity(pack);
        }

        return packs;
    }

    [Test]
    public void ComputedParityChecks()
    {
        byte[] pack = Pack(TILE_BLOCK_NORMAL, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16);

        CdGraphics.CheckPParity(pack).Should().BeTrue();
        CdGraphics.CheckQParity(pack).Should().BeTrue();

        pack[10] ^= 0x15;

        CdGraphics.CheckPParity(pack).Should().BeFalse();
        CdGraphics.CheckQParity(pack).Should().BeTrue("Q parity only covers the mode and instruction");

        pack[1] ^= 0x01;

        CdGraphics.CheckQParity(pack).Should().BeFalse();
    }

    [Test]
    public void DeinterleaveReversesInterleave()
    {
        const int count = 40;
        byte[]    packs = RandomPacks(count, 1);
        byte[]    raw   = CdGraphics.Interleave(packs);

        // The mode and instruction of the first pack must be moved by the interleave
        raw.AsSpan(0, CdGraphics.PACK_SIZE).SequenceEqual(packs.AsSpan(0, CdGraphics.PACK_SIZE)).Should().BeFalse();

        var output = new byte[(count - CdGraphics.INTERLEAVE_DEPTH) * CdGraphics.PACK_SIZE];
        CdGraphics.Deinterleave(raw, count - CdGraphics.INTERLEAVE_DEPTH, output);

        output.Should().Equal(packs[..output.Length]);
    }

    [Test]
    public void DeinterleaveRemovesPAndQBits()
    {
        byte[] packs = RandomPacks(16, 2);
        byte[] raw   = CdGraphics.Interleave(packs);

        for(var i = 0; i < raw.Length; i++) raw[i] |= 0xC0;

        var output = new byte[8 * CdGraphics.PACK_SIZE];
        CdGraphics.Deinterleave(raw, 8, output);

        output.Should().Equal(packs[..output.Length]);
    }

    [Test]
    public void DeinterleaveTakesMissingPacksAsZero()
    {
        byte[] packs  = RandomPacks(1, 3);
        byte[] raw    = CdGraphics.Interleave(packs);
        var    output = new byte[CdGraphics.PACK_SIZE];

        CdGraphics.Deinterleave(raw, 1, output);

        // Only symbols 0, 8 and 16 are not delayed, the rest come from the missing following packs
        for(var i = 0; i < CdGraphics.PACK_SIZE; i++) output[i].Should().Be(i % 8 == 0 ? packs[i] : (byte)0);
    }

    [TestCase(5)]
    [TestCase(0)]
    [TestCase(23)]
    [TestCase(2,  17)]
    [TestCase(0,  23)]
    [TestCase(11, 12)]
    public void CorrectsUpToTwoErrors(params int[] positions)
    {
        byte[] original = Pack(TILE_BLOCK_XOR, 3, 9, 4, 7, 63, 1, 2, 4, 8, 16, 32, 33, 34, 35, 36, 37);
        var    pack     = (byte[])original.Clone();

        foreach(int position in positions) pack[position] ^= (byte)(position + 1);

        CdGraphics.CorrectPack(pack).Should().BeTrue();
        pack.Should().Equal(original);
    }

    [Test]
    public void ReportsUncorrectablePacks()
    {
        byte[] pack = Pack(TILE_BLOCK_XOR, 3, 9, 4, 7, 63, 1, 2, 4, 8, 16, 32, 33, 34, 35, 36, 37);

        pack[4]  ^= 0x01;
        pack[9]  ^= 0x22;
        pack[14] ^= 0x0F;

        // Three errors are beyond the code, either reported or miscorrected into a fully valid pack
        bool corrected = CdGraphics.CorrectPack(pack);

        if(corrected) CdGraphics.CheckParity(pack).Should().BeTrue();
    }

    [TestCase(20, 21, 22, 23)]
    [TestCase(1, 7, 15)]
    [TestCase(0, 2, 3, 19)]
    [TestCase(9)]
    public void FillsErasures(params int[] positions)
    {
        byte[] original = Pack(TILE_BLOCK_XOR, 3, 9, 4, 7, 63, 1, 2, 4, 8, 16, 32, 33, 34, 35, 36, 37);
        var    pack     = (byte[])original.Clone();

        foreach(int position in positions) pack[position] = 0;

        CdGraphics.CorrectErasures(pack, positions).Should().BeTrue();
        pack.Should().Equal(original);
    }

    [Test]
    public void RejectsWrongErasures()
    {
        byte[] original = Pack(TILE_BLOCK_XOR, 3, 9, 4, 7, 63, 1, 2, 4, 8, 16, 32, 33, 34, 35, 36, 37);
        var    pack     = (byte[])original.Clone();

        // The error is not where the erasures say, and the remaining syndromes show it
        pack[10] ^= 0x11;
        byte[] received = (byte[])pack.Clone();

        CdGraphics.CorrectErasures(pack, [4, 5]).Should().BeFalse();
        pack.Should().Equal(received);
    }

    [Test]
    public void DeinterleaveAndCorrectFillsSymbolsMissingFromEmptySectors()
    {
        const int count = 16;
        byte[]    packs = RandomPacks(count, 4);

        // Packs 9 to 15 are empty, so the sector after the data has nothing of its own
        Array.Clear(packs, 9 * CdGraphics.PACK_SIZE, 7 * CdGraphics.PACK_SIZE);
        byte[] raw = CdGraphics.Interleave(packs);

        // The disc lacks the symbols interleaved into the following sectors
        Array.Clear(raw, 12 * CdGraphics.PACK_SIZE, 4 * CdGraphics.PACK_SIZE);

        var output = new byte[12 * CdGraphics.PACK_SIZE];
        CdGraphics.DeinterleaveAndCorrect(raw, 12, output);

        // Packs 0 to 4 are complete, pack 5 only loses the 3 symbols moved 7 packs ahead and the erasures fill them
        output.AsSpan(0, 6 * CdGraphics.PACK_SIZE)
              .ToArray()
              .Should()
              .Equal(packs.AsSpan(0, 6 * CdGraphics.PACK_SIZE).ToArray());

        // Pack 6 loses 6 symbols, beyond what the parity can fill
        CdGraphics.CheckParity(output.AsSpan(6 * CdGraphics.PACK_SIZE, CdGraphics.PACK_SIZE)).Should().BeFalse();
    }

    [Test]
    public void DetectsPacketKinds()
    {
        var raw = new byte[CdGraphics.SECTOR_SIZE];
        raw[0]                        = CdGraphics.MODE_TV_GRAPHICS | 0xC0;
        raw[CdGraphics.PACK_SIZE * 2] = CdGraphics.MODE_MIDI;

        CdGraphics.DetectRwPackets(raw, out bool cdg, out bool cdeg, out bool midi);

        cdg.Should().BeTrue();
        cdeg.Should().BeFalse();
        midi.Should().BeTrue();
        CdGraphics.MODE_MIDI.Should().Be(0x18, "MIDI is mode 3, item 0");
    }

    static bool IsBorder(int offset)
    {
        int x = offset % CdGraphicsRenderer.WIDTH;
        int y = offset / CdGraphicsRenderer.WIDTH;

        return x is < 6 or >= CdGraphicsRenderer.WIDTH - 6 || y is < 12 or >= CdGraphicsRenderer.HEIGHT - 12;
    }

    static int At(int x, int y) => y * CdGraphicsRenderer.WIDTH + x;

    [Test]
    public void RendersMemoryPresetBorderAndPalette()
    {
        var renderer = new CdGraphicsRenderer();

        // Colour 5 is pure red: red in bits 5-2 of the first symbol
        var clut = new byte[16];
        clut[10] = 0x0F << 2;
        renderer.ProcessPack(Pack(LOAD_CLUT_LOW, clut));
        renderer.ProcessPack(Pack(MEMORY_PRESET, 5));

        var frame   = new byte[CdGraphicsRenderer.WIDTH * CdGraphicsRenderer.HEIGHT];
        var palette = new byte[CdGraphicsRenderer.PALETTE_COLORS * 3];
        renderer.GetFrame(frame);
        renderer.GetPalette(palette);

        renderer.Dirty.Should().BeTrue();
        renderer.PaletteDirty.Should().BeTrue();

        for(var i = 0; i < frame.Length; i++) frame[i].Should().Be((byte)(IsBorder(i) ? 0 : 5));

        palette[15].Should().Be(255);
        palette[16].Should().Be(0);
        palette[17].Should().Be(0);

        // The border has its own colour
        renderer.ProcessPack(Pack(PRESET_BORDER, 9));
        renderer.GetFrame(frame);

        frame[0].Should().Be(9);
        frame[At(299, 215)].Should().Be(9);
        frame[At(6, 12)].Should().Be(5);
    }

    [Test]
    public void RendersFonts()
    {
        var renderer = new CdGraphicsRenderer();
        var frame    = new byte[CdGraphicsRenderer.WIDTH * CdGraphicsRenderer.HEIGHT];

        // Row 1, column 2, first line has its leftmost pixel set
        byte[] data = [3, 7, 1, 2, 0x20, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x3F];
        renderer.ProcessPack(Pack(TILE_BLOCK_NORMAL, data));
        renderer.GetFrame(frame);

        frame[At(12, 12)].Should().Be(7);
        frame[At(13, 12)].Should().Be(3);
        frame[At(17, 23)].Should().Be(7);
        frame[0].Should().Be(0);

        // XOR with the same font clears the set pixel and the background
        renderer.ProcessPack(Pack(TILE_BLOCK_XOR, data));
        renderer.GetFrame(frame);

        frame[At(12, 12)].Should().Be(0);
        frame[At(13, 12)].Should().Be(0);
    }

    [Test]
    public void HidesOuterFontsAndAppliesScrollPointers()
    {
        var renderer = new CdGraphicsRenderer();
        var frame    = new byte[CdGraphicsRenderer.WIDTH * CdGraphicsRenderer.HEIGHT];

        // Column 0 is hidden, column 1 is the first visible one
        renderer.ProcessPack(Pack(TILE_BLOCK_NORMAL, 0, 9, 1, 0, 0x3F, 0x3F, 0x3F, 0x3F, 0x3F, 0x3F, 0x3F, 0x3F,
                                  0x3F, 0x3F, 0x3F, 0x3F));
        renderer.ProcessPack(Pack(TILE_BLOCK_NORMAL, 3, 7, 1, 1, 0x20, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0));
        renderer.GetFrame(frame);

        frame[At(0, 12)].Should().Be(0);
        frame[At(5, 12)].Should().Be(0);
        frame[At(6, 12)].Should().Be(7);
        frame[At(7, 12)].Should().Be(3);

        // Horizontal pointer 1, no copy: the screen starts one pixel later in memory
        renderer.ProcessPack(Pack(SCROLL_PRESET, 0, 0x01, 0));
        renderer.GetFrame(frame);

        frame[At(6, 12)].Should().Be(3);
        frame[At(5, 12)].Should().Be(0);
    }

    [Test]
    public void ScrollsWholeFonts()
    {
        var renderer = new CdGraphicsRenderer();
        var frame    = new byte[CdGraphicsRenderer.WIDTH * CdGraphicsRenderer.HEIGHT];

        byte[] data = [0, 9, 1, 1, 0x3F, 0x3F, 0x3F, 0x3F, 0x3F, 0x3F, 0x3F, 0x3F, 0x3F, 0x3F, 0x3F, 0x3F];
        renderer.ProcessPack(Pack(TILE_BLOCK_NORMAL, data));

        // Copy one font to the right
        renderer.ProcessPack(Pack(SCROLL_COPY, 0, 0x10, 0));
        renderer.GetFrame(frame);

        frame[At(6, 12)].Should().Be(0);
        frame[At(12, 12)].Should().Be(9);
        frame[At(17, 12)].Should().Be(9);

        // Preset one font up, the bottom row gets the colour
        renderer.ProcessPack(Pack(SCROLL_PRESET, 4, 0, 0x20));
        renderer.GetFrame(frame);

        frame[At(12, 12)].Should().Be(0);
        frame[At(12, 200)].Should().Be(0, "row 17 is hidden");
    }

    [Test]
    public void IgnoresChannelsAboveOne()
    {
        var renderer = new CdGraphicsRenderer();
        var frame    = new byte[CdGraphicsRenderer.WIDTH * CdGraphicsRenderer.HEIGHT];

        // Channel 4: the upper bits of the first symbol are 01
        renderer.ProcessPack(Pack(TILE_BLOCK_NORMAL, 0x10 | 3, 7, 1, 1, 0x3F, 0x3F, 0x3F, 0x3F, 0x3F, 0x3F, 0x3F,
                                  0x3F, 0x3F, 0x3F, 0x3F, 0x3F));
        renderer.GetFrame(frame);
        frame[At(6, 12)].Should().Be(0);

        // Channel 1: the upper bits of the second symbol are 01
        renderer.ProcessPack(Pack(TILE_BLOCK_NORMAL, 3, 0x10 | 7, 1, 1, 0x3F, 0x3F, 0x3F, 0x3F, 0x3F, 0x3F, 0x3F,
                                  0x3F, 0x3F, 0x3F, 0x3F, 0x3F));
        renderer.GetFrame(frame);
        frame[At(6, 12)].Should().Be(7);
    }

    [Test]
    public void DrawsUncorrectablePacksOnlyWithValidInstruction()
    {
        var renderer = new CdGraphicsRenderer();
        var frame    = new byte[CdGraphicsRenderer.WIDTH * CdGraphicsRenderer.HEIGHT];

        byte[] pack = Pack(MEMORY_PRESET, 4);
        pack[10] ^= 1;
        renderer.ProcessPack(pack);
        renderer.GetFrame(frame);

        renderer.BadPacks.Should().Be(1);
        frame[At(100, 100)].Should().Be(4);

        pack    =  Pack(MEMORY_PRESET, 6);
        pack[1] ^= 1;
        renderer.ProcessPack(pack);
        renderer.GetFrame(frame);

        renderer.BadPacks.Should().Be(2);
        frame[At(100, 100)].Should().Be(4);
    }

    /// <summary>Builds a CD+EG pack with correct parity</summary>
    static byte[] ExtendedPack(byte instruction, params byte[] data)
    {
        byte[] pack = Pack(instruction, data);
        pack[0] = CdGraphics.MODE_EXTENDED_GRAPHICS;
        CdGraphics.ComputeParity(pack);

        return pack;
    }

    [Test]
    public void RendersExtended256Colours()
    {
        var renderer = new CdGraphicsRenderer();
        var frame    = new byte[CdGraphicsRenderer.WIDTH * CdGraphicsRenderer.HEIGHT];
        var palette  = new byte[CdGraphicsRenderer.PALETTE_COLORS * 3];

        // Upper bits of colours 16-23 (instruction 18): colour 18 full red, lower bits of colours 16-31
        // (instruction 49): colour 18 red lower bits set
        var upper = new byte[16];
        upper[4] = 0x0F << 2;
        var lower = new byte[16];
        lower[2] = 0x30;

        renderer.ProcessPack(ExtendedPack(MEMORY_CONTROL, 0x03));
        renderer.ProcessPack(ExtendedPack(18, upper));
        renderer.ProcessPack(ExtendedPack(49, lower));

        // Not active until the next memory control
        renderer.GetPalette(palette);
        palette[18 * 3].Should().Be(0);

        renderer.ProcessPack(ExtendedPack(MEMORY_CONTROL, 0x03));
        renderer.GetPalette(palette);
        palette[18 * 3].Should().Be(255);
        palette[18 * 3 + 1].Should().Be(0);

        // Font in the primary memory gives the lower 4 bits, additional font in the secondary one the upper
        renderer.ProcessPack(Pack(TILE_BLOCK_NORMAL, 0, 2, 1, 1, 0x3F, 0x3F, 0x3F, 0x3F, 0x3F, 0x3F, 0x3F, 0x3F,
                                  0x3F, 0x3F, 0x3F, 0x3F));
        renderer.ProcessPack(ExtendedPack(WRITE_ADDITIONAL, 0, 1, 1, 1, 0x3F, 0x3F, 0x3F, 0x3F, 0x3F, 0x3F, 0x3F,
                                          0x3F, 0x3F, 0x3F, 0x3F, 0x3F));
        renderer.GetFrame(frame);

        renderer.Extended.Should().BeTrue();
        frame[At(6, 12)].Should().Be(18);
    }

    [Test]
    public void MixesExtendedPlanes()
    {
        var renderer = new CdGraphicsRenderer();
        var palette  = new byte[CdGraphicsRenderer.PALETTE_COLORS * 3];

        // Colour 1 red 8 in the primary table, red 9 in the secondary one
        var clut = new byte[16];
        clut[2] = 8 << 2;

        // Display mix, work on primary
        renderer.ProcessPack(ExtendedPack(MEMORY_CONTROL, 0x0D));
        renderer.ProcessPack(Pack(LOAD_CLUT_LOW, clut));

        // Display mix, work on secondary
        clut[2] = 9 << 2;
        renderer.ProcessPack(ExtendedPack(MEMORY_CONTROL, 0x0E));
        renderer.ProcessPack(Pack(LOAD_CLUT_LOW, clut));

        renderer.GetPalette(palette);

        palette[0x01 * 3].Should().Be(8 * 17);
        palette[0x10 * 3].Should().Be(9 * 17);
        palette[0x11 * 3].Should().Be(255, "the sum saturates");
    }
}