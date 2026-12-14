// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : DumpHardware.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Metadata.
//
// --[ Description ] ----------------------------------------------------------
//
//     Defines format for metadata.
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
using System.Linq;
using Schemas;

// ReSharper disable UnusedMember.Global
// ReSharper disable ClassNeverInstantiated.Global

using Aaru.CommonTypes.Enums;

namespace Aaru.CommonTypes.AaruMetadata;

public class DumpHardware
{
    public string       Manufacturer { get; set; }
    public string       Model        { get; set; }
    public string       Revision     { get; set; }
    public string       Firmware     { get; set; }
    public string       Serial       { get; set; }
    public List<Extent> Extents      { get; set; }
    public Software     Software     { get; set; }

    /// <summary>Physical tracks the hardware read, for media read as flux or bitstreams</summary>
    public List<TrackExtent> Tracks { get; set; }
    /// <summary>
    ///     Size of the floppy drive the hardware is, which it can not report itself; <c>null</c> if not one, or not
    ///     known
    /// </summary>
    public FloppyDriveType? DriveType { get; set; }
    /// <summary>
    ///     Frequency the hardware samples flux at, in hertz, as it reported it: flux images store their resolution in
    ///     whole picoseconds, which may round it; <c>null</c> if not hardware that reads flux
    /// </summary>
    public ulong? SampleClock { get; set; }

    [Obsolete("Will be removed in Aaru 7")]
    public static implicit operator DumpHardware(DumpHardwareType cicm)
    {
        if(cicm is null) return null;

        var hw = new DumpHardware
        {
            Manufacturer = cicm.Manufacturer,
            Model        = cicm.Model,
            Revision     = cicm.Revision,
            Firmware     = cicm.Firmware,
            Serial       = cicm.Serial,
            Software     = cicm.Software
        };

        if(cicm.Extents is null) return hw;

        hw.Extents = [];

        foreach(ExtentType ext in cicm.Extents) hw.Extents.Add(ext);

        return hw;
    }
}

public class Extent
{
    public ulong Start { get; set; }
    public ulong End   { get; set; }

    [Obsolete("Will be removed in Aaru 7")]
    public static implicit operator Extent(ExtentType cicm) => cicm is null
                                                                   ? null
                                                                   : new Extent
                                                                   {
                                                                       Start = cicm.Start,
                                                                       End   = cicm.End
                                                                   };
}

/// <summary>A range of physical tracks: every subtrack of every cylinder of every head in it, inclusive</summary>
public class TrackExtent
{
    public uint   StartHead     { get; set; }
    public uint   EndHead       { get; set; }
    public ushort StartCylinder { get; set; }
    public ushort EndCylinder   { get; set; }
    public byte   StartSubTrack { get; set; }
    public byte   EndSubTrack   { get; set; }

    /// <summary>
    ///     The fewest ranges this way: runs of cylinders on each head and subtrack, joined across heads, then across
    ///     subtracks, where they cover the same
    /// </summary>
    /// <param name="tracks">Tracks read, in any order, repeats allowed</param>
    /// <returns>The ranges, by subtrack, head and cylinder</returns>
    public static List<TrackExtent> FromTracks(IEnumerable<(uint head, ushort cylinder, byte subTrack)> tracks)
    {
        // Runs of cylinders per subtrack and head
        List<TrackExtent> runs = [];

        foreach(IGrouping<(byte subTrack, uint head), ushort> group in tracks
                                                                    .Distinct()
                                                                    .GroupBy(static t => (t.subTrack, t.head),
                                                                             static t => t.cylinder)
                                                                    .OrderBy(static g => g.Key.subTrack)
                                                                    .ThenBy(static g => g.Key.head))
        {
            ushort[] cylinders = group.Order().ToArray();
            int      start     = 0;

            for(int i = 1; i <= cylinders.Length; i++)
            {
                if(i < cylinders.Length && cylinders[i] == cylinders[i - 1] + 1) continue;

                runs.Add(new TrackExtent
                {
                    StartHead     = group.Key.head,
                    EndHead       = group.Key.head,
                    StartCylinder = cylinders[start],
                    EndCylinder   = cylinders[i - 1],
                    StartSubTrack = group.Key.subTrack,
                    EndSubTrack   = group.Key.subTrack
                });

                start = i;
            }
        }

        // The same cylinders on the next head, then on the next subtrack, join
        List<TrackExtent> heads = Join(runs,
                                       static (a, b) => a.StartSubTrack == b.StartSubTrack &&
                                                        b.StartHead     == a.EndHead + 1,
                                       static (a, b) => a.EndHead = b.EndHead);

        return Join(heads.OrderBy(static e => e.StartHead).ThenBy(static e => e.StartSubTrack).ToList(),
                    static (a, b) => a.StartHead == b.StartHead && a.EndHead == b.EndHead &&
                                     b.StartSubTrack == a.EndSubTrack + 1,
                    static (a, b) => a.EndSubTrack = b.EndSubTrack)
              .OrderBy(static e => e.StartSubTrack)
              .ThenBy(static e => e.StartHead)
              .ThenBy(static e => e.StartCylinder)
              .ToList();
    }

    /// <summary>Joins each range into an earlier one covering the same cylinders that it follows</summary>
    static List<TrackExtent> Join(List<TrackExtent> ranges, Func<TrackExtent, TrackExtent, bool> follows,
                                  Action<TrackExtent, TrackExtent> extend)
    {
        List<TrackExtent> joined = [];

        foreach(TrackExtent range in ranges)
        {
            TrackExtent into = joined.FirstOrDefault(j => j.StartCylinder == range.StartCylinder &&
                                                          j.EndCylinder   == range.EndCylinder   &&
                                                          follows(j, range));

            if(into is null)
                joined.Add(range);
            else
                extend(into, range);
        }

        return joined;
    }
}

public class Software
{
    public string Name            { get; set; }
    public string Version         { get; set; }
    public string OperatingSystem { get; set; }

    [Obsolete("Will be removed in Aaru 7")]
    public static implicit operator Software(SoftwareType cicm) => cicm is null
                                                                       ? null
                                                                       : new Software
                                                                       {
                                                                           Name            = cicm.Name,
                                                                           Version         = cicm.Version,
                                                                           OperatingSystem = cicm.OperatingSystem
                                                                       };
}