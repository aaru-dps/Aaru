// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FamicomDiskSide.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Reads the sides of Famicom Disk System disks as FDSStick dumps hold them.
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
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Aaru.CommonTypes.Interfaces;
using Aaru.Flux.Decoders;

namespace Aaru.Images;

/// <summary>
///     What the FDSStick images share: the sides of a disk, each in a file of its own named with a letter, the pulse
///     classes of its flux and the blocks of the Famicom Disk System they hold
/// </summary>
static partial class FamicomDiskSide
{
    /// <summary>Bit rate of the Famicom Disk System</summary>
    public const double BIT_RATE = 96_400;
    /// <summary>Sample clock of the FDSStick's captures, its 48 MHz clock divided by 8</summary>
    public const double CLOCK_6MHZ = 6_000_000;
    /// <summary>Sample clock of the captures of devices with a 72 MHz clock, divided by 8</summary>
    public const double CLOCK_9MHZ = 9_000_000;
    /// <summary>Pulse class of an interval of 2 half bits</summary>
    public const byte SHORT = 0;
    /// <summary>Pulse class of an interval of 3 half bits</summary>
    public const byte MEDIUM = 1;
    /// <summary>Pulse class of an interval of 4 half bits</summary>
    public const byte LONG = 2;
    /// <summary>Pulse class of an interval out of range</summary>
    public const byte OUT_OF_RANGE = 3;
    /// <summary>Zero bits before a gap end mark for it to be taken as one when identifying</summary>
    const int MIN_GAP_BITS = 64;
    /// <summary>Zero bytes before a gap end mark of a controller-bytes image</summary>
    public const int MIN_GAP_BYTES = 8;
    /// <summary>Gap end mark as the controller sees it</summary>
    public const byte GAP_END = 0x80;

    /// <summary>The name of a side's file: the disk's name, a dash and the side's letter, then the extension</summary>
    [GeneratedRegex(@"^(?<base>.*)-(?<side>[A-Za-z])(?<ext>\.[^.]+)$")]
    private static partial Regex SideNameRegex();

    /// <summary>The files of the sides of the disk a file is a side of, in side order</summary>
    /// <param name="imageFilter">The file</param>
    /// <returns>
    ///     Each side and the path of its file, <c>null</c> for the file itself; only the file itself, as side 0, if its
    ///     name has no side letter. A side may be compressed file by file: each goes through the filter it needs.
    /// </returns>
    public static List<(int side, string path)> SideFiles(IFilter imageFilter)
    {
        Match match = SideNameRegex().Match(imageFilter.Filename ?? "");

        if(!match.Success || imageFilter.ParentFolder is null || !Directory.Exists(imageFilter.ParentFolder))
            return [(0, null)];

        int   self = char.ToUpperInvariant(match.Groups["side"].Value[0]) - 'A';
        Regex name = new($"^{Regex.Escape(match.Groups["base"].Value)}-(?<side>[A-Za-z])" +
                         $"{Regex.Escape(match.Groups["ext"].Value)}(\\.(gz|lz|xz|bz2|zst|zstd))?$",
                         RegexOptions.IgnoreCase);

        SortedDictionary<int, string> files = [];

        foreach(string file in Directory.EnumerateFiles(imageFilter.ParentFolder))
        {
            Match side = name.Match(Path.GetFileName(file));

            if(!side.Success) continue;

            files.TryAdd(char.ToUpperInvariant(side.Groups["side"].Value[0]) - 'A', file);
        }

        files[self] = null;

        // From side A on, while there is a file for the next one
        List<(int side, string path)> sides = [];

        for(int i = 0; files.TryGetValue(i, out string path); i++) sides.Add((i, path));

        return sides.Any(s => s.side == self) ? sides : [(0, null)];
    }

    /// <summary>Ticks of a sample clock in half a bit</summary>
    public static double HalfBitTicks(double clock) => clock / (2 * BIT_RATE);

    /// <summary>
    ///     The sample clock of a capture, from its commonest interval: the shortest of the code, two half bits, as
    ///     the gaps between blocks are made of it
    /// </summary>
    /// <param name="raw">Intervals, one byte each</param>
    /// <returns><see cref="CLOCK_6MHZ" /> or <see cref="CLOCK_9MHZ" /></returns>
    public static double DetectClock(byte[] raw)
    {
        int[] histogram = new int[256];

        foreach(byte b in raw) histogram[b]++;

        int mode = 0;
        int best = -1;

        for(int v = 20; v < 250; v++)
        {
            int sum = 0;

            for(int i = v - 3; i <= v + 3; i++) sum += histogram[i];

            if(sum <= best) continue;

            best = sum;
            mode = v;
        }

        double short6 = 2 * HalfBitTicks(CLOCK_6MHZ);
        double short9 = 2 * HalfBitTicks(CLOCK_9MHZ);

        return Math.Abs(mode - short6) <= Math.Abs(mode - short9) ? CLOCK_6MHZ : CLOCK_9MHZ;
    }

    /// <summary>The pulse class of an interval</summary>
    /// <param name="ticks">Interval, in ticks of the sample clock</param>
    /// <param name="halfBit">Ticks in half a bit</param>
    public static byte Classify(double ticks, double halfBit)
    {
        double halves = ticks / halfBit;

        return halves switch
               {
                   < 1.5 => OUT_OF_RANGE,
                   < 2.5 => SHORT,
                   < 3.5 => MEDIUM,
                   < 4.6 => LONG,
                   _     => OUT_OF_RANGE
               };
    }

    /// <summary>Unpacks the pulse classes of a raw03 capture, four in a byte</summary>
    /// <param name="packed">The capture</param>
    /// <param name="highFirst">
    ///     <c>true</c> if the first class is in the two high bits, as the FDSStick sends them; <c>false</c> if in the
    ///     low bits, as NintendulatorNRS writes them
    /// </param>
    /// <returns>The classes</returns>
    public static byte[] UnpackRaw03(byte[] packed, bool highFirst)
    {
        byte[] classes = new byte[packed.Length * 4];

        for(int i = 0; i < packed.Length; i++)
        {
            for(int j = 0; j < 4; j++)
            {
                int shift = highFirst ? 6 - j * 2 : j * 2;
                classes[i * 4 + j] = (byte)(packed[i] >> shift & 3);
            }
        }

        return classes;
    }

    /// <summary>
    ///     The data bits of the MFM a run of pulse classes records. After a pulse on a data cell (a one), two half bits
    ///     are a one, three two zeros ending on a clock cell, four a zero and a one; after a pulse on a clock cell (a
    ///     zero), two half bits are a zero, three a one; anything else is taken as a zero.
    /// </summary>
    /// <param name="classes">The pulse classes</param>
    /// <returns>The bits</returns>
    public static List<bool> Bits(IEnumerable<byte> classes)
    {
        List<bool> bits   = [];
        bool       onData = true;

        foreach(byte c in classes)
        {
            switch(onData, c)
            {
                case (true, SHORT):
                case (false, MEDIUM):
                    bits.Add(true);
                    onData = true;

                    break;
                case (true, MEDIUM):
                    bits.Add(false);
                    bits.Add(false);
                    onData = false;

                    break;
                case (true, LONG):
                    bits.Add(false);
                    bits.Add(true);
                    onData = true;

                    break;
                default:
                    bits.Add(false);
                    onData = false;

                    break;
            }
        }

        return bits;
    }

    /// <summary>A byte of the side, least significant bit first, from its bits</summary>
    static byte ByteAt(List<bool> bits, int bit)
    {
        int value = 0;

        for(int i = 0; i < 8 && bit + i < bits.Count; i++)
            if(bits[bit + i])
                value |= 1 << i;

        return (byte)value;
    }

    /// <summary>Whether a side's bits hold a block that checks</summary>
    /// <param name="bits">The bits</param>
    /// <returns><c>true</c> if a gap and its end mark are followed by a block whose CRC is right</returns>
    public static bool HasValidBlock(List<bool> bits)
    {
        int zeros = 0;

        for(int i = 0; i < bits.Count; i++)
        {
            if(!bits[i])
            {
                zeros++;

                continue;
            }

            int run = zeros;
            zeros = 0;

            if(run < MIN_GAP_BITS) continue;

            // File data blocks are told by the header before them, enough to find one that checks
            int size = FamicomDiskDecoder.BlockSize(ByteAt(bits, i + 1), -1);

            if(size < 0 || i + 1 + (size + 2) * 8 > bits.Count) continue;

            byte[] block = new byte[size + 2];

            for(int b = 0; b < block.Length; b++) block[b] = ByteAt(bits, i + 1 + b * 8);

            if(FamicomDiskDecoder.Check(block)) return true;
        }

        return false;
    }

    /// <summary>The blocks of a side as the controller reads its bytes, each after a gap and its end mark</summary>
    /// <param name="side">The bytes of the side</param>
    /// <returns>Each block found, in order: offset of its type byte, its bytes and CRC, and whether it checks</returns>
    public static List<(int offset, byte[] bytes, bool valid)> Blocks(byte[] side)
    {
        List<(int offset, byte[] bytes, bool valid)> blocks = [];

        int zeros    = 0;
        int fileSize = -1;

        for(int i = 0; i + 1 < side.Length; i++)
        {
            if(side[i] == 0)
            {
                zeros++;

                continue;
            }

            int run = zeros;
            zeros = 0;

            if(side[i] != GAP_END || run < MIN_GAP_BYTES) continue;

            byte type = side[i + 1];
            int  size = FamicomDiskDecoder.BlockSize(type, type == FamicomDiskDecoder.FILE_DATA_BLOCK ? fileSize : -1);

            if(size < 0 || i + 1 + size + 2 > side.Length) continue;

            byte[] bytes = side.AsSpan(i + 1, size + 2).ToArray();
            bool   valid = FamicomDiskDecoder.Check(bytes);

            fileSize = type == FamicomDiskDecoder.FILE_HEADER_BLOCK && valid
                           ? FamicomDiskDecoder.FileSize(bytes)
                           : -1;

            blocks.Add((i + 1, bytes, valid));
            i += size + 2;
        }

        return blocks;
    }
}