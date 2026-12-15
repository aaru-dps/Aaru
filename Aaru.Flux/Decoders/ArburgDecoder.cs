// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : ArburgDecoder.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Flux decoding.
//
// --[ Description ] ----------------------------------------------------------
//
//     Decodes the data and system tracks of Arburg disks.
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
using System.Linq;
using Aaru.CommonTypes.Enums;
using Aaru.Flux.Recovery;

namespace Aaru.Flux.Decoders;

/// <summary>
///     Decodes the tracks of the disks of Arburg's injection moulding machine controllers (Multronic, Hydronica): one
///     block a track, with no address. A run of zero bits, a byte of ones, the block and its checksum (the 16-bit sum
///     of the block's bytes, low byte first); the rest of the track repeats the checksum's high byte. Bytes are
///     recorded least significant bit first. Data tracks hold 2558 bytes in FM of 4 µs cells; system tracks hold 3838
///     bytes in a code of Arburg's own. The sector kept is the block with its checksum, 2560 or 3840 bytes, as HxC
///     Floppy Emulator's raw Arburg images keep it. Layout from the facts of HxC Floppy Emulator's Arburg track format,
///     checked against the Gotek fixtures DSKA0007 and DSKA0008, their HFE images and flux.
/// </summary>
public abstract class ArburgDecoder : SectorScanDecoder
{
    /// <summary>
    ///     Zero bits that must come before the byte of ones for it to start a block: the gap has some 3600
    /// </summary>
    const int MIN_GAP_BITS = 64;

    /// <summary>Cells of the field kept before the byte of ones: 16 zero bits</summary>
    const int LEAD_CELLS = 32;

    /// <summary>Bytes of the block, its checksum included</summary>
    protected abstract int BlockBytes { get; }

    /// <inheritdoc />
    /// <remarks>A 16-bit sum, which errors that cancel out pass: taken as weak as an 8-bit check</remarks>
    public override CheckStrength Strength => CheckStrength.Bits8;

    /// <inheritdoc />
    protected override bool HasSizeCode => false;

    /// <summary>The cell the first bit at or after a cell starts at</summary>
    /// <param name="cells">The cells</param>
    /// <param name="cell">The cell</param>
    /// <returns>The cell</returns>
    protected abstract long Align(Cells cells, long cell);

    /// <summary>The bit that starts at a cell</summary>
    /// <param name="cells">The cells</param>
    /// <param name="cell">Cell the bit starts at</param>
    /// <param name="one">Whether it is a one</param>
    /// <param name="valid">Whether its cells are in the code</param>
    /// <returns>Cells it takes</returns>
    protected abstract int Step(Cells cells, long cell, out bool one, out bool valid);

    /// <summary>Whether a block checks: the 16-bit sum of its bytes but the last two is them, low byte first</summary>
    /// <param name="block">The block, its checksum included</param>
    /// <returns><c>true</c> if it checks</returns>
    public static bool Check(byte[] block)
    {
        if(block is null || block.Length < 2) return false;

        ushort sum = Sum(block.AsSpan(0, block.Length - 2));

        return block[^2] == (byte)sum && block[^1] == sum >> 8;
    }

    /// <summary>The 16-bit sum of bytes</summary>
    /// <param name="bytes">The bytes</param>
    /// <returns>Their sum</returns>
    public static ushort Sum(ReadOnlySpan<byte> bytes)
    {
        int sum = 0;

        foreach(byte b in bytes) sum += b;

        return (ushort)sum;
    }

    /// <summary>Bytes from the cell their first bit starts at, least significant bit first</summary>
    byte[] ReadBlock(Cells cells, long cell, int count, out long next)
    {
        byte[] bytes = new byte[count];

        for(int b = 0; b < count; b++)
        {
            int value = 0;

            for(int i = 0; i < 8; i++)
            {
                cell += Step(cells, cell, out bool one, out _);

                if(one) value |= 1 << i;
            }

            bytes[b] = (byte)value;
        }

        next = cell;

        return bytes;
    }

    /// <inheritdoc />
    protected override IEnumerable<Found> Scan(Cells cells)
    {
        // Past the end by a gap, so a gap written across the index is counted whole
        long end = cells.Length + (MIN_GAP_BITS + 16) * 4L;

        List<(long at, int zeros, long data, byte[] block, long next)> candidates = [];

        int  zeros = 0;
        int  ones  = 0;
        long first = 0;
        long cell  = Align(cells, 0);

        while(cell < end)
        {
            int run = Step(cells, cell, out bool one, out bool valid);

            if(!valid)
            {
                zeros = 0;
                ones  = 0;
                cell  = Align(cells, cell + 1);

                continue;
            }

            cell += run;

            if(!one)
            {
                zeros = ones > 0 ? 1 : zeros + 1;
                ones  = 0;

                continue;
            }

            if(ones == 0) first = cell - run;

            ones++;

            if(ones != 8 || zeros < MIN_GAP_BITS) continue;

            // Found past the end, it is the one at the start of the track, its gap across the index
            long shift = first >= cells.Length ? cells.Length : 0;

            if(candidates.All(c => c.at != first - shift))
            {
                byte[] block = ReadBlock(cells, cell - shift, BlockBytes, out long next);

                candidates.Add((first - shift, zeros, cell - shift, block, next));
            }

            zeros = 0;
        }

        if(candidates.Count == 0) yield break;

        // One block a track: the first that checks, as a block may hold zeros and a byte of ones too; if none does,
        // the one after the longest run of zeros, which is the gap's
        (long at, int zeros, long data, byte[] block, long next) chosen =
            candidates.OrderBy(static c => c.at).FirstOrDefault(static c => Check(c.block));

        if(chosen.block is null) chosen = candidates.MaxBy(static c => c.zeros);

        int byteCells = (int)Math.Ceiling((double)(chosen.next - chosen.data) / chosen.block.Length);

        yield return new Found(HardSectorDecoder.NO_CYLINDER, HardSectorDecoder.NO_HEAD, 1, SizeCodeOf(BlockBytes),
                               0xFF, -1, Math.Max(0, chosen.at - LEAD_CELLS), chosen.data, Math.Max(1, byteCells),
                               chosen.block, Check(chosen.block));
    }

    /// <inheritdoc />
    public override byte[] ReadField(byte[] bits, uint length, RecoverableField field, long available = 0) =>
        ReadBlock(new Cells(bits, length, available), field.DataCell, field.Bytes.Length, out _);

    /// <inheritdoc />
    public override bool Verify(RecoverableField field, byte[] bytes) => Check(bytes);

    /// <inheritdoc />
    public override (int Offset, int Length) DataRange(RecoverableField field) => (0, field.Bytes.Length);

    /// <inheritdoc />
    public override FloppySectorFlags SectorFlags(RecoverableField field) =>
        FloppySectorFlags.NoIdField | FloppySectorFlags.NoSizeCode;
}

/// <summary>
///     Decodes Arburg data tracks: FM, a clock cell and a data cell a bit, 2558 bytes and their checksum a track
/// </summary>
public sealed class ArburgDataDecoder : ArburgDecoder
{
    /// <summary>Bytes of a data track's block, its checksum included</summary>
    public const int BLOCK_BYTES = 0xA00;

    /// <inheritdoc />
    public override FloppyEncoding[] Encodings => [FloppyEncoding.ArburgData];

    /// <inheritdoc />
    public override CellCode Code => CellCode.Fm;

    /// <inheritdoc />
    protected override FloppyEncoding Encoding => FloppyEncoding.ArburgData;

    /// <inheritdoc />
    protected override int BlockBytes => BLOCK_BYTES;

    /// <inheritdoc />
    protected override bool ReadsDoubledCells => true;

    /// <inheritdoc />
    protected override long Align(Cells cells, long cell)
    {
        long end = cells.Length * 2L;

        while(cell < end && !cells[cell]) cell++;

        return cell < end ? cell : long.MaxValue;
    }

    /// <inheritdoc />
    protected override int Step(Cells cells, long cell, out bool one, out bool valid)
    {
        valid = cells[cell];
        one   = cells[cell + 1];

        return 2;
    }
}

/// <summary>
///     Decodes Arburg system tracks, 3838 bytes and their checksum a track, in Arburg's own code: a zero is a
///     transition after two cells, a one after three, the cells being 2 µs. A run of zeros is then as long in time as
///     FM's at 4 µs.
/// </summary>
public sealed class ArburgSystemDecoder : ArburgDecoder
{
    /// <summary>Bytes of a system track's block, its checksum included</summary>
    public const int BLOCK_BYTES = 0xF00;

    /// <summary>Runs of two and three cells, a family of MFM's as the histogram of intervals tells it</summary>
    static readonly CellCode _code = new(EncodingFamily.Mfm, [2, 3], [1, 4]);

    /// <inheritdoc />
    public override FloppyEncoding[] Encodings => [FloppyEncoding.ArburgSys];

    /// <inheritdoc />
    public override CellCode Code => _code;

    /// <inheritdoc />
    protected override FloppyEncoding Encoding => FloppyEncoding.ArburgSys;

    /// <inheritdoc />
    protected override int BlockBytes => BLOCK_BYTES;

    /// <inheritdoc />
    protected override long Align(Cells cells, long cell)
    {
        long end = cells.Length * 2L;

        while(cell < end && !cells[cell]) cell++;

        return cell < end ? cell + 1 : long.MaxValue;
    }

    /// <inheritdoc />
    protected override int Step(Cells cells, long cell, out bool one, out bool valid)
    {
        int run = 1;

        while(run < 5 && !cells[cell + run - 1]) run++;

        one   = run >= 3;
        valid = run is 2 or 3;

        return run;
    }
}