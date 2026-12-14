// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : SectorViewProvenance.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Core algorithms.
//
// --[ Description ] ----------------------------------------------------------
//
//     Tells how the sectors of a track were obtained, from the decoding of its flux.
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

using System.Collections.Generic;
using Aaru.Flux.Recovery;

namespace Aaru.Core.Image.SectorView;

/// <summary>
///     Gives the rows of the sector visualiser their provenance: how the recovery engine obtained each sector, and how
///     each revolution read it
/// </summary>
public static class SectorViewProvenance
{
    /// <summary>
    ///     Applies the decoding of a track's flux to its rows. Only sectors stored as read are refined (voted, spliced
    ///     or repaired, with their risk); those stored as errored stay so, whatever this decoding made of them, as the
    ///     image is what was kept. Rows whose field the decoding did not find keep an unknown provenance.
    /// </summary>
    /// <param name="track">The track, built from its layout</param>
    /// <param name="result">The recovery of every revolution together</param>
    /// <param name="perRevolution">The recovery of each revolution alone, without reconstruction</param>
    /// <param name="origins">By revolution, the capture it comes from and its number in it</param>
    public static void Apply(SectorViewTrack track, TrackRecoveryResult result,
                             IReadOnlyList<TrackRecoveryResult> perRevolution,
                             IReadOnlyList<(uint capture, uint revolution)> origins)
    {
        track.ProvenanceKnown = true;
        track.Revolutions     = perRevolution.Count;

        foreach(SectorViewRow row in track.Rows)
        {
            string key = row.Key;

            bool found       = result.Fields.TryGetValue(key, out RecoveredField recovered);
            bool overwritten = result.Overwritten.Contains(key);
            bool seen        = found || overwritten || result.Failed.Contains(key) ||
                                 result.Weak.ContainsKey(key) || result.Unrecovered.ContainsKey(key);

            if(!seen) continue;

            row.ProvenanceKnown = true;

            if(overwritten && row.Status == SectorViewStatus.Bad) row.Status = SectorViewStatus.WrittenOver;

            if(found)
            {
                row.Revolution = recovered!.Revolution;
                row.Tier       = recovered.Tier;
                row.Risk       = recovered.Risk;

                if(row.Status == SectorViewStatus.Good)
                {
                    row.Status = recovered.Method switch
                                 {
                                     RecoveryMethod.Voted    => SectorViewStatus.Voted,
                                     RecoveryMethod.Spliced  => SectorViewStatus.Spliced,
                                     RecoveryMethod.Repaired => SectorViewStatus.Repaired,
                                     _                       => SectorViewStatus.Good
                                 };
                }
            }
            else if(result.Unrecovered.TryGetValue(key, out UnrecoveredField data))
            {
                row.Revolution = data.Revolution;
                row.Tier       = data.Tier;
            }
            else if(result.Weak.TryGetValue(key, out WeakField weak)) row.Revolution = weak.Revolution;

            row.Reads = ReadsOf(key, recovered, perRevolution, origins);
        }
    }

    /// <summary>How each revolution, decoded alone, read a field</summary>
    /// <param name="key">The field</param>
    /// <param name="kept">The field as recovered, if it was</param>
    /// <param name="perRevolution">The recovery of each revolution alone</param>
    /// <param name="origins">By revolution, the capture it comes from and its number in it</param>
    /// <returns>One read per revolution</returns>
    public static List<SectorRevolutionRead> ReadsOf(string key, RecoveredField kept,
                                                     IReadOnlyList<TrackRecoveryResult> perRevolution,
                                                     IReadOnlyList<(uint capture, uint revolution)> origins)
    {
        List<SectorRevolutionRead> reads = [];

        for(int r = 0; r < perRevolution.Count; r++)
        {
            TrackRecoveryResult one = perRevolution[r];
            (uint capture, uint inCapture) = r < origins.Count ? origins[r] : (0u, (uint)r);

            SectorViewRead read;
            char           tier = '\0';

            if(one.Fields.TryGetValue(key, out RecoveredField field))
            {
                read = SectorViewRead.Ok;
                tier = field.Tier;
            }
            else if(one.Failed.Contains(key) || one.Weak.ContainsKey(key) || one.Unrecovered.ContainsKey(key) ||
                    one.Overwritten.Contains(key))
                read = SectorViewRead.CrcError;
            else
                read = SectorViewRead.NotSeen;

            reads.Add(new SectorRevolutionRead(r, capture, inCapture, read, tier,
                                               kept != null && kept.Revolution == r));
        }

        return reads;
    }
}