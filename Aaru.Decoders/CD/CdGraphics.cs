// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : CdGraphics.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Device structures decoders.
//
// --[ Description ] ----------------------------------------------------------
//
//     Decodes the packs stored in the R-W subchannels of a Compact Disc.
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
//     MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the GNU
//     Lesser General Public License for more details.
//
//     You should have received a copy of the GNU Lesser General Public
//     License along with this library; if not, see <http://www.gnu.org/licenses/>.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/

using System;

namespace Aaru.Decoders.CD;

/// <summary>Decodes the packs stored in the R-W subchannels of a Compact Disc (CD+G, CD+EG, CD+MIDI)</summary>
/// <remarks>
///     Each sector carries 96 subchannel symbols, that form 4 packs of 24 symbols. In the R-W channels the symbols of
///     each pack are interleaved over 8 packs and protected by two Reed-Solomon codes over GF(64): Q parity (symbols 2
///     and 3) over the mode and instruction, P parity (symbols 20 to 23) over the whole pack.
/// </remarks>
public static class CdGraphics
{
    /// <summary>Symbols in a pack</summary>
    public const int  PACK_SIZE              = 24;
    /// <summary>Packs in a sector</summary>
    public const int  PACKS_PER_SECTOR       = 4;
    /// <summary>Subchannel bytes in a sector</summary>
    public const int  SECTOR_SIZE            = PACK_SIZE * PACKS_PER_SECTOR;
    /// <summary>How many packs after a pack are needed to de-interleave it</summary>
    public const int  INTERLEAVE_DEPTH       = 7;
    /// <summary>Mode and item of line graphics packs</summary>
    public const byte MODE_LINE_GRAPHICS     = 0x08;
    /// <summary>Mode and item of TV graphics (CD+G) packs</summary>
    public const byte MODE_TV_GRAPHICS       = 0x09;
    /// <summary>Mode and item of extended TV graphics (CD+EG) packs</summary>
    public const byte MODE_EXTENDED_GRAPHICS = 0x0A;
    /// <summary>Mode and item of MIDI (CD+MIDI) packs, mode 3 item 0 in IEC 60908</summary>
    public const byte MODE_MIDI              = 0x18;
    /// <summary>Mode and item of user mode packs, mode 7 item 0 in IEC 60908</summary>
    public const byte MODE_USER              = 0x38;

    const int SYMBOL_MASK = 0x3F;

    static readonly byte[] _exp = new byte[126];
    static readonly byte[] _log = new byte[64];

    static CdGraphics()
    {
        // GF(64) with primitive polynomial x^6 + x + 1
        var x = 1;

        for(var i = 0; i < 63; i++)
        {
            _exp[i] =   (byte)x;
            _log[x] =   (byte)i;
            x       <<= 1;

            if((x & 0x40) != 0) x ^= 0x43;
        }

        for(var i = 63; i < 126; i++) _exp[i] = _exp[i - 63];
    }

    /// <summary>Checks which kind of packs are present in a sector of raw interleaved subchannel</summary>
    /// <remarks>The mode and item symbol is not delayed by the interleave, so this works on interleaved data.</remarks>
    /// <param name="subchannel">96 bytes of raw interleaved P-W subchannel</param>
    /// <param name="cdgPacket">Contains CD+G (line or TV graphics) packs</param>
    /// <param name="cdegPacket">Contains CD+EG packs</param>
    /// <param name="cdmidiPacket">Contains CD+MIDI packs</param>
    public static void DetectRwPackets(byte[]   subchannel, out bool cdgPacket, out bool cdegPacket,
                                       out bool cdmidiPacket)
    {
        cdgPacket    = false;
        cdegPacket   = false;
        cdmidiPacket = false;

        for(var pack = 0; pack < PACKS_PER_SECTOR; pack++)
        {
            switch(subchannel[pack * PACK_SIZE] & SYMBOL_MASK)
            {
                case MODE_LINE_GRAPHICS:
                case MODE_TV_GRAPHICS:
                    cdgPacket = true;

                    break;
                case MODE_EXTENDED_GRAPHICS:
                    cdegPacket = true;

                    break;
                case MODE_MIDI:
                    cdmidiPacket = true;

                    break;
            }
        }
    }

    /// <summary>De-interleaves the R-W symbols of raw interleaved P-W subchannel into packs</summary>
    /// <remarks>
    ///     Symbol <c>n</c> of pack <c>p</c> is taken from raw pack <c>p + n % 8</c>, then symbols 1 and 18, 2 and 5,
    ///     and 3 and 23 are swapped back. The P and Q bits are removed, so each output byte holds one 6-bit symbol, as
    ///     in a <c>.cdg</c> file.
    /// </remarks>
    /// <param name="raw">
    ///     Raw interleaved subchannel holding <paramref name="packs" /> packs plus the
    ///     <see cref="INTERLEAVE_DEPTH" /> packs that follow them. Missing following packs are taken as zero.
    /// </param>
    /// <param name="packs">How many packs to de-interleave</param>
    /// <param name="output">Receives <paramref name="packs" /> de-interleaved packs</param>
    public static void Deinterleave(ReadOnlySpan<byte> raw, int packs, Span<byte> output)
    {
        int rawPacks = raw.Length / PACK_SIZE;

        for(var pack = 0; pack < packs; pack++)
        {
            Span<byte> outPack = output.Slice(pack * PACK_SIZE, PACK_SIZE);

            for(var symbol = 0; symbol < PACK_SIZE; symbol++)
            {
                int source = pack + symbol % 8;

                outPack[symbol] = source < rawPacks ? (byte)(raw[source * PACK_SIZE + symbol] & SYMBOL_MASK) : (byte)0;
            }

            (outPack[1], outPack[18]) = (outPack[18], outPack[1]);
            (outPack[2], outPack[5])  = (outPack[5], outPack[2]);
            (outPack[3], outPack[23]) = (outPack[23], outPack[3]);
        }
    }

    /// <summary>Interleaves packs into raw R-W subchannel, the inverse of <see cref="Deinterleave" /></summary>
    /// <param name="packs">De-interleaved packs</param>
    /// <returns>Raw subchannel with the R-W symbols in the lower 6 bits, P and Q bits cleared</returns>
    public static byte[] Interleave(ReadOnlySpan<byte> packs)
    {
        int count = packs.Length / PACK_SIZE;
        var raw   = new byte[packs.Length];
        var pack  = new byte[PACK_SIZE];

        for(var p = 0; p < count; p++)
        {
            packs.Slice(p * PACK_SIZE, PACK_SIZE).CopyTo(pack);
            (pack[1], pack[18]) = (pack[18], pack[1]);
            (pack[2], pack[5])  = (pack[5], pack[2]);
            (pack[3], pack[23]) = (pack[23], pack[3]);

            for(var symbol = 0; symbol < PACK_SIZE; symbol++)
            {
                int target = p + symbol % 8;

                if(target < count) raw[target * PACK_SIZE + symbol] = pack[symbol];
            }
        }

        return raw;
    }

    /// <summary>Checks the P parity of a de-interleaved pack, that covers all of its symbols</summary>
    /// <param name="pack">De-interleaved pack</param>
    /// <returns><c>true</c> if the pack has no errors</returns>
    public static bool CheckPParity(ReadOnlySpan<byte> pack) => Syndromes(pack[..PACK_SIZE], 4);

    /// <summary>Checks the Q parity of a de-interleaved pack, that covers its mode and instruction</summary>
    /// <param name="pack">De-interleaved pack</param>
    /// <returns><c>true</c> if the mode and instruction have no errors</returns>
    public static bool CheckQParity(ReadOnlySpan<byte> pack) => Syndromes(pack[..4], 2);

    /// <summary>Checks both the P and Q parity of a de-interleaved pack</summary>
    /// <param name="pack">De-interleaved pack</param>
    /// <returns><c>true</c> if the pack has no errors</returns>
    public static bool CheckParity(ReadOnlySpan<byte> pack) => CheckPParity(pack) && CheckQParity(pack);

    /// <summary>Corrects up to two wrong symbols in a de-interleaved pack using its P parity</summary>
    /// <remarks>
    ///     A pack with more errors can be miscorrected into another valid P codeword. The Q parity, that is independent
    ///     from it, is checked afterwards to reject most of those, and the pack is then left as received.
    /// </remarks>
    /// <param name="pack">De-interleaved pack, corrected in place</param>
    /// <returns><c>true</c> if the pack had no errors or they were corrected, <c>false</c> if uncorrectable</returns>
    public static bool CorrectPack(Span<byte> pack)
    {
        Span<byte> syndromes = stackalloc byte[4];

        for(var k = 0; k < 4; k++) syndromes[k] = Syndrome(pack[..PACK_SIZE], k);

        if(syndromes[0] == 0 && syndromes[1] == 0 && syndromes[2] == 0 && syndromes[3] == 0) return CheckQParity(pack);

        // An error of value e at power p contributes e * α^(k * p) to syndrome k, where p = 23 - position
        for(var p = 0; p < PACK_SIZE; p++)
        {
            int e = syndromes[0];

            if(e == 0) break;

            if(Multiply(e, Power(p, 1)) != syndromes[1] ||
               Multiply(e, Power(p, 2)) != syndromes[2] ||
               Multiply(e, Power(p, 3)) != syndromes[3])
            {
                continue;
            }

            pack[PACK_SIZE - 1 - p] ^= (byte)e;

            if(CheckQParity(pack)) return true;

            pack[PACK_SIZE - 1 - p] ^= (byte)e;

            return false;
        }

        for(var p1 = 0; p1 < PACK_SIZE; p1++)
        {
            for(int p2 = p1 + 1; p2 < PACK_SIZE; p2++)
            {
                int x1 = _exp[p1];
                int x2 = _exp[p2];

                // S0 = e1 + e2, S1 = e1 * X1 + e2 * X2
                int e2 = Divide(syndromes[1] ^ Multiply(syndromes[0], x1), x1 ^ x2);
                int e1 = syndromes[0] ^ e2;

                if(e1 == 0 || e2 == 0) continue;

                if((Multiply(e1, Power(p1, 2)) ^ Multiply(e2, Power(p2, 2))) != syndromes[2] ||
                   (Multiply(e1, Power(p1, 3)) ^ Multiply(e2, Power(p2, 3))) != syndromes[3])
                {
                    continue;
                }

                pack[PACK_SIZE - 1 - p1] ^= (byte)e1;
                pack[PACK_SIZE - 1 - p2] ^= (byte)e2;

                if(CheckQParity(pack)) return true;

                pack[PACK_SIZE - 1 - p1] ^= (byte)e1;
                pack[PACK_SIZE - 1 - p2] ^= (byte)e2;

                return false;
            }
        }

        return false;
    }

    /// <summary>De-interleaves and corrects packs from raw interleaved P-W subchannel</summary>
    /// <remarks>
    ///     Packs that cannot be corrected are retried taking the symbols that come from sectors without any R-W data as
    ///     erasures, as some discs end their data without the symbols the interleave moves into the following sectors.
    ///     Up to 4 erasures can be filled from the P parity. Packs that still fail are left as de-interleaved.
    /// </remarks>
    /// <param name="raw">
    ///     Raw interleaved subchannel holding <paramref name="packs" /> packs plus the
    ///     <see cref="INTERLEAVE_DEPTH" /> packs that follow them, starting at a sector boundary
    /// </param>
    /// <param name="packs">How many packs to de-interleave</param>
    /// <param name="output">Receives <paramref name="packs" /> packs</param>
    public static void DeinterleaveAndCorrect(ReadOnlySpan<byte> raw, int packs, Span<byte> output)
    {
        Deinterleave(raw, packs, output);

        int sectors = (raw.Length + SECTOR_SIZE - 1) / SECTOR_SIZE;
        var empty   = new bool[sectors];

        for(var sector = 0; sector < sectors; sector++)
        {
            ReadOnlySpan<byte> data = raw[(sector * SECTOR_SIZE)..Math.Min(raw.Length, (sector + 1) * SECTOR_SIZE)];
            empty[sector] = true;

            foreach(byte symbol in data)
            {
                if((symbol & SYMBOL_MASK) == 0) continue;

                empty[sector] = false;

                break;
            }
        }

        Span<int> erasures = stackalloc int[PACK_SIZE];

        for(var pack = 0; pack < packs; pack++)
        {
            Span<byte> outPack = output.Slice(pack * PACK_SIZE, PACK_SIZE);

            if(CorrectPack(outPack)) continue;

            var count = 0;

            for(var symbol = 0; symbol < PACK_SIZE; symbol++)
            {
                // Position the symbol had before the swaps, that sets where it was interleaved to
                int original = symbol switch
                               {
                                   1  => 18,
                                   18 => 1,
                                   2  => 5,
                                   5  => 2,
                                   3  => 23,
                                   23 => 3,
                                   _  => symbol
                               };

                int sector = (pack + original % 8) / PACKS_PER_SECTOR;

                if(sector >= sectors || empty[sector]) erasures[count++] = symbol;
            }

            if(count is > 0 and <= 4) CorrectErasures(outPack, erasures[..count]);
        }
    }

    /// <summary>Fills erased symbols of a de-interleaved pack using its P parity</summary>
    /// <param name="pack">De-interleaved pack, corrected in place</param>
    /// <param name="erasures">Positions of up to 4 symbols known to be wrong</param>
    /// <returns><c>true</c> if the pack is valid afterwards, <c>false</c> if it was left as it was</returns>
    public static bool CorrectErasures(Span<byte> pack, ReadOnlySpan<int> erasures)
    {
        int count = erasures.Length;

        if(count is 0 or > 4) return false;

        // Solve sum(E_j * X_j^k) = S_k for k = 0 .. count - 1, where X_j = α^(23 - position)
        var matrix = new int[count, count + 1];

        for(var k = 0; k < count; k++)
        {
            for(var j = 0; j < count; j++) matrix[k, j] = Power(PACK_SIZE - 1 - erasures[j], k);

            matrix[k, count] = Syndrome(pack[..PACK_SIZE], k);
        }

        for(var column = 0; column < count; column++)
        {
            int pivot = column;

            while(pivot < count && matrix[pivot, column] == 0) pivot++;

            if(pivot == count) return false;

            for(var j = 0; j <= count; j++)
                (matrix[column, j], matrix[pivot, j]) = (matrix[pivot, j], matrix[column, j]);

            int inverse = Divide(1, matrix[column, column]);

            for(var j = 0; j <= count; j++) matrix[column, j] = Multiply(matrix[column, j], inverse);

            for(var row = 0; row < count; row++)
            {
                if(row == column || matrix[row, column] == 0) continue;

                int factor = matrix[row, column];

                for(var j = 0; j <= count; j++) matrix[row, j] ^= Multiply(factor, matrix[column, j]);
            }
        }

        Span<byte> original = stackalloc byte[PACK_SIZE];
        pack[..PACK_SIZE].CopyTo(original);

        for(var j = 0; j < count; j++) pack[erasures[j]] ^= (byte)matrix[j, count];

        // Remaining syndromes, and the Q parity, verify the result
        if(CheckParity(pack)) return true;

        original.CopyTo(pack);

        return false;
    }

    /// <summary>Computes the P and Q parity of a pack, for building test data</summary>
    /// <param name="pack">De-interleaved pack, its parity symbols are overwritten</param>
    public static void ComputeParity(Span<byte> pack)
    {
        Encode(pack[..4],         2);
        Encode(pack[..PACK_SIZE], 4);
    }

    /// <summary>Checks that the syndromes for roots α^0 to α^(n-1) are zero</summary>
    static bool Syndromes(ReadOnlySpan<byte> codeword, int roots)
    {
        for(var k = 0; k < roots; k++)
        {
            if(Syndrome(codeword, k) != 0) return false;
        }

        return true;
    }

    /// <summary>Evaluates the codeword at α^k, its first symbol being the highest degree</summary>
    static byte Syndrome(ReadOnlySpan<byte> codeword, int k)
    {
        var syndrome = 0;

        foreach(byte symbol in codeword) syndrome = Multiply(syndrome, _exp[k]) ^ (symbol & SYMBOL_MASK);

        return (byte)syndrome;
    }

    /// <summary>Computes (α^p)^k</summary>
    static int Power(int p, int k) => _exp[p * k % 63];

    static int Divide(int a, int b) => a == 0 ? 0 : _exp[(_log[a] + 63 - _log[b]) % 63];

    /// <summary>Systematic encoding with the generator whose roots are α^0 to α^(n-1)</summary>
    static void Encode(Span<byte> codeword, int roots)
    {
        // Generator polynomial coefficients, highest degree first
        var generator = new int[roots + 1];
        generator[0] = 1;

        for(var k = 0; k < roots; k++)
        {
            for(int i = k + 1; i > 0; i--) generator[i] ^= Multiply(generator[i - 1], _exp[k]);
        }

        int dataLength = codeword.Length - roots;
        var remainder  = new int[roots];

        for(var i = 0; i < dataLength; i++)
        {
            int feedback = (codeword[i] & SYMBOL_MASK) ^ remainder[0];

            for(var j = 0; j < roots - 1; j++) remainder[j] = remainder[j + 1] ^ Multiply(feedback, generator[j + 1]);

            remainder[roots - 1] = Multiply(feedback, generator[roots]);
        }

        for(var i = 0; i < roots; i++) codeword[dataLength + i] = (byte)remainder[i];
    }

    static int Multiply(int a, int b) => a == 0 || b == 0 ? 0 : _exp[_log[a] + _log[b]];
}