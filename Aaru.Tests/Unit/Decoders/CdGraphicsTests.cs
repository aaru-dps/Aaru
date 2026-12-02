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
    const int LOAD_CLUT_LOW     = 30;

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

        // Three errors are beyond the code, either reported or miscorrected, never silently valid as received
        bool corrected = CdGraphics.CorrectPack(pack);

        if(corrected) CdGraphics.CheckPParity(pack).Should().BeTrue();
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
    }

    [Test]
    public void RendersMemoryPresetAndPalette()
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
        frame.Should().AllBeEquivalentTo((byte)5);
        palette[15].Should().Be(255);
        palette[16].Should().Be(0);
        palette[17].Should().Be(0);
    }

    [Test]
    public void RendersTileBlocks()
    {
        var renderer = new CdGraphicsRenderer();
        var frame    = new byte[CdGraphicsRenderer.WIDTH * CdGraphicsRenderer.HEIGHT];

        // Row 1, column 2, first line has its leftmost pixel set
        byte[] data = [3, 7, 1, 2, 0x20, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x3F];
        renderer.ProcessPack(Pack(TILE_BLOCK_NORMAL, data));
        renderer.GetFrame(frame);

        frame[(12 * CdGraphicsRenderer.WIDTH) + 12].Should().Be(7);
        frame[(12 * CdGraphicsRenderer.WIDTH) + 13].Should().Be(3);
        frame[(23 * CdGraphicsRenderer.WIDTH) + 17].Should().Be(7);
        frame[0].Should().Be(0);

        // XOR with the same tile clears the set pixel and the background
        renderer.ProcessPack(Pack(TILE_BLOCK_XOR, data));
        renderer.GetFrame(frame);

        frame[(12 * CdGraphicsRenderer.WIDTH) + 12].Should().Be(0);
        frame[(12 * CdGraphicsRenderer.WIDTH) + 13].Should().Be(0);
    }

    [Test]
    public void ScrollsWithCopy()
    {
        var renderer = new CdGraphicsRenderer();
        var frame    = new byte[CdGraphicsRenderer.WIDTH * CdGraphicsRenderer.HEIGHT];

        byte[] data = [0, 9, 1, 1, 0x3F, 0x3F, 0x3F, 0x3F, 0x3F, 0x3F, 0x3F, 0x3F, 0x3F, 0x3F, 0x3F, 0x3F];
        renderer.ProcessPack(Pack(TILE_BLOCK_NORMAL, data));

        // Scroll one tile to the right
        renderer.ProcessPack(Pack(SCROLL_COPY, 0, 0x10, 0));
        renderer.GetFrame(frame);

        frame[(12 * CdGraphicsRenderer.WIDTH) + 6].Should().Be(0);
        frame[(12 * CdGraphicsRenderer.WIDTH) + 12].Should().Be(9);
        frame[(12 * CdGraphicsRenderer.WIDTH) + 17].Should().Be(9);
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
        frame[0].Should().Be(4);

        pack    =  Pack(MEMORY_PRESET, 6);
        pack[1] ^= 1;
        renderer.ProcessPack(pack);
        renderer.GetFrame(frame);

        renderer.BadPacks.Should().Be(2);
        frame[0].Should().Be(4);
    }
}