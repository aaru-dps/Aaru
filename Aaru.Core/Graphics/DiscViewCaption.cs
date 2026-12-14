// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : DiscViewCaption.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Core algorithms.
//
// --[ Description ] ----------------------------------------------------------
//
//     Captions and names of the view of a floppy disk.
//
// --[ License ] --------------------------------------------------------------
//
//     This program is free software: you can redistribute it and/or modify
//     it under the terms of the GNU General public License as
//     published by the Free Software Foundation, either version 3 of the
//     License, or (at your option) any later version.
//
//     This program is distributed in the hope that it will be useful,
//     but WITHOUT ANY WARRANTY; without even the implied warranty of
//     MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
//     GNU General public License for more details.
//
//     You should have received a copy of the GNU General public License
//     along with this program.  If not, see <http://www.gnu.org/licenses/>.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/

using System.Collections.Generic;
using System.Linq;
using Aaru.CommonTypes.Enums;
using Humanizer;

namespace Aaru.Core.Graphics;

/// <summary>What the caption under each disc of a <see cref="DiscView" /> says, and the names of its colours</summary>
public static class DiscViewCaption
{
    /// <summary>Name of an area in the legend</summary>
    /// <param name="area">The area</param>
    /// <returns>Its name</returns>
    public static string AreaName(DiscViewArea area) => area switch
    {
        DiscViewArea.Gap         => Localization.Core.Disc_view_gap,
        DiscViewArea.IdField     => Localization.Core.Disc_view_address_field,
        DiscViewArea.Good        => Localization.Core.Disc_view_good,
        DiscViewArea.Recovered   => Localization.Core.Disc_view_recovered,
        DiscViewArea.Weak        => Localization.Core.Disc_view_weak,
        DiscViewArea.Bad         => Localization.Core.Disc_view_bad,
        DiscViewArea.NotFound    => Localization.Core.Disc_view_not_found,
        DiscViewArea.Unformatted => Localization.Core.Disc_view_unformatted,
        _                        => Localization.Core.Disc_view_not_dumped
    };

    /// <summary>
    ///     The caption of a side, as format strings and their arguments: side, tracks, sectors read and bad, bytes,
    ///     encodings, and the tracks whose sectors' positions are not known
    /// </summary>
    /// <param name="side">The side</param>
    /// <returns>Each line's format and arguments</returns>
    public static List<(string format, object[] arguments)> Parts(DiscViewSide side)
    {
        int spread = side.Tracks.Count(static t => t.Background == DiscViewArea.Gap && !t.PositionsKnown);

        string encodings = side.Encodings is { Length: > 0 }
                               ? string.Join(", ", side.Encodings.Select(static e => e.Humanize()))
                               : FloppyEncoding.Unknown.Humanize();

        List<(string format, object[] arguments)> parts =
        [
            (Localization.Core.Disc_view_side_0, [side.Head]),
            (Localization.Core.Disc_view_0_tracks_1_unformatted, [side.DumpedTracks, side.UnformattedTracks]),
            (Localization.Core.Disc_view_0_sectors_1_read_2_bad, [side.Sectors, side.Read, side.BadSectors]),
            (Localization.Core.Disc_view_0_bytes, [side.Bytes]),
            (Localization.Core.Disc_view_encoding_0, [encodings])
        ];

        if(spread > 0) parts.Add((Localization.Core.Disc_view_0_tracks_positions_not_known, [spread]));

        return parts;
    }

    /// <summary>The caption of a side, a line each</summary>
    /// <param name="side">The side</param>
    /// <returns>The lines</returns>
    public static List<string> Lines(DiscViewSide side) =>
        Parts(side).Select(static p => string.Format(p.format, p.arguments)).ToList();
}