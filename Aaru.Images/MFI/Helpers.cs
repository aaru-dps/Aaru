// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Helpers.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disc image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Contains helpers for MAME floppy images (MFI).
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
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using Aaru.CommonTypes;
using Aaru.Flux;

namespace Aaru.Images;

public sealed partial class MFI
{
    /// <summary>
    ///     Whether a header is one MAME loads: either signature, at most 84 cylinders at a known resolution, at most
    ///     two heads, and the track table inside the file
    /// </summary>
    /// <param name="header">Header</param>
    /// <param name="length">Length of the file</param>
    /// <param name="old">Gets whether it has the old (MESS) signature</param>
    static bool IsValid(Header header, long length, out bool old)
    {
        old = header.signature.SequenceEqual(_oldSignature);

        if(!old && !header.signature.SequenceEqual(_signature)) return false;

        uint cylinders  = header.cylinders & CYLINDER_MASK;
        uint resolution = header.cylinders >> RESOLUTION_SHIFT;

        if(cylinders == 0 || cylinders > MAX_CYLINDERS || resolution > 2 || header.heads is 0 or > MAX_HEADS)
            return false;

        return HEADER_SIZE + (long)(cylinders << (int)resolution) * header.heads * ENTRY_SIZE <= length;
    }

    /// <summary>
    ///     Four ASCII characters stored as a little-endian number, as MAME's form factors and variants are
    /// </summary>
    static string FourCc(uint value) => value == 0 ? "none" : Encoding.ASCII.GetString(BitConverter.GetBytes(value));

    /// <summary>
    ///     Sector holes of a variant: its last two characters are their number in the hard-sectored ones ("SD10",
    ///     "DD16", "SS32"), 0 for soft-sectored disks
    /// </summary>
    static uint HardSectors(uint variant)
    {
        char tens  = (char)(variant >> 16 & 0xFF);
        char units = (char)(variant >> 24 & 0xFF);

        return char.IsAsciiDigit(tens) && char.IsAsciiDigit(units) ? (uint)((tens - '0') * 10 + units - '0') : 0;
    }

    /// <summary>
    ///     Rotation speed of a disk: 360 rpm for 8" disks and 5.25" high density ones, 300 rpm for the rest. The image
    ///     holds angles; this only makes them times.
    /// </summary>
    static uint Rpm(FormFactor formFactor, uint variant) =>
        formFactor == FormFactor.Inch8 || formFactor == FormFactor.Inch525 && variant == VARIANT_DSHD ? 360u : 300u;

    /// <summary>"DSHD", double-sided high density</summary>
    const uint VARIANT_DSHD = 0x44485344;

    /// <summary>
    ///     The angular positions of the holes of a turn, the turn's start and end included: for soft-sectored disks the
    ///     index; for hard-sectored ones the sector holes a sector apart from the start and the index half a sector
    ///     before the end, as MAME places them
    /// </summary>
    static uint[] Holes(uint sectors)
    {
        if(sectors < 2) return [0, TURN];

        uint       angle = TURN / sectors;
        List<uint> holes = [0];

        for(uint i = 1; i < sectors; i++) holes.Add(i * angle);

        holes.Add((sectors - 1) * angle + angle / 2);
        holes.Add(TURN);

        return holes.ToArray();
    }

    /// <summary>
    ///     The 32-bit little-endian words of a track compressed with zlib, or null if it does not decompress
    /// </summary>
    static uint[] Decompress(byte[] compressed, int size)
    {
        try
        {
            using MemoryStream input = new(compressed);
            using ZLibStream   zlib  = new(input, CompressionMode.Decompress);
            byte[]     data   = new byte[size];
            int        read   = 0;

            while(read < size)
            {
                int got = zlib.Read(data, read, size - read);

                if(got == 0) return null;

                read += got;
            }

            uint[] words = new uint[size / 4];

            for(int i = 0; i < words.Length; i++) words[i] = BitConverter.ToUInt32(data, i * 4);

            return words;
        }
        catch(InvalidDataException)
        {
            return null;
        }
    }

    /// <summary>Words compressed with zlib, as MAME's writer does</summary>
    static byte[] Compress(uint[] words)
    {
        byte[] data = new byte[words.Length * 4];

        for(int i = 0; i < words.Length; i++) BitConverter.GetBytes(words[i]).CopyTo(data, i * 4);

        using MemoryStream output = new();

        using(ZLibStream zlib = new(output, CompressionLevel.SmallestSize, true)) zlib.Write(data, 0, data.Length);

        return output.ToArray();
    }

    /// <summary>
    ///     The positions of the flux reversals of a track of the current format: words with their position delta
    ///     from the previous one and a type; neutral and damaged zones hold no reversals and are left as no flux
    /// </summary>
    /// <param name="words">Words of the track</param>
    /// <param name="zones">Gets whether the track has neutral or damaged zones</param>
    static uint[] FromReversals(uint[] words, out bool zones)
    {
        List<uint> positions = new(words.Length);
        ulong      position  = 0;
        zones = false;

        foreach(uint word in words)
        {
            position += word & TIME_MASK;

            if((CellType)(word >> TYPE_SHIFT) != CellType.Flux)
            {
                zones = true;

                continue;
            }

            if(position >= TURN) break;

            positions.Add((uint)position);
        }

        return positions.ToArray();
    }

    /// <summary>
    ///     The positions of the flux reversals of a track of the old (MESS) format: cells with their length and a
    ///     level, a reversal where the level changes between A and B, and one at the start if the track ends at the
    ///     other level than it starts with, as MAME converts them; neutral and damaged cells are left as no flux
    /// </summary>
    static uint[] FromLevels(uint[] words)
    {
        List<uint> positions = new(words.Length);

        if(words.Length == 0) return [];

        OldCellType first = (OldCellType)(words[0]  >> TYPE_SHIFT);
        OldCellType last  = (OldCellType)(words[^1] >> TYPE_SHIFT);

        if(first != last && first <= OldCellType.LevelB && last <= OldCellType.LevelB) positions.Add(0);

        OldCellType? level    = first;
        ulong        position = 0;

        foreach(uint word in words)
        {
            OldCellType current = (OldCellType)(word >> TYPE_SHIFT);

            if(current is OldCellType.Neutral or OldCellType.Damaged)
            {
                position += word & TIME_MASK;
                level    =  null;

                continue;
            }

            if(level is not null && level != current && position < TURN) positions.Add((uint)position);

            position += word & TIME_MASK;
            level    =  current;
        }

        return positions.ToArray();
    }

    /// <summary>
    ///     MAME's form factor and variant for a media type: the size from the type, and the density and sides where
    ///     the type tells them. Others are written as unknown, which MAME loads in any drive.
    /// </summary>
    static MediaTypeCode MediaTypeToCode(MediaType mediaType)
    {
        // A value can have several names (DOS_35_DS_DD_9 is ECMA_100), and which one ToString gives changes as the
        // enumeration grows: every name is looked at
        string[] names = Enum.GetNames<MediaType>().Where(n => Enum.Parse<MediaType>(n) == mediaType).ToArray();

        FormFactor formFactor = mediaType switch
        {
            MediaType.Apple32SS or MediaType.Apple32DS or MediaType.Apple33SS or MediaType.Apple33DS
             or MediaType.AppleFileWare or MediaType.CBM_1540 or MediaType.CBM_1540_Ext or MediaType.CBM_1571
             or MediaType.RX50 or MediaType.MetaFloppy_Mod_I or MediaType.MetaFloppy_Mod_II => FormFactor.Inch525,
            MediaType.AppleSonySS or MediaType.AppleSonyDS or MediaType.CBM_35_DD or MediaType.CBM_AMIGA_35_DD
             or MediaType.CBM_AMIGA_35_HD or MediaType.DMF or MediaType.DMF_82 or MediaType.XDF_35
             or MediaType.Apricot_35 => FormFactor.Inch35,
            MediaType.XDF_525 => FormFactor.Inch525,
            MediaType.IBM23FD or MediaType.IBM33FD_128 or MediaType.IBM33FD_256 or MediaType.IBM33FD_512
             or MediaType.IBM43FD_128 or MediaType.IBM43FD_256 or MediaType.IBM53FD_256 or MediaType.IBM53FD_512
             or MediaType.IBM53FD_1024 or MediaType.RX01 or MediaType.RX02 or MediaType.RX03 or MediaType.ECMA_99_8
             or MediaType.ECMA_69_8 => FormFactor.Inch8,
            _ when names.Any(static n => n.Contains("_8_"))  => FormFactor.Inch8,
            _ when names.Any(static n => n.Contains("_525")) => FormFactor.Inch525,
            _ when names.Any(static n => n.Contains("_35"))  => FormFactor.Inch35,
            _                                                => FormFactor.Unknown
        };

        uint variant = mediaType switch
        {
            MediaType.DOS_525_SS_DD_8 or MediaType.DOS_525_SS_DD_9 or MediaType.DOS_35_SS_DD_8
             or MediaType.DOS_35_SS_DD_9 => Code("SSDD"),
            MediaType.DOS_525_DS_DD_8 or MediaType.DOS_525_DS_DD_9 or MediaType.DOS_35_DS_DD_8
             or MediaType.DOS_35_DS_DD_9 or MediaType.ATARI_35_DS_DD or MediaType.ATARI_35_DS_DD_11
             or MediaType.CBM_AMIGA_35_DD or MediaType.AppleSonyDS => Code("DSDD"),
            MediaType.ATARI_35_SS_DD or MediaType.ATARI_35_SS_DD_11 or MediaType.AppleSonySS => Code("SSDD"),
            MediaType.DOS_525_HD or MediaType.DOS_35_HD or MediaType.DMF or MediaType.DMF_82 or MediaType.XDF_35
             or MediaType.XDF_525 or MediaType.CBM_AMIGA_35_HD or MediaType.NEC_525_HD or MediaType.NEC_35_HD_8
             or MediaType.NEC_35_HD_15 => Code("DSHD"),
            MediaType.DOS_35_ED => Code("DSED"),
            _ => 0
        };

        return new MediaTypeCode
        {
            FormFactor = formFactor,
            Variant    = variant
        };
    }

    /// <summary>Four ASCII characters as the little-endian number MAME stores</summary>
    static uint Code(string fourCc) => BitConverter.ToUInt32(Encoding.ASCII.GetBytes(fourCc), 0);

    /// <summary>The variant of a hard-sectored disk with that many sector holes and heads</summary>
    static uint HardSectoredVariant(uint sectors, uint heads, uint variant)
    {
        // Keeps the density of the media type, else single density as MAME's 10-hole and 32-hole disks
        string density = (char)(variant >> 16 & 0xFF) switch
                         {
                             'D' => "D",
                             'Q' => "Q",
                             _   => sectors == 16 ? "D" : "S"
                         };

        return Code((heads > 1 ? "D" : "S") + density + (sectors % 100).ToString("00"));
    }

    /// <summary>
    ///     Finds the turn of a capture a track of the image is made of: from the first index pulse to the next, or, if
    ///     the pulses are those of a hard-sectored disk, from the sector hole after the index hole to the same hole a
    ///     turn later
    /// </summary>
    /// <param name="pulses">Times of the index pulses, in picoseconds from the capture start</param>
    /// <param name="start">Gets the start of the turn</param>
    /// <param name="end">Gets its end</param>
    /// <param name="sectors">Gets the sector holes of the disk, 0 if soft-sectored</param>
    /// <returns>Whether the capture has a whole turn</returns>
    static bool FindTurn(double[] pulses, out double start, out double end, out uint sectors)
    {
        start   = end = 0;
        sectors = 0;

        if(pulses.Length < 2) return false;

        // Revolutions captured whole: the index hole, then a pulse per sector
        (int step, int index) = FluxTrack.HardSectored(pulses);

        // A capture of a single turn, as this format gives them: one index hole, half a sector from the pulses
        // around it
        if(step <= 1) (step, index) = SingleTurnHardSectored(pulses);

        if(step <= 1)
        {
            start = pulses[0];
            end   = pulses[1];

            return end > start;
        }

        // The sector hole after the index hole, as early in the capture as it is
        int first = (index + 1) % step;

        if(first + step >= pulses.Length) return false;

        start   = pulses[first];
        end     = pulses[first + step];
        sectors = (uint)(step - 1);

        return end > start;
    }

    /// <summary>
    ///     Finds the index hole of a hard-sectored capture of about one turn: the only pulse with gaps of half the
    ///     usual one before and after it, the others all a sector apart
    /// </summary>
    /// <returns>
    ///     Pulses a turn has, the index hole and the sector holes, and the index hole; (1, 0) if not found
    /// </returns>
    static (int step, int index) SingleTurnHardSectored(double[] pulses)
    {
        if(pulses.Length < 5) return (1, 0);

        double[] gaps   = new double[pulses.Length - 1];

        for(int i = 1; i < pulses.Length; i++) gaps[i - 1] = pulses[i] - pulses[i - 1];

        double sector = gaps.Order().ElementAt(gaps.Length / 2);

        if(sector <= 0) return (1, 0);

        bool Half(double gap) => gap > sector * 0.35 && gap < sector * 0.65;

        int index = -1;

        for(int i = 1; i < gaps.Length; i++)
        {
            if(!Half(gaps[i - 1]) || !Half(gaps[i])) continue;

            if(index >= 0) return (1, 0);

            index = i;
        }

        if(index < 0) return (1, 0);

        for(int i = 0; i < gaps.Length; i++)
        {
            if(i == index - 1 || i == index) continue;

            if(Math.Abs(gaps[i] - sector) > sector * 0.1) return (1, 0);
        }

        // The sector holes of a turn: those between the index hole and itself a turn later, which the gaps tell
        int sectors = gaps.Length - 1;

        return sectors < 2 ? (1, 0) : (sectors + 1, index);
    }
}