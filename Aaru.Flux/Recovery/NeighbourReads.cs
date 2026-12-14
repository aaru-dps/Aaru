// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : WriteSplices.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Flux decoding.
//
// --[ Description ] ----------------------------------------------------------
//
//     Checks single reads of sectors against the reads of the same sectors on
//     neighbouring tracks.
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
using Aaru.CommonTypes.Structs;

namespace Aaru.Flux.Recovery;

/// <summary>A track decoded by the recovery engine, as <see cref="NeighbourReads" /> takes it</summary>
/// <param name="Head">Physical head</param>
/// <param name="Track">Physical track</param>
/// <param name="SubTrack">Quarter or half step, 0 normally</param>
/// <param name="Floppy">The track built from what the engine recovered</param>
/// <param name="Result">What the engine recovered</param>
public sealed record DecodedFluxTrack(
    uint                Head,
    ushort              Track,
    byte                SubTrack,
    FloppyTrack         Floppy,
    TrackRecoveryResult Result);

/// <summary>
///     Checks the sectors of an 8-bit check read once, and taken because no other revolution read them differently,
///     against the reads of the same sectors on the neighbouring tracks and quarter tracks. A head between two tracks
///     reads the sectors of the track it is nearest to, so captures of quarter tracks hold each sector several times:
///     a single read that every other read of its sector contradicts is a wrong read that passed its check, as one in
///     256 does, and is marked errored.
/// </summary>
public static class NeighbourReads
{
    /// <summary>The tracks, the single reads every neighbouring read contradicts marked errored</summary>
    /// <param name="tracks">Every track decoded, any order</param>
    /// <returns>By track, in the order given, its sectors checked; the same track when none changed</returns>
    public static FloppyTrack[] Check(IReadOnlyList<DecodedFluxTrack> tracks)
    {
        // Every read of a sector: where it is, and its data
        Dictionary<SectorKey, List<(int track, ushort physical, string data)>> reads = [];

        for(int t = 0; t < tracks.Count; t++)
        {
            FloppyTrack floppy = tracks[t].Floppy;

            if(floppy is null) continue;

            foreach(FloppySectorInfo sector in floppy.Sectors.Where(static s => s.Status == SectorStatus.Dumped))
            {
                SectorKey key = Key(tracks[t].Head, sector);

                if(!reads.TryGetValue(key, out List<(int track, ushort physical, string data)> list))
                    reads[key] = list = [];

                list.Add((t, tracks[t].Track, Data(floppy, sector)));
            }
        }

        FloppyTrack[] checkedTracks = new FloppyTrack[tracks.Count];

        for(int t = 0; t < tracks.Count; t++)
        {
            checkedTracks[t] = tracks[t].Floppy;

            FloppyTrack         floppy = tracks[t].Floppy;
            TrackRecoveryResult result = tracks[t].Result;

            if(floppy is null || result?.Decoder?.Strength != CheckStrength.Bits8) continue;

            // Data fields read once, by the cell they start at
            HashSet<long> single = result.Fields.Values.Where(static f => f.Risk > 0)
                                         .Select(static f => f.Field.FirstCell)
                                         .ToHashSet();

            FloppySectorInfo[] sectors = null;

            for(int s = 0; s < floppy.Sectors.Length; s++)
            {
                FloppySectorInfo sector = floppy.Sectors[s];

                if(sector.Status != SectorStatus.Dumped || !single.Contains(sector.DataBitOffset)) continue;

                string data  = Data(floppy, sector);
                int    same  = 0;
                int    other = 0;

                foreach((int track, ushort physical, string read) in
                        reads[Key(tracks[t].Head, sector)])
                {
                    // Itself, and tracks too far for their head to read this one
                    if(track == t || Math.Abs(physical - tracks[t].Track) > 1) continue;

                    if(read == data)
                        same++;
                    else
                        other++;
                }

                if(same > 0 || other == 0) continue;

                sectors           ??= (FloppySectorInfo[])floppy.Sectors.Clone();
                sectors[s].Status =   SectorStatus.Errored;
            }

            if(sectors != null) checkedTracks[t] = floppy with { Sectors = sectors };
        }

        return checkedTracks;
    }

    /// <summary>The sector a read is of: its address, as recorded, and its size, on the head that read it</summary>
    static SectorKey Key(uint head, FloppySectorInfo sector)
    {
        return new SectorKey(head, sector.IdCylinder, sector.IdHead, sector.IdSector, sector.Length);
    }

    /// <summary>The data of a sector, as a string to compare and count it by</summary>
    static string Data(FloppyTrack floppy, FloppySectorInfo sector)
    {
        return Convert.ToHexString(floppy.Data, (int)sector.Offset, (int)sector.Length);
    }

    /// <summary>A sector, by the head that read it, its recorded address and its size</summary>
    readonly record struct SectorKey(uint Head, ushort Cylinder, byte IdHead, ushort Sector, uint Length);
}