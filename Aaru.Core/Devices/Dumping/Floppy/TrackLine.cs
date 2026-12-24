// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : TrackLine.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Core algorithms.
//
// --[ Description ] ----------------------------------------------------------
//
//     Tells in plain words how a floppy track dumped read.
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
using System.Collections.Generic;
using System.Linq;
using Aaru.CommonTypes.Enums;
using Aaru.Flux;
using Aaru.Flux.Recovery;
using Humanizer;

namespace Aaru.Core.Devices.Dumping;

/// <summary>
///     How a floppy track dumped read, in plain words (plan §4.3): its encoding and density, its sectors read right,
///     the drive's speed and the flux transitions of a revolution; what is off, only when something is
/// </summary>
static class FloppyTrackLine
{
    /// <summary>Revolutions whose flux transitions differ more than this share are unstable between them</summary>
    const double UNSTABLE = 0.005;

    /// <summary>Between the parts of a line</summary>
    const string SEPARATOR = "   ";

    /// <summary>Before the second line, under the first one's text</summary>
    const string INDENT = "    ";

    /// <summary>The lines telling how a track read: one, or two when something is off</summary>
    /// <param name="track">Physical track</param>
    /// <param name="head">Head</param>
    /// <param name="result">What its reads recovered</param>
    /// <param name="revolutions">Its revolutions, of every read</param>
    /// <param name="reads">Times it was read</param>
    /// <returns>The lines, with markup</returns>
    internal static string[] Lines(ushort track, byte head, TrackRecoveryResult result,
                                   IReadOnlyList<Revolution> revolutions, int reads)
    {
        string where = string.Format(Localization.Core.Floppy_track_0_of_head_1_WithMarkup, track, head);

        List<string> parts = [];
        bool         off   = false;

        if(result.Signal.Content == TrackContent.NoRecordedData)
            parts.Add(Localization.Core.Floppy_no_data_unformatted_WithMarkup);
        else if(result.Decoder is null)
        {
            parts.Add(Localization.Core.Floppy_unknown_encoding_WithMarkup);
            off = true;
        }
        else
        {
            double rate = result.CellTime > 0 ? 1e6 / (2 * result.CellTime) : 0;

            parts.Add(Encoding(result.Decoder.Encodings.FirstOrDefault(), rate));

            if(rate > 0 && !FloppyTrackBuilder.IsStandardDataRate(rate, out ushort expected))
            {
                parts.Add(string.Format(Localization.Core.Floppy_nonstandard_rate_0_expected_1_WithMarkup,
                                        Math.Round(rate),
                                        expected));

                off = true;
            }

            off |= Sectors(result, reads, parts);
        }

        // Noise differs from one revolution to the next: an unformatted track is not unstable for it
        bool   recorded = result.Signal.Content != TrackContent.NoRecordedData;
        string measures = Measures(result.Statistics.Rpm, revolutions, recorded, ref off);

        if(!off) return [Status(where + SEPARATOR + string.Join(SEPARATOR, parts) + SEPARATOR + measures)];

        return [Status(where + SEPARATOR + string.Join(SEPARATOR, parts)), Status(INDENT + measures)];
    }

    /// <summary>A line in the colour of status messages, its parts keeping their own</summary>
    static string Status(string line)
    {
        return $"[slateblue1]{line}[/]";
    }

    /// <summary>The encoding and density, as a user knows them: "MFM double density"</summary>
    static string Encoding(FloppyEncoding encoding, double rate)
    {
        string name = encoding.Humanize();

        // FM is single density at any rate; the others are told by the controller's rate they are read at
        string density = encoding is FloppyEncoding.Fm or FloppyEncoding.EmuFm or FloppyEncoding.AtariFm
                             ? Localization.Core.Floppy_density_single
                             : rate switch
                               {
                                   <= 0    => null,
                                   < 200   => Localization.Core.Floppy_density_single,
                                   < 400   => Localization.Core.Floppy_density_double,
                                   < 750   => Localization.Core.Floppy_density_high,
                                   _       => Localization.Core.Floppy_density_extra
                               };

        return density is null
                   ? string.Format(Localization.Core.Floppy_encoding_0_WithMarkup,           name)
                   : string.Format(Localization.Core.Floppy_encoding_0_density_1_WithMarkup, name, density);
    }

    /// <summary>
    ///     A track's sectors by address, each in one state only: read right first, then weak, then written over
    /// </summary>
    /// <param name="Read">Read right</param>
    /// <param name="Weak">Weak, not read right</param>
    /// <param name="Overwritten">Longer than the track or written over, neither read right nor weak</param>
    /// <param name="Unread">Not read, the rest</param>
    internal readonly record struct TrackSectors(
        HashSet<string> Read,
        HashSet<string> Weak,
        HashSet<string> Overwritten,
        string[]        Unread)
    {
        /// <summary>Every sector seen on the track</summary>
        public int Seen => Read.Union(Weak).Union(Overwritten).Union(Unread).Count();
    }

    /// <summary>Sorts a track's sectors by how they read</summary>
    /// <param name="result">What its reads recovered</param>
    /// <returns>Its sectors, by address</returns>
    internal static TrackSectors Count(TrackRecoveryResult result)
    {
        // Keys are cylinder/head/sector/size#copy: a sector is its address, read right if any copy of it was
        static string Address(string key) => key[..key.LastIndexOf('#')];

        HashSet<string> read        = result.Fields.Keys.Select(Address).ToHashSet();
        HashSet<string> weak        = result.Weak.Keys.Select(Address).Where(a => !read.Contains(a)).ToHashSet();
        HashSet<string> overwritten = result.Overwritten.Select(Address).Where(a => !read.Contains(a)).ToHashSet();

        string[] unread = result.Failed.Select(Address)
                                .Where(a => !read.Contains(a) && !weak.Contains(a) && !overwritten.Contains(a))
                                .Distinct()
                                .ToArray();

        return new TrackSectors(read, weak, overwritten, unread);
    }

    /// <summary>The sectors read right of those seen, and those weak, longer than the track or not read</summary>
    /// <returns>Whether any could not be read</returns>
    static bool Sectors(TrackRecoveryResult result, int reads, List<string> parts)
    {
        TrackSectors    sectors     = Count(result);
        HashSet<string> read        = sectors.Read;
        HashSet<string> weak        = sectors.Weak;
        HashSet<string> overwritten = sectors.Overwritten;
        string[]        unread      = sectors.Unread;
        int             seen        = sectors.Seen;

        // Green when every sector read right, red when any did not
        parts.Add(string.Format(unread.Length == 0
                                    ? Localization.Core.Floppy_0_of_1_sectors_OK_WithMarkup
                                    : Localization.Core.Floppy_0_of_1_sectors_OK_not_all_WithMarkup,
                                read.Count,
                                seen));

        if(weak.Count > 0) parts.Add(string.Format(Localization.Core.Floppy_0_weak_WithMarkup, weak.Count));

        int longer = overwritten.Except(weak).Count();

        if(longer > 0) parts.Add(string.Format(Localization.Core.Floppy_0_longer_than_track_WithMarkup, longer));

        if(unread.Length == 0) return false;

        // Sector numbers, as the IDs say them
        string numbers = string.Join(", ",
                                     unread.Select(static a => a.Split('/')[2])
                                           .Distinct()
                                           .OrderBy(static n => int.TryParse(n, out int i) ? i : int.MaxValue));

        parts.Add(string.Format(Localization.Core.Floppy_0_unreadable_after_1_reads_sectors_2_WithMarkup,
                                unread.Length,
                                reads,
                                numbers));

        return true;
    }

    /// <summary>The drive's speed and the flux transitions of a revolution: a range when revolutions differ</summary>
    static string Measures(double rpm, IReadOnlyList<Revolution> revolutions, bool recorded, ref bool off)
    {
        string speed = string.Format(Localization.Core.Floppy_0_rpm_WithMarkup, rpm.ToString("F1"));

        int[] transitions = revolutions.Where(static r => !r.IndexEstimated && r.Transitions is not null)
                                       .Select(static r => r.Transitions.Length)
                                       .ToArray();

        if(transitions.Length == 0) return speed;

        int least = transitions.Min();
        int most  = transitions.Max();

        if(recorded && least > 0 && (most - least) / (double)least > UNSTABLE)
        {
            off = true;

            return speed                                                                                     +
                   SEPARATOR                                                                                 +
                   string.Format(Localization.Core.Floppy_0_1_flux_transitions_rev_unstable_WithMarkup,
                                 least.ToString("N0"),
                                 most.ToString("N0"));
        }

        int average = (int)Math.Round(transitions.Average());

        return speed + SEPARATOR + string.Format(Localization.Core.Floppy_0_flux_transitions_rev_WithMarkup,
                                                 average.ToString("N0"));
    }
}