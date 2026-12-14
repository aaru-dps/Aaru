// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : PceBits.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Helpers of the PCE emulator's bitstream image formats (PRI and PBIT).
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

using System.Collections.Generic;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Structs;

namespace Aaru.Images;

/// <summary>Helpers of the PCE emulator's bitstream and flux formats</summary>
static class PceBits
{
    /// <summary>Floppy media types the formats can be written for</summary>
    public static readonly MediaType[] FloppyMediaTypes =
    [
        // Apple formats
        MediaType.Apple32SS, MediaType.Apple32DS, MediaType.Apple33SS, MediaType.Apple33DS,
        MediaType.AppleSonySS, MediaType.AppleSonyDS, MediaType.AppleFileWare,

        // IBM PC/DOS formats - 5.25"
        MediaType.DOS_525_SS_DD_8, MediaType.DOS_525_SS_DD_9,
        MediaType.DOS_525_DS_DD_8, MediaType.DOS_525_DS_DD_9, MediaType.DOS_525_HD,

        // IBM PC/DOS formats - 3.5"
        MediaType.DOS_35_SS_DD_8, MediaType.DOS_35_SS_DD_9,
        MediaType.DOS_35_DS_DD_8, MediaType.DOS_35_DS_DD_9, MediaType.DOS_35_HD, MediaType.DOS_35_ED,

        // Microsoft formats
        MediaType.DMF, MediaType.DMF_82, MediaType.XDF_525, MediaType.XDF_35,

        // Atari formats
        MediaType.ATARI_525_SD, MediaType.ATARI_525_DD, MediaType.ATARI_525_ED,
        MediaType.ATARI_35_SS_DD, MediaType.ATARI_35_DS_DD,
        MediaType.ATARI_35_SS_DD_11, MediaType.ATARI_35_DS_DD_11,

        // Commodore/Amiga formats
        MediaType.CBM_35_DD, MediaType.CBM_AMIGA_35_DD, MediaType.CBM_AMIGA_35_HD,
        MediaType.CBM_1540, MediaType.CBM_1540_Ext, MediaType.CBM_1571,

        // NEC/Sharp formats
        MediaType.NEC_525_SS, MediaType.NEC_525_DS, MediaType.NEC_525_HD,
        MediaType.NEC_35_HD_8, MediaType.NEC_35_HD_15, MediaType.NEC_35_TD,
        MediaType.SHARP_525, MediaType.SHARP_525_9, MediaType.SHARP_35, MediaType.SHARP_35_9,

        // 8" formats
        MediaType.NEC_8_SD, MediaType.NEC_8_DD,
        MediaType.ECMA_99_8, MediaType.ECMA_69_8,

        // IBM formats
        MediaType.IBM23FD, MediaType.IBM33FD_128, MediaType.IBM33FD_256, MediaType.IBM33FD_512,
        MediaType.IBM43FD_128, MediaType.IBM43FD_256,
        MediaType.IBM53FD_256, MediaType.IBM53FD_512, MediaType.IBM53FD_1024,

        // DEC formats
        MediaType.RX01, MediaType.RX02, MediaType.RX03, MediaType.RX50,

        // Acorn formats
        MediaType.ACORN_525_SS_SD_40, MediaType.ACORN_525_SS_SD_80,
        MediaType.ACORN_525_SS_DD_40, MediaType.ACORN_525_SS_DD_80, MediaType.ACORN_525_DS_DD,
        MediaType.ACORN_35_DS_DD, MediaType.ACORN_35_DS_HD,

        // ECMA standard formats
        MediaType.ECMA_54, MediaType.ECMA_59, MediaType.ECMA_66, MediaType.ECMA_69_8,
        MediaType.ECMA_69_15, MediaType.ECMA_69_26, MediaType.ECMA_70, MediaType.ECMA_78,
        MediaType.ECMA_78_2, MediaType.ECMA_99_15, MediaType.ECMA_99_26, MediaType.ECMA_100,
        MediaType.ECMA_125, MediaType.ECMA_147,

        // FDFORMAT formats
        MediaType.FDFORMAT_525_DD, MediaType.FDFORMAT_525_HD,
        MediaType.FDFORMAT_35_DD, MediaType.FDFORMAT_35_HD,

        // Other formats
        MediaType.Apricot_35, MediaType.MetaFloppy_Mod_I, MediaType.MetaFloppy_Mod_II,

        // Unknown/fallback
        MediaType.Unknown
    ];

    /// <summary>Rotates a track's cells so that one of them comes first</summary>
    /// <param name="bits">Cells, most significant bit first</param>
    /// <param name="length">Number of cells</param>
    /// <param name="first">Cell that comes first</param>
    /// <returns>The rotated cells</returns>
    public static byte[] Rotate(byte[] bits, uint length, uint first)
    {
        byte[] rotated = new byte[(length + 7) / 8];

        for(uint i = 0; i < length; i++)
        {
            uint source = (first + i) % length;

            if((bits[source >> 3] & 0x80 >> (int)(source & 7)) != 0) rotated[i >> 3] |= (byte)(0x80 >> (int)(i & 7));
        }

        return rotated;
    }

    /// <summary>Rotates a track's cell time runs as its cells are rotated, so that one cell comes first</summary>
    /// <param name="runs">Runs, by increasing first cell, the first from cell 0</param>
    /// <param name="length">Number of cells</param>
    /// <param name="first">Cell that comes first</param>
    /// <returns>The runs of the rotated cells, the first from cell 0</returns>
    public static BitstreamCellRun[] Rotate(BitstreamCellRun[] runs, uint length, uint first)
    {
        if(runs is not { Length: > 0 } || first == 0) return runs;

        List<BitstreamCellRun> rotated = [];

        for(int i = 0; i < runs.Length; i++)
        {
            uint end = i + 1 < runs.Length ? runs[i + 1].FirstCell : length;

            // The run the new first cell is in starts the rotated track, and goes on at its end
            if(runs[i].FirstCell <= first && first < end)
            {
                rotated.Add(new BitstreamCellRun
                {
                    FirstCell = 0,
                    CellTime  = runs[i].CellTime
                });

                if(runs[i].FirstCell < first)
                {
                    rotated.Add(new BitstreamCellRun
                    {
                        FirstCell = runs[i].FirstCell + length - first,
                        CellTime  = runs[i].CellTime
                    });
                }

                continue;
            }

            rotated.Add(new BitstreamCellRun
            {
                FirstCell = (runs[i].FirstCell + length - first) % length,
                CellTime  = runs[i].CellTime
            });
        }

        rotated.Sort(static (a, b) => a.FirstCell.CompareTo(b.FirstCell));

        return rotated.ToArray();
    }
}