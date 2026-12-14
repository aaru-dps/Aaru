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
//     Manages SPS Interchangeable Preservation Format (IPF) images.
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
using System.Globalization;
using Aaru.CommonTypes.Structs;

namespace Aaru.Images;

[SuppressMessage("ReSharper", "UnusedType.Global")]
public sealed partial class IPF
{
    /// <summary>Cell time runs from a density map: one run where the width changes, relative to the 2 µs cell</summary>
    /// <param name="densityMap">Width per 8 cells, in thousandths of the nominal cell</param>
    /// <returns>The runs, null if there is no map</returns>
    static BitstreamCellRun[] CellRuns(int[] densityMap)
    {
        if(densityMap is null) return null;

        List<BitstreamCellRun> runs = [];

        for(int i = 0; i < densityMap.Length; i++)
        {
            if(i > 0 && densityMap[i] == densityMap[i - 1]) continue;

            runs.Add(new BitstreamCellRun
            {
                FirstCell = (uint)i * 8,
                CellTime  = NOMINAL_CELL_TIME * (ulong)densityMap[i] / NOMINAL_DENSITY
            });
        }

        return runs.ToArray();
    }

    /// <summary>Decodes the creation date and time of the INFO record: decimal yyyymmdd and hhmmssmmm</summary>
    /// <returns>The date, null if it is not valid</returns>
    static DateTime? DecodeDate(uint date, uint time)
    {
        int year   = (int)(date / 10000);
        int month  = (int)(date / 100 % 100);
        int day    = (int)(date       % 100);
        int hour   = (int)(time / 10000000);
        int minute = (int)(time / 100000 % 100);
        int second = (int)(time / 1000   % 100);
        int millis = (int)(time          % 1000);

        if(year is < 1 or > 9999 || month is < 1 or > 12 || day < 1 || day > DateTime.DaysInMonth(year, month) ||
           hour > 23 || minute > 59 || second > 59)
            return null;

        return new DateTime(year, month, day, hour, minute, second, millis, DateTimeKind.Unspecified);
    }

    /// <summary>Name of a platform</summary>
    static string PlatformName(Platform platform)
    {
        return platform switch
               {
                   Platform.Amiga      => "Amiga",
                   Platform.AtariSt    => "Atari ST",
                   Platform.Pc         => "PC",
                   Platform.AmstradCpc => "Amstrad CPC",
                   Platform.Spectrum   => "ZX Spectrum",
                   Platform.SamCoupe   => "SAM Coupé",
                   Platform.Archimedes => "Acorn Archimedes",
                   Platform.C64        => "Commodore 64",
                   Platform.Atari8Bit  => "Atari 8-bit",
                   _                   => ((uint)platform).ToString(CultureInfo.InvariantCulture)
               };
    }

    /// <summary>How a track was built, as JSON: the fields of the image and of its track description</summary>
    static string MakeProvenance(InfoRecord info, ImageRecord record)
    {
        return string.Format(CultureInfo.InvariantCulture,
                             "{{\"format\":\"IPF\",\"encoder\":{0},\"release\":{1},\"releaseRevision\":{2}," +
                             "\"origin\":\"{3:X8}\",\"density\":{4},\"startBit\":{5},\"blocks\":{6}," +
                             "\"trackFlags\":{7},\"dataKey\":{8}}}",
                             info.encoderType,
                             info.release,
                             info.releaseRevision,
                             info.origin,
                             (uint)record.density,
                             record.startBit,
                             record.blockCount,
                             record.trackFlags,
                             record.dataKey);
    }
}