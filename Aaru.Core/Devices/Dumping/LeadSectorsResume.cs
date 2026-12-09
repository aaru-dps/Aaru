// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : LeadSectorsResume.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Core algorithms.
//
// --[ Description ] ----------------------------------------------------------
//
//     Keeps track of the negative and overflow sectors already dumped, so
//     resuming a dump does not read them again.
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
using System.Linq;
using Aaru.CommonTypes.Extents;

namespace Aaru.Core.Devices.Dumping;

partial class Dump
{
    ExtentsULong _dumpedNegativeExtents;
    ExtentsULong _dumpedOverflowExtents;

    /// <summary>Negative sectors already dumped, addressed as the distance before sector 0</summary>
    ExtentsULong DumpedNegativeExtents => _dumpedNegativeExtents ??=
                                              ExtentsConverter.FromMetadata(_resume?.DumpedNegativeExtents) ?? new();

    /// <summary>Overflow sectors already dumped, addressed by their sector number</summary>
    ExtentsULong DumpedOverflowExtents => _dumpedOverflowExtents ??=
                                              ExtentsConverter.FromMetadata(_resume?.DumpedOverflowExtents) ?? new();

    /// <summary>Copies the dumped negative and overflow sector extents to the resume</summary>
    void SyncLeadSectorsToResume()
    {
        if(_resume is null) return;

        if(_dumpedNegativeExtents?.Count > 0)
            _resume.DumpedNegativeExtents = ExtentsConverter.ToMetadata(_dumpedNegativeExtents);

        if(_dumpedOverflowExtents?.Count > 0)
            _resume.DumpedOverflowExtents = ExtentsConverter.ToMetadata(_dumpedOverflowExtents);
    }

    /// <summary>
    ///     Gets the next run of not yet dumped sectors, walking downwards from <paramref name="start" /> down to
    ///     <paramref name="last" />
    /// </summary>
    /// <param name="dumped">Extents of dumped sectors</param>
    /// <param name="start">Sector to start from, the highest one</param>
    /// <param name="last">Lowest sector to consider</param>
    /// <param name="max">Maximum number of sectors in the run</param>
    /// <param name="first">Highest sector of the run</param>
    /// <returns>Number of sectors in the run, 0 if all sectors down to <paramref name="last" /> are dumped</returns>
    internal static uint NextUndumpedRunDescending(ExtentsULong dumped, ulong start, ulong last, uint max,
                                                   out ulong   first)
    {
        first = start;

        while(first >= last && dumped.GetStart(first, out ulong extentStart))
        {
            if(extentStart <= last) return 0;

            first = extentStart - 1;
        }

        if(first < last) return 0;

        uint count = 0;

        // first - count cannot go below last, so it never wraps around while last is at least 1
        while(count < max && first - count >= last && !dumped.Contains(first - count))
        {
            count++;

            if(first - count + 1 == last) break;
        }

        return count;
    }

    /// <summary>
    ///     Gets the next run of not yet dumped sectors, walking upwards from <paramref name="start" /> up to
    ///     <paramref name="last" />
    /// </summary>
    /// <param name="dumped">Extents of dumped sectors</param>
    /// <param name="start">Sector to start from, the lowest one</param>
    /// <param name="last">Highest sector to consider</param>
    /// <param name="max">Maximum number of sectors in the run</param>
    /// <param name="first">Lowest sector of the run</param>
    /// <returns>Number of sectors in the run, 0 if all sectors up to <paramref name="last" /> are dumped</returns>
    internal static uint NextUndumpedRunAscending(ExtentsULong dumped, ulong start, ulong last, uint max,
                                                  out ulong   first)
    {
        ulong current = start;

        while(current <= last)
        {
            Tuple<ulong, ulong> extent = dumped.ToArray().FirstOrDefault(e => current >= e.Item1 && current <= e.Item2);

            if(extent is null) break;

            current = extent.Item2 + 1;

            if(extent.Item2 >= last) break;
        }

        first = current;

        if(current > last) return 0;

        uint count = 0;

        while(count < max && current + count <= last && !dumped.Contains(current + count)) count++;

        return count;
    }
}