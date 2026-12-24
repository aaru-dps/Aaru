// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : DiscViewLiveFeed.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : GUI helpers.
//
// --[ Description ] ----------------------------------------------------------
//
//     Fills a disc view pane while a floppy is dumped or an image decoded.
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
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Core.Graphics;
using Aaru.Core.Image;
using Aaru.Gui.ViewModels.Panels;
using Avalonia.Threading;

namespace Aaru.Gui.Helpers;

/// <summary>
///     Feeds a disc view pane while a floppy is dumped or an image decoded: tracks are given from any thread as they
///     are dumped or decoded, and the pane is refreshed at most ten times a second, on the UI thread, only when
///     something changed.
/// </summary>
public sealed class DiscViewLiveFeed : IDisposable
{
    /// <summary>Time between refreshes of the pane, in milliseconds</summary>
    public const int INTERVAL_MS = 100;

    readonly DiscViewPaneViewModel _pane;
    readonly DispatcherTimer       _timer;
    volatile bool                  _dirty;
    volatile DiscViewLive          _live;

    /// <summary>Creates the feed of a pane</summary>
    /// <param name="pane">The pane to fill</param>
    /// <param name="timer">
    ///     Whether to refresh by itself every <see cref="INTERVAL_MS" />, as is wanted but for tests
    /// </param>
    public DiscViewLiveFeed(DiscViewPaneViewModel pane, bool timer = true)
    {
        _pane = pane;

        if(!timer) return;

        _timer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(INTERVAL_MS)
        };

        _timer.Tick += (_, _) => Refresh();
    }

    /// <summary>Heads of the tracks an image holds, as many as the disk has: 1 or 2</summary>
    /// <param name="image">The image</param>
    /// <returns>The number of heads</returns>
    public static int HeadsOf(IBaseImage image)
    {
        uint heads = 0;

        if(image is IFluxImage flux                                                         &&
           flux.GetAllFluxCaptures(out List<FluxCapture> captures) == ErrorNumber.NoError &&
           captures is { Count: > 0 })
            heads = captures.Max(static c => c.Head);

        if(image is IBitstreamImage bitstreams                                                      &&
           bitstreams.GetAllBitstreams(out List<BitstreamInfo> infos) == ErrorNumber.NoError &&
           infos is { Count: > 0 })
            heads = Math.Max(heads, infos.Max(static b => b.Head));

        return (int)Math.Min(heads, 1) + 1;
    }

    /// <summary>Starts a new disk: every ring not dumped. Call it on the UI thread.</summary>
    /// <param name="heads">Sides of the disk, 1 or 2</param>
    /// <param name="rings">Rings of the disk at least</param>
    public void Begin(int heads = 2, int rings = DiscViewLive.DEFAULT_RINGS)
    {
        _live = new DiscViewLive(heads, rings);
        _dirty = true;
        Refresh();
        _timer?.Start();
    }

    /// <summary>Gives the flux captured of a track; may be called from any thread</summary>
    /// <param name="head">Physical head</param>
    /// <param name="track">Physical track</param>
    /// <param name="resolution">Picoseconds per tick</param>
    /// <param name="captures">Every capture of the track</param>
    public void AddFlux(uint head, ushort track, ulong resolution, IReadOnlyList<(byte[] index, byte[] data)> captures)
    {
        DiscViewLive live = _live;

        if(live is null) return;

        live.AddFlux(head, track, resolution, captures);
        _dirty = true;
    }

    /// <summary>Gives a track decoded; may be called from any thread</summary>
    /// <param name="track">The track</param>
    public void AddSectors(DecodedTrack track)
    {
        DiscViewLive live = _live;

        if(live is null) return;

        live.AddSectors(track);
        _dirty = true;
    }

    /// <summary>Shows what was given since the last refresh, if anything; the UI thread's job</summary>
    /// <param name="final">The disk is complete: only the heads seen have a disc</param>
    /// <returns><c>true</c> if the pane was changed</returns>
    public bool Refresh(bool final = false)
    {
        DiscViewLive live = _live;

        if(live is null || !_dirty && !final) return false;

        _dirty = false;

        DiscView view = live.Snapshot(final);

        _pane.SetView(view, view?.Kind == DiscViewKind.Sectors ? live.FluxSnapshot(final) : null);

        return true;
    }

    /// <summary>Ends the disk: the pane shows all of it, with the heads that were read</summary>
    public void End()
    {
        _timer?.Stop();
        Refresh(true);
    }

    /// <inheritdoc />
    public void Dispose() => _timer?.Stop();
}