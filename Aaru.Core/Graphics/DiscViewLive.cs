// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : DiscViewLive.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Core algorithms.
//
// --[ Description ] ----------------------------------------------------------
//
//     A disc view that fills as tracks are dumped or decoded.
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

using System;
using System.Collections.Generic;
using System.Linq;
using Aaru.CommonTypes.Structs;
using Aaru.Core.Image;
using Aaru.Flux;

namespace Aaru.Core.Graphics;

/// <summary>
///     A <see cref="DiscView" /> that fills as tracks are dumped or decoded: at first every ring is not dumped, and
///     each track given turns its ring into what the track is. It may be fed from any thread; <see cref="Snapshot" />
///     gives the view as it is, to be drawn.
/// </summary>
/// <remarks>
///     <para>
///         Tracks come as the flux captured of them, which gives the density of the flux along the ring at once, and,
///         when decoding goes on, as the tracks decoded, which give the sectors where they are on the track. The
///         snapshot is a view of sectors once any track was decoded, else a view of flux; the flux, if any, is always
///         there as <see cref="FluxSnapshot" />.
///     </para>
///     <para>
///         The disk is 80 rings, more if a track needs them, and, as the builders do, a disk whose tracks are all
///         even is drawn with a ring for each two.
///     </para>
/// </remarks>
public sealed class DiscViewLive
{
    /// <summary>Rings the view has at first, the tracks of a disk</summary>
    public const int DEFAULT_RINGS = 80;

    readonly Dictionary<(uint head, ushort track), DiscViewBuilder.FluxMeasure> _flux = [];
    readonly uint[]                                                             _heads;
    readonly object                                                             _lock = new();
    readonly int                                                                _minRings;
    readonly Dictionary<(uint head, ushort track), DiscViewSource>              _sectors = [];

    /// <summary>Creates a view with every ring not dumped</summary>
    /// <param name="heads">Sides the disk has, 1 or 2</param>
    /// <param name="rings">Rings the view has at least</param>
    public DiscViewLive(int heads = 2, int rings = DEFAULT_RINGS)
    {
        _heads    = Enumerable.Range(0, Math.Max(1, heads)).Select(static h => (uint)h).ToArray();
        _minRings = Math.Max(1, rings);
    }

    /// <summary>Tracks given, by flux or by sectors, as a count of rings of the disk</summary>
    public int Tracks
    {
        get
        {
            lock(_lock) return _flux.Keys.Union(_sectors.Keys).Count();
        }
    }

    /// <summary>Whether any track was given with its sectors</summary>
    public bool HasSectors
    {
        get
        {
            lock(_lock) return _sectors.Count > 0;
        }
    }

    /// <summary>Whether any track was given with its flux</summary>
    public bool HasFlux
    {
        get
        {
            lock(_lock) return _flux.Count > 0;
        }
    }

    /// <summary>Gives the flux captured of a track, the density of which fills its ring in a view of flux</summary>
    /// <param name="head">Physical head</param>
    /// <param name="track">Physical track</param>
    /// <param name="resolution">Picoseconds per tick of the index pulses and the flux</param>
    /// <param name="captures">Every capture of the track: its index pulses and its flux, as stored</param>
    public void AddFlux(uint head, ushort track, ulong resolution,
                        IReadOnlyList<(byte[] index, byte[] data)> captures)
    {
        if(captures is not { Count: > 0 }) return;

        List<Revolution> revolutions = [];

        foreach((byte[] index, byte[] data) in captures)
        {
            revolutions.AddRange(DiscViewBuilder.FirstRevolutions(resolution, FluxCodec.Decode(data), resolution,
                                                                  FluxCodec.Decode(index)));

            if(revolutions.Count > 0) break;
        }

        AddFlux(head, track, revolutions);
    }

    /// <summary>
    ///     Gives the revolutions captured of a track, the density of which fills its ring in a view of flux
    /// </summary>
    /// <param name="head">Physical head</param>
    /// <param name="track">Physical track</param>
    /// <param name="revolutions">The revolutions, from index to index</param>
    public void AddFlux(uint head, ushort track, IReadOnlyList<Revolution> revolutions)
    {
        // Measured out of the lock: it is the slow part
        DiscViewBuilder.FluxMeasure measure = DiscViewBuilder.Measure(revolutions);

        lock(_lock) _flux[(head, track)] = measure;
    }

    /// <summary>Gives a track decoded, its sectors filling its ring in a view of sectors</summary>
    /// <param name="track">
    ///     The track; one given again replaces what was given of it before; part tracks are left out
    /// </param>
    public void AddSectors(DecodedTrack track)
    {
        if(track is null || track.SubTrack != 0) return;

        // A bitstream no decoder read: recorded data in an encoding not known
        FloppyTrackInfo info = track.Floppy?.Info ?? new FloppyTrackInfo
        {
            Head  = track.Head,
            Track = track.Track
        };

        DiscViewSource source = new()
        {
            Info          = info,
            Sectors       = (FloppySectorInfo[])(track.Floppy?.Sectors ?? []).Clone(),
            Cells         = track.Cells,
            Reconstructed = track.Reconstructed
        };

        lock(_lock) _sectors[(track.Head, track.Track)] = source;
    }

    /// <summary>The view as it is now: of sectors if any track was decoded, else of flux</summary>
    /// <param name="seenHeadsOnly">
    ///     Only the heads a track was given of have a disc, as in the view of an image; else every head the disk was
    ///     given as having, as a dump shows its disk before it is known to be one-sided
    /// </param>
    /// <returns>A view of its own, which later tracks do not change</returns>
    public DiscView Snapshot(bool seenHeadsOnly = false)
    {
        lock(_lock)
        {
            if(_sectors.Count == 0) return FluxView(seenHeadsOnly);

            // The tracks seen as a whole, as the ring step is told from them
            List<DiscViewSource> sources = _sectors.Values.ToList();

            return DiscViewBuilder.BuildRings(sources, null, null, null, _minRings, Step(), Heads(seenHeadsOnly));
        }
    }

    /// <summary>The view of the flux given so far</summary>
    /// <param name="seenHeadsOnly">Only the heads a track was given of have a disc</param>
    /// <returns>The view, <c>null</c> if no flux was given</returns>
    public DiscView FluxSnapshot(bool seenHeadsOnly = false)
    {
        lock(_lock) return _flux.Count == 0 ? null : FluxView(seenHeadsOnly);
    }

    /// <summary>The heads of the view; called with the lock held</summary>
    uint[] Heads(bool seenHeadsOnly)
    {
        if(!seenHeadsOnly) return _heads;

        uint[] seen = _flux.Keys.Union(_sectors.Keys).Select(static k => k.head).Distinct().Order().ToArray();

        return seen.Length > 0 ? seen : _heads;
    }

    /// <summary>The view of flux; called with the lock held</summary>
    DiscView FluxView(bool seenHeadsOnly)
    {
        List<(uint head, ushort track)> keys     = _flux.Keys.ToList();
        DiscViewBuilder.FluxMeasure[]   measures = keys.Select(k => _flux[k]).ToArray();

        return DiscViewBuilder.Assemble(keys, measures, _minRings, Step(), Heads(seenHeadsOnly));
    }

    /// <summary>
    ///     Physical tracks a ring stands for: 2 once two or more tracks are given, all even; called with the lock held
    /// </summary>
    int Step() => DiscViewBuilder.RingStep(_flux.Keys.Union(_sectors.Keys).Select(static k => (int)k.track));
}