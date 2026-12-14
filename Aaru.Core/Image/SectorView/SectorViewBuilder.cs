// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : SectorViewBuilder.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Core algorithms.
//
// --[ Description ] ----------------------------------------------------------
//
//     Builds the rows of the sector visualiser from the layout of a track.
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
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;

namespace Aaru.Core.Image.SectorView;

/// <summary>Builds the rows of the sector visualiser from the stored layout of a track</summary>
public static class SectorViewBuilder
{
    /// <summary>
    ///     The key the recovery engine gives a sector's field: its ID as recorded and its occurrence in the track
    /// </summary>
    /// <param name="sector">The sector</param>
    /// <param name="occurrence">Number of sectors before it, in physical order, of the same ID</param>
    /// <returns>The key</returns>
    public static string Key(FloppySectorInfo sector, int occurrence)
    {
        return $"{sector.IdCylinder}/{sector.IdHead}/{sector.IdSector}/{sector.IdSizeCode}#{occurrence}";
    }

    /// <summary>
    ///     What a stored sector is, from its status and flags only, as the disc view judges it: errored is bad,
    ///     whatever its CRC flags say
    /// </summary>
    /// <param name="sector">The sector</param>
    /// <returns>
    ///     The status; stored sectors never say how they were obtained, so none is voted, spliced or repaired
    /// </returns>
    public static SectorViewStatus StatusOf(FloppySectorInfo sector)
    {
        if((sector.Flags & FloppySectorFlags.NoDataField) != 0 ||
           sector.Status is SectorStatus.NotDumped or SectorStatus.Unrecorded)
            return SectorViewStatus.NotFound;

        if((sector.Flags & FloppySectorFlags.Weak) != 0) return SectorViewStatus.Weak;

        if(sector.Status == SectorStatus.Errored)
        {
            // Data that run past the index, or over another field, are partly not on the medium
            return sector.DataOnMedium != 0 ? SectorViewStatus.WrittenOver : SectorViewStatus.Bad;
        }

        return SectorViewStatus.Good;
    }

    /// <summary>Builds the track from its layout</summary>
    /// <param name="info">The track</param>
    /// <param name="sectors">Its sectors, in physical order</param>
    /// <returns>The track</returns>
    public static SectorViewTrack Build(FloppyTrackInfo info, IReadOnlyList<FloppySectorInfo> sectors)
    {
        SectorViewTrack track = new()
        {
            Info = info
        };

        Dictionary<SectorId, int> total = [];

        foreach(FloppySectorInfo sector in sectors)
        {
            SectorId id = new(sector.IdCylinder, sector.IdHead, sector.IdSector, sector.IdSizeCode);
            total[id] = total.GetValueOrDefault(id) + 1;
        }

        Dictionary<SectorId, int> seen = [];

        for(int slot = 0; slot < sectors.Count; slot++)
        {
            FloppySectorInfo sector = sectors[slot];

            SectorId id = new(sector.IdCylinder, sector.IdHead, sector.IdSector, sector.IdSizeCode);
            int occurrence = seen.GetValueOrDefault(id);
            seen[id] = occurrence + 1;

            track.Rows.Add(new SectorViewRow
            {
                Slot       = slot,
                Sector     = sector,
                Key        = Key(sector, occurrence),
                Occurrence = occurrence,
                HasTwin    = total[id] > 1,
                Status     = StatusOf(sector)
            });
        }

        return track;
    }

    readonly record struct SectorId(ushort Cylinder, byte Head, ushort Sector, byte Size);
}