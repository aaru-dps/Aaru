// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Generator.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disc image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Builds the cells of IPF tracks from their descriptions.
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
using System.Diagnostics.CodeAnalysis;
using Aaru.CommonTypes.Enums;
using Aaru.Helpers;
using Aaru.Logging;

namespace Aaru.Images;

[SuppressMessage("ReSharper", "UnusedType.Global")]
public sealed partial class IPF
{
    /// <summary>Most cells of a track this reader builds: far more than any floppy holds</summary>
    const long MAX_TRACK_CELLS = 16 * 1024 * 1024;

    /// <summary>
    ///     Builds the cells of one revolution of a track from its description: its blocks are written one after the
    ///     other from the start bit, wrapping at the end of the revolution, each one its data stream then its gap
    ///     filled from its gap streams.
    /// </summary>
    /// <param name="record">The IMGE record of the track</param>
    /// <param name="area">The data area of its DATA chunk</param>
    /// <param name="encoderType">INFO encoder: <see cref="ENCODER_CAPS" /> or <see cref="ENCODER_SPS" /></param>
    /// <param name="bits">The cells, most significant bit first, the index at cell 0</param>
    /// <param name="length">Number of cells</param>
    /// <param name="weak">Weak mask, null if no cell is weak</param>
    /// <param name="splice">Cell where the forward and backward fills of the last gap meet, -1 if they do not</param>
    /// <param name="densityMap">Cell width per 8 cells in thousandths of the nominal, null if all nominal</param>
    /// <returns>Error number</returns>
    static ErrorNumber GenerateTrack(ImageRecord record, byte[] area, uint encoderType, out byte[] bits,
                                     out uint length, out byte[] weak, out long splice, out int[] densityMap)
    {
        bits       = null;
        length     = 0;
        weak       = null;
        splice     = -1;
        densityMap = null;

        if(record.blockCount == 0 || area is null || (long)record.blockCount * BLOCK_DESCRIPTOR_SIZE > area.Length)
        {
            AaruLogging.Debug(MODULE_NAME, "Track has no blocks or its data area cannot hold its block descriptors");

            return ErrorNumber.InvalidArgument;
        }

        int               count  = (int)record.blockCount;
        BlockDescriptor[] blocks = new BlockDescriptor[count];
        uint[]            gaps   = new uint[count];
        long              total  = 0;

        for(int i = 0; i < count; i++)
        {
            blocks[i] = Marshal.ByteArrayToStructureBigEndian<BlockDescriptor>(area, i * BLOCK_DESCRIPTOR_SIZE,
                                                                               BLOCK_DESCRIPTOR_SIZE);

            // The CAPS encoder stores rounded sizes in place of the gap stream offset and cell type, and no flags
            if(encoderType == ENCODER_CAPS)
            {
                blocks[i].gapOffset = 0;
                blocks[i].cellType  = 1;
                blocks[i].flags     = BlockFlags.None;
            }

            if(blocks[i].encoder != BlockEncoder.Mfm && blocks[i].encoder != BlockEncoder.Raw)
            {
                AaruLogging.Debug(MODULE_NAME, "Block {0} has unknown encoder {1}", i, (uint)blocks[i].encoder);

                return ErrorNumber.NotSupported;
            }

            gaps[i] =  blocks[i].gapCells < MINIMUM_GAP ? 0 : blocks[i].gapCells;
            total   += blocks[i].dataCells + (long)gaps[i];
        }

        if(total == 0 || total > MAX_TRACK_CELLS)
        {
            AaruLogging.Debug(MODULE_NAME, "Track has {0} cells", total);

            return ErrorNumber.InvalidArgument;
        }

        // The track keeps the exact number of cells its blocks describe: nothing is added to round it to bytes
        int    cells    = (int)total;
        long   start    = record.startBit % cells;
        byte[] buffer   = new byte[(cells + 7) / 8];
        byte[] mask     = null;
        long   position = start;

        List<(long start, bool mfm)> blockStarts = [];

        for(int n = 0; n < count; n++)
        {
            BlockDescriptor           block     = blocks[n];
            List<byte>                generated = [];
            List<(int start, int length)> weakAreas = [];
            bool                      firstMfm  = false;
            bool                      isLast    = n == count - 1;

            if(block.dataCells > 0)
            {
                ErrorNumber errno = GenerateData(area, block, generated, weakAreas, out firstMfm);

                if(errno != ErrorNumber.NoError)
                {
                    AaruLogging.Debug(MODULE_NAME, "Data stream of block {0} is invalid", n);

                    return errno;
                }
            }

            if(gaps[n] > 0)
            {
                // A block with no data starts with its gap
                if(block.dataCells == 0) firstMfm = block.encoder == BlockEncoder.Mfm;

                ErrorNumber errno = FillGap(area, blocks, n, gaps[n], position + block.dataCells, cells, isLast,
                                            generated, out long split);

                if(errno != ErrorNumber.NoError)
                {
                    AaruLogging.Debug(MODULE_NAME, "Gap of block {0} is invalid", n);

                    return errno;
                }

                if(isLast && split >= 0) splice = (position + block.dataCells + split) % cells;
            }

            blockStarts.Add((position, firstMfm));

            for(int c = 0; c < generated.Count; c++)
            {
                if(generated[c] == 0) continue;

                long at = (position + c) % cells;
                buffer[at / 8] |= (byte)(0x80 >> (int)(at % 8));
            }

            foreach((int weakStart, int weakLength) in weakAreas)
            {
                mask ??= new byte[buffer.Length];

                for(int c = 0; c < weakLength; c++)
                {
                    long at = (position + weakStart + c) % cells;
                    mask[at / 8] |= (byte)(0x80 >> (int)(at % 8));
                }
            }

            position += generated.Count;
        }

        if(position - start != cells) return ErrorNumber.InvalidArgument;

        // Each block was encoded as if the cell before it were 0: where it is 1, the first clock is cleared
        foreach((long blockStart, bool mfm) in blockStarts)
        {
            if(!mfm) continue;

            long first    = blockStart % cells;
            long previous = (first + cells - 1) % cells;

            if((buffer[previous / 8] & 0x80 >> (int)(previous % 8)) != 0)
                buffer[first / 8] &= (byte)~(0x80 >> (int)(first % 8));
        }

        bits       = buffer;
        length     = (uint)cells;
        weak       = mask;
        densityMap = DensityMap(record.density, blocks, gaps, start, cells);

        return ErrorNumber.NoError;
    }

    /// <summary>Reads the head of a stream element: its type and size</summary>
    static bool ReadElementHead(byte[] area, ref int position, out byte type, out ulong size)
    {
        type = 0;
        size = 0;

        if(position < 0 || position >= area.Length) return false;

        byte head  = area[position++];
        int  width = head >> 5;
        type = (byte)(head & 0x1F);

        if(position + width > area.Length) return false;

        for(int i = 0; i < width; i++) size = size << 8 | area[position++];

        return true;
    }

    /// <summary>Appends a data bit MFM-encoded: a clock cell, set only between two zeros, then the bit</summary>
    static void AddMfm(List<byte> cells, ref int previous, int bit)
    {
        cells.Add((byte)(previous == 0 && bit == 0 ? 1 : 0));
        cells.Add((byte)bit);
        previous = bit;
    }

    /// <summary>Bit of a sample, most significant first</summary>
    static int SampleBit(byte[] area, int offset, long bit)
    {
        return area[offset + (int)(bit / 8)] >> (int)(7 - bit % 8) & 1;
    }

    /// <summary>Generates the cells of a block's data stream, cut to its data cells</summary>
    /// <param name="area">The data area</param>
    /// <param name="block">The block</param>
    /// <param name="cells">Receives the cells</param>
    /// <param name="weakAreas">Receives the weak areas, from the start of the block</param>
    /// <param name="firstMfm">Whether the first cells written are MFM-encoded</param>
    static ErrorNumber GenerateData(byte[] area, BlockDescriptor block, List<byte> cells,
                                    List<(int start, int length)> weakAreas, out bool firstMfm)
    {
        firstMfm = false;

        bool raw      = block.encoder == BlockEncoder.Raw;
        bool inBits   = !raw && (block.flags & BlockFlags.DataInBits) != 0;
        int  position = (int)Math.Min(block.dataOffset, int.MaxValue);
        int  previous = 0;

        while(cells.Count < block.dataCells)
        {
            if(!ReadElementHead(area, ref position, out byte type, out ulong size)) return ErrorNumber.InvalidArgument;

            // The stream ended before giving the block its cells
            if(type == (byte)DataElement.End) return ErrorNumber.InvalidArgument;

            ulong sizeInBits = inBits ? size : size * 8;

            if(sizeInBits > MAX_TRACK_CELLS) return ErrorNumber.InvalidArgument;

            long dataBits = (long)sizeInBits;

            if(raw)
            {
                if(type != (byte)DataElement.Raw || dataBits == 0) return ErrorNumber.InvalidArgument;
            }
            else
            {
                switch((DataElement)type)
                {
                    case DataElement.Mark or DataElement.Data or DataElement.Gap when dataBits == 0:
                    case DataElement.Raw:
                        return ErrorNumber.InvalidArgument;
                    case DataElement.Mark or DataElement.Data or DataElement.Gap or DataElement.Weak:
                        break;
                    default:
                        return ErrorNumber.InvalidArgument;
                }
            }

            if(cells.Count == 0 && dataBits > 0)
                firstMfm = type is (byte)DataElement.Data or (byte)DataElement.Gap;

            if(type == (byte)DataElement.Weak)
            {
                // No sample: the cells are random on every read. They are written as zeros and kept in the mask.
                long weakCells = dataBits * 2;
                weakAreas.Add((cells.Count, (int)weakCells));

                for(long c = 0; c < weakCells; c++) cells.Add(0);

                previous = 0;

                continue;
            }

            int sampleBytes = (int)((dataBits + 7) / 8);

            if(position + sampleBytes > area.Length) return ErrorNumber.InvalidArgument;

            if(type is (byte)DataElement.Mark or (byte)DataElement.Raw)
            {
                for(long b = 0; b < dataBits; b++)
                {
                    previous = SampleBit(area, position, b);
                    cells.Add((byte)previous);
                }
            }
            else
            {
                for(long b = 0; b < dataBits; b++) AddMfm(cells, ref previous, SampleBit(area, position, b));
            }

            position += sampleBytes;
        }

        if(cells.Count > block.dataCells) cells.RemoveRange((int)block.dataCells, cells.Count - (int)block.dataCells);

        return ErrorNumber.NoError;
    }

    /// <summary>Reads a gap stream up to its end element</summary>
    /// <returns><c>false</c> if the stream is invalid</returns>
    static bool ReadGapStream(byte[] area, ref int position, List<GapSample> samples)
    {
        long length = -1;

        while(true)
        {
            if(!ReadElementHead(area, ref position, out byte type, out ulong size)) return false;

            switch((GapElement)type)
            {
                case GapElement.End:
                    return size == 0;
                case GapElement.Length:
                    if(size > MAX_TRACK_CELLS) return false;

                    length = (long)size;

                    break;
                case GapElement.Sample:
                {
                    if(size == 0 || size > MAX_TRACK_CELLS) return false;

                    int bytes = (int)((size + 7) / 8);

                    if(position + bytes > area.Length) return false;

                    byte[] pattern = new byte[bytes];
                    Array.Copy(area, position, pattern, 0, bytes);
                    position += bytes;

                    samples.Add(new GapSample
                    {
                        LengthBits  = length,
                        PatternBits = (int)size,
                        Pattern     = pattern
                    });

                    length = -1;

                    break;
                }
                default:
                    return false;
            }
        }
    }

    /// <summary>What a gap stream gives: its cells written once, the element it repeats and by how much</summary>
    /// <returns><c>false</c> if several elements have no length, or that element is not the loop element</returns>
    static bool ShapeStream(List<GapSample> samples, bool forward, int factor, out long fixedCells, out int loop,
                            out long loopUnit, out bool trueLoop)
    {
        fixedCells = 0;
        loop       = forward ? samples.Count - 1 : 0;
        loopUnit   = 0;
        trueLoop   = false;

        if(samples.Count == 0) return true;

        for(int i = 0; i < samples.Count; i++)
        {
            GapSample sample = samples[i];

            fixedCells += (sample.LengthBits >= 0 ? sample.LengthBits : sample.PatternBits) * factor;

            if(sample.LengthBits >= 0) continue;

            // Only one element may lack a length: the last of a forward stream, the first of a backward one
            if(trueLoop || i != loop) return false;

            trueLoop = true;
        }

        loopUnit = (long)samples[loop].PatternBits * factor;

        return true;
    }

    /// <summary>Encodes a gap stream with its loop element repeated some extra times</summary>
    static List<byte> RenderStream(List<GapSample> samples, int loop, long extra, int factor, int previous)
    {
        List<byte> cells = [];

        for(int i = 0; i < samples.Count; i++)
        {
            GapSample sample = samples[i];
            long      bits   = (sample.LengthBits >= 0 ? sample.LengthBits : sample.PatternBits) +
                               (i == loop ? extra * sample.PatternBits : 0);

            for(long b = 0; b < bits; b++)
            {
                int bit = SampleBit(sample.Pattern, 0, b % sample.PatternBits);

                if(factor == 2)
                    AddMfm(cells, ref previous, bit);
                else
                {
                    cells.Add((byte)bit);
                    previous = bit;
                }
            }
        }

        return cells;
    }

    /// <summary>
    ///     Writes a gap stream to exactly <paramref name="target" /> cells: a forward stream from its start, cut at the
    ///     end; a backward stream so that it ends at the end of the gap, its leading cells dropped. Either repeats its
    ///     loop element as many times as it needs to grow.
    /// </summary>
    static bool SizeStream(List<GapSample> samples, int loop, long fixedCells, long loopUnit, long target, int factor,
                           bool forward, List<byte> output)
    {
        if(target <= 0) return true;

        long extra = 0;

        if(fixedCells < target)
        {
            if(loopUnit == 0) return false;

            extra = (target - fixedCells + loopUnit - 1) / loopUnit;
        }

        int        previous = output.Count > 0 ? output[^1] : 0;
        List<byte> rendered = RenderStream(samples, loop, extra, factor, previous);

        if(forward)
            output.AddRange(rendered.GetRange(0, (int)target));
        else
            output.AddRange(rendered.GetRange(rendered.Count - (int)target, (int)target));

        return true;
    }

    /// <summary>Fills the gap of a block from its forward and backward gap streams</summary>
    /// <param name="area">The data area</param>
    /// <param name="blocks">All the blocks of the track</param>
    /// <param name="n">The block</param>
    /// <param name="gap">Cells of the gap</param>
    /// <param name="gapStart">Cell where the gap starts, counted from the index without wrapping</param>
    /// <param name="trackCells">Cells of the track</param>
    /// <param name="isLast">Whether it is the gap of the last block</param>
    /// <param name="cells">The block's cells, the gap is appended</param>
    /// <param name="split">Cells of the gap before the backward stream, -1 if only one stream fills it</param>
    static ErrorNumber FillGap(byte[] area, BlockDescriptor[] blocks, int n, long gap, long gapStart, long trackCells,
                               bool isLast, List<byte> cells, out long split)
    {
        split = -1;

        BlockDescriptor block    = blocks[n];
        int             factor   = block.encoder == BlockEncoder.Mfm ? 2 : 1;
        List<GapSample> forward  = null;
        List<GapSample> backward = null;
        bool            hasF     = (block.flags & BlockFlags.ForwardGap)  != 0;
        bool            hasB     = (block.flags & BlockFlags.BackwardGap) != 0;

        if(!hasF && !hasB)
        {
            // Without gap streams both are a loop of the gap value
            GapSample synthetic = new()
            {
                LengthBits  = -1,
                PatternBits = 8,
                Pattern     = [(byte)block.gapValue]
            };

            forward  = [synthetic];
            backward = [synthetic];
        }
        else
        {
            int position = (int)Math.Min(block.gapOffset, int.MaxValue);

            if(hasF)
            {
                forward = [];

                if(!ReadGapStream(area, ref position, forward)) return ErrorNumber.InvalidArgument;
            }

            if(hasB)
            {
                backward = [];

                if(!ReadGapStream(area, ref position, backward)) return ErrorNumber.InvalidArgument;
            }
        }

        long fFixed = 0, bFixed = 0, fUnit = 0, bUnit = 0;
        int  fLoop  = 0, bLoop  = 0;
        bool fTrue  = false, bTrue = false;

        if(forward != null && !ShapeStream(forward, true, factor, out fFixed, out fLoop, out fUnit, out fTrue))
            return ErrorNumber.InvalidArgument;

        if(backward != null && !ShapeStream(backward, false, factor, out bFixed, out bLoop, out bUnit, out bTrue))
            return ErrorNumber.InvalidArgument;

        bool fEnabled = forward  is { Count: > 0 } && fFixed > 0;
        bool bEnabled = backward is { Count: > 0 } && bFixed > 0;
        long fShare, bShare;

        if(!fEnabled && !bEnabled) return ErrorNumber.InvalidArgument;

        if(!bEnabled)
        {
            fShare = gap;
            bShare = 0;
        }
        else if(!fEnabled)
        {
            fShare = 0;
            bShare = gap;
        }
        else if(fTrue != bTrue)
        {
            // The stream without a true loop keeps its size, the other fills the rest
            if(fTrue)
            {
                bShare = Math.Min(bFixed, gap);
                fShare = gap - bShare;
            }
            else
            {
                fShare = Math.Min(fFixed, gap);
                bShare = gap - fShare;
            }
        }
        else if(fFixed + bFixed >= gap)
        {
            // Too long: half the excess comes off each
            long excess = fFixed + bFixed - gap;
            fShare = fFixed - excess / 2;
            bShare = bFixed - (excess - excess / 2);

            if(fShare < 0)
            {
                bShare += fShare;
                fShare =  0;
            }

            if(bShare < 0)
            {
                fShare += bShare;
                bShare =  0;
            }
        }
        else
        {
            // Too short: half the missing cells go to each, but the forward fill of the track gap ends at the index
            long missing = gap - fFixed - bFixed;
            long fAdd    = missing / 2;

            if(isLast && gapStart + fFixed <= trackCells && gapStart + gap >= trackCells)
                fAdd = trackCells - (gapStart + fFixed);

            long bAdd = missing - fAdd;

            if(fAdd > 0 && fUnit == 0)
            {
                bAdd += fAdd;
                fAdd =  0;
            }

            if(bAdd > 0 && bUnit == 0)
            {
                fAdd += bAdd;
                bAdd =  0;
            }

            fShare = fFixed + fAdd;
            bShare = bFixed + bAdd;
        }

        if(fShare + bShare != gap || fShare < 0 || bShare < 0) return ErrorNumber.InvalidArgument;

        int before = cells.Count;

        if(fEnabled && !SizeStream(forward, fLoop, fFixed, fUnit, fShare, factor, true, cells))
            return ErrorNumber.InvalidArgument;

        if(bEnabled && !SizeStream(backward, bLoop, bFixed, bUnit, bShare, factor, false, cells))
            return ErrorNumber.InvalidArgument;

        if(cells.Count - before != gap) return ErrorNumber.InvalidArgument;

        if(fEnabled && bEnabled) split = fShare;

        return ErrorNumber.NoError;
    }

    /// <summary>
    ///     The cell widths a density type gives a track, per 8 cells, in thousandths of the nominal cell. Regions are
    ///     placed by block, each block taking its data and gap rounded up to bytes, from the first block's byte.
    /// </summary>
    /// <returns>The map, null if every cell is nominal</returns>
    static int[] DensityMap(DensityType type, BlockDescriptor[] blocks, uint[] gaps, long start, int cells)
    {
        if(type is DensityType.Noise or DensityType.Automatic) return null;

        int   bytes    = (cells + 7) / 8;
        int[] map      = new int[bytes];
        int[] position = new int[blocks.Length];
        long  at       = start / 8;

        Array.Fill(map, NOMINAL_DENSITY);

        for(int i = 0; i < blocks.Length; i++)
        {
            position[i] =  (int)(at % bytes);
            at          += (blocks[i].dataCells + 7) / 8 + (gaps[i] + 7) / 8;
        }

        switch(type)
        {
            case DensityType.CopylockAmiga:
                SetDensity(map, blocks, gaps, position, 4, -55, true);
                SetDensity(map, blocks, gaps, position, 5, -5,  true);
                SetDensity(map, blocks, gaps, position, 6, 45,  true);

                break;
            case DensityType.CopylockAmigaNew:
                SetDensity(map, blocks, gaps, position, 0, -55, true);
                SetDensity(map, blocks, gaps, position, 1, -5,  true);
                SetDensity(map, blocks, gaps, position, 2, 45,  true);

                break;
            case DensityType.CopylockSt:
                SetDensity(map, blocks, gaps, position, 5, 50, false);

                break;
            case DensityType.SpeedlockAmiga:
                SetDensity(map, blocks, gaps, position, 1, 100,  false);
                SetDensity(map, blocks, gaps, position, 2, -100, false);

                break;
            case DensityType.SpeedlockAmigaOld:
                SetDensity(map, blocks, gaps, position, 1, 50, false);

                break;
            case DensityType.AdamBrierleyAmiga:
                SetDensity(map, blocks, gaps, position, 1, 100,  false);
                SetDensity(map, blocks, gaps, position, 2, 50,   false);
                SetDensity(map, blocks, gaps, position, 4, -50,  false);
                SetDensity(map, blocks, gaps, position, 5, -100, false);
                SetDensity(map, blocks, gaps, position, 6, -150, false);

                break;
            case DensityType.AdamBrierleyKeyAmiga:
            {
                uint key = blocks[0].gapValue;

                for(int n = 1; n < blocks.Length; n++)
                {
                    bool set = n - 1 < 32 && (key >> n - 1 & 1) != 0;
                    SetDensity(map, blocks, gaps, position, n, set ? -50 : 50, false);
                }

                break;
            }
        }

        return map;
    }

    /// <summary>Sets the density of a block's data, from the gap before it if asked, to nominal plus a change</summary>
    static void SetDensity(int[] map, BlockDescriptor[] blocks, uint[] gaps, int[] position, int block, int change,
                           bool fromPreviousGap)
    {
        if(block >= blocks.Length) return;

        long first = position[block];
        long count = (blocks[block].dataCells + 7) / 8;

        if(fromPreviousGap)
        {
            long previousGap = (gaps[(block + blocks.Length - 1) % blocks.Length] + 7) / 8;
            first -= previousGap;
            count += previousGap;
        }

        for(long i = 0; i < count; i++)
            map[(int)(((first + i) % map.Length + map.Length) % map.Length)] = NOMINAL_DENSITY + change;
    }
}